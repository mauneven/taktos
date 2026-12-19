//! High-level Taktos engine managing Config, Scheduler, live config reload,
//! localization, and UI state snapshots for the native WinUI 3 frontend.

use serde::Serialize;
use std::path::PathBuf;
use std::time::{Duration, SystemTime};

use crate::config::{self, Config, Reminder, MAX_MINUTES, MIN_MINUTES};
use crate::i18n::{self, LanguageInfo};
use crate::paths;
use crate::scheduler::{self, Scheduler};

pub const DEFAULT_SNOOZE_MINUTES: u32 = 5;

#[derive(Serialize, Clone, Debug)]
pub struct UiLabelsDto {
    pub edit: String,
    pub done: String,
    pub master: String,
    pub new_reminder: String,
    pub delete: String,
    pub name_placeholder: String,
    pub off: String,
    pub paused: String,
    pub nothing_scheduled: String,
    pub empty: String,
    pub start_at_login: String,
    pub hint_normal: String,
    pub hint_editing: String,
    pub snooze: String,
    pub tray_open: String,
    pub tray_turn_on: String,
    pub tray_turn_off: String,
    pub tray_quit: String,
}

#[derive(Serialize, Clone, Debug)]
pub struct ReminderStateDto {
    pub id: u32,
    pub preset: Option<String>,
    pub custom_name: Option<String>,
    pub display_name: String,
    pub minutes: u32,
    pub enabled: bool,
    pub remaining_secs: Option<u64>,
    pub countdown_text: String,
    pub minutes_text: String,
}

#[derive(Serialize, Clone, Debug)]
pub struct AppStateDto {
    pub enabled: bool,
    pub is_first_run: bool,
    pub configured_language: String,
    pub effective_language: String,
    pub tray_icon: String,
    pub is_rtl: bool,
    pub status_text: String,
    pub tray_tooltip: String,
    pub config_path: String,
    pub labels: UiLabelsDto,
    pub reminders: Vec<ReminderStateDto>,
}

#[derive(Serialize, Clone, Debug)]
pub struct DueNotificationDto {
    pub id: u32,
    pub title: String,
    pub body: String,
    pub snooze_label: String,
    pub minutes: u32,
}

#[derive(Serialize, Clone, Debug)]
pub struct TickResultDto {
    pub state: AppStateDto,
    pub due: Vec<DueNotificationDto>,
}

#[derive(Serialize, Clone, Debug)]
pub struct CountdownItemDto {
    pub id: u32,
    pub remaining_secs: Option<u64>,
    pub countdown_text: String,
}

#[derive(Serialize, Clone, Debug)]
pub struct FastTickResultDto {
    pub status_text: String,
    pub tray_tooltip: String,
    pub items: Vec<CountdownItemDto>,
    pub due: Vec<DueNotificationDto>,
    pub needs_full_sync: bool,
}

#[derive(Serialize, Clone, Debug)]
pub struct AddReminderResultDto {
    pub created_id: u32,
    pub state: AppStateDto,
}

const CONFIG_RELOAD_CHECK_INTERVAL: Duration = Duration::from_secs(5);
const MAX_BACKGROUND_SLEEP_MS: i64 = 15_000;
const MIN_BACKGROUND_SLEEP_MS: i64 = 250;

fn file_mtime(path: &std::path::Path) -> Option<SystemTime> {
    std::fs::metadata(path).and_then(|m| m.modified()).ok()
}

fn build_ui_labels() -> UiLabelsDto {
    UiLabelsDto {
        edit: i18n::tr("edit"),
        done: i18n::tr("done"),
        master: i18n::tr("master"),
        new_reminder: i18n::tr("new_reminder"),
        delete: i18n::tr("delete"),
        name_placeholder: i18n::tr("name_placeholder"),
        off: i18n::tr("off"),
        paused: i18n::tr("paused"),
        nothing_scheduled: i18n::tr("nothing_scheduled"),
        empty: i18n::tr("empty"),
        start_at_login: i18n::tr("start_at_login"),
        hint_normal: i18n::tr("hint_normal"),
        hint_editing: i18n::tr("hint_editing"),
        snooze: i18n::tr("snooze"),
        tray_open: i18n::tr("tray_open"),
        tray_turn_on: i18n::tr("tray_turn_on"),
        tray_turn_off: i18n::tr("tray_turn_off"),
        tray_quit: i18n::tr("tray_quit"),
    }
}

pub struct TaktosEngine {
    config: Config,
    scheduler: Scheduler,
    config_path: PathBuf,
    config_mtime: Option<SystemTime>,
    last_config_check: Option<SystemTime>,
    system_locale: String,
    is_first_run: bool,
    cached_labels_lang: String,
    cached_labels: UiLabelsDto,
}

impl TaktosEngine {
    pub fn new(system_locale: &str) -> Self {
        Self::new_with_path(paths::config_file(), system_locale)
    }

    pub fn new_with_path(config_path: PathBuf, system_locale: &str) -> Self {
        let locale = if system_locale.trim().is_empty() {
            "en".to_string()
        } else {
            system_locale.trim().to_string()
        };

        let (config, is_first_run) = match Config::load_from(&config_path) {
            config::Loaded::FirstRun(cfg) => (cfg, true),
            config::Loaded::Existing(cfg) => (cfg, false),
        };

        let effective = config.language.as_deref().unwrap_or(&locale);
        i18n::set_language(effective);

        let now = SystemTime::now();
        let mut scheduler = Scheduler::default();
        scheduler.restart_all(&config, now);
        // Seed last_tick so the very next tick doesn't look uninitialized.
        let _ = scheduler.tick(&config, now);

        let config_mtime = file_mtime(&config_path);
        let cached_labels_lang = i18n::code();
        let cached_labels = build_ui_labels();

        Self {
            config,
            scheduler,
            config_path,
            config_mtime,
            last_config_check: Some(now),
            system_locale: locale,
            is_first_run,
            cached_labels_lang,
            cached_labels,
        }
    }

    fn apply_effective_language(&self) {
        let wanted = self
            .config
            .language
            .as_deref()
            .unwrap_or(&self.system_locale);
        i18n::set_language(wanted);
    }

    fn refresh_cached_labels(&mut self) {
        self.apply_effective_language();
        let code = i18n::code();
        if self.cached_labels_lang != code {
            self.cached_labels = build_ui_labels();
            self.cached_labels_lang = code;
        }
    }

    fn persist(&mut self) {
        if let Err(err) = self.config.save_to(&self.config_path) {
            eprintln!(
                "taktos: could not save {}: {err}",
                self.config_path.display()
            );
        }
        self.config_mtime = file_mtime(&self.config_path);
        self.last_config_check = Some(SystemTime::now());
    }

    /// Reloads `config.toml` if the user hand-edited it on disk (throttled to avoid per-second stat syscalls).
    /// Returns `true` if the configuration changed.
    fn reload_if_modified_externally(&mut self, now: SystemTime) -> bool {
        if let Some(last) = self.last_config_check {
            if let Ok(elapsed) = now.duration_since(last) {
                if elapsed < CONFIG_RELOAD_CHECK_INTERVAL {
                    return false;
                }
            }
        }
        self.last_config_check = Some(now);
        let current_mtime = file_mtime(&self.config_path);
        if current_mtime == self.config_mtime {
            return false;
        }
        self.config_mtime = current_mtime;
        let new_cfg = match Config::load_from(&self.config_path) {
            config::Loaded::FirstRun(cfg) | config::Loaded::Existing(cfg) => cfg,
        };
        if new_cfg == self.config {
            return false;
        }
        self.scheduler.apply(&self.config, &new_cfg, now);
        self.config = new_cfg;
        self.refresh_cached_labels();
        true
    }

    pub fn refresh_snapshot(&mut self) -> AppStateDto {
        let now = SystemTime::now();
        self.reload_if_modified_externally(now);
        self.snapshot_at(now)
    }

    fn compute_status_text(&self, now: SystemTime) -> String {
        if !self.config.enabled {
            i18n::tr("paused")
        } else if let Some((id, left)) = self.scheduler.next(&self.config, now) {
            let name = self
                .config
                .reminders
                .iter()
                .find(|r| r.id == id)
                .map(Reminder::display_name)
                .unwrap_or_default();
            i18n::trf(
                "next",
                &[("name", &name), ("time", &scheduler::clock(left))],
            )
        } else {
            i18n::tr("nothing_scheduled")
        }
    }

    pub fn snapshot(&self) -> AppStateDto {
        self.snapshot_at(SystemTime::now())
    }

    pub fn snapshot_at(&self, now: SystemTime) -> AppStateDto {
        self.apply_effective_language();

        let effective_language = i18n::code();
        let labels = if self.cached_labels_lang == effective_language {
            self.cached_labels.clone()
        } else {
            build_ui_labels()
        };

        let reminders: Vec<ReminderStateDto> = self
            .config
            .reminders
            .iter()
            .map(|r| {
                let remaining = self.scheduler.remaining(r.id, now);
                let countdown_text = if !self.config.enabled {
                    String::new()
                } else if !r.enabled {
                    labels.off.clone()
                } else {
                    remaining.map(scheduler::clock).unwrap_or_default()
                };
                ReminderStateDto {
                    id: r.id,
                    preset: r.preset.clone(),
                    custom_name: r.name.clone(),
                    display_name: r.display_name(),
                    minutes: r.minutes,
                    enabled: r.enabled,
                    remaining_secs: remaining.map(|d| d.as_secs()),
                    countdown_text,
                    minutes_text: i18n::trf("minutes", &[("n", &r.minutes.to_string())]),
                }
            })
            .collect();

        let status_text = self.compute_status_text(now);
        let tray_tooltip = format!("Taktos — {status_text}");

        AppStateDto {
            enabled: self.config.enabled,
            is_first_run: self.is_first_run,
            configured_language: self
                .config
                .language
                .clone()
                .unwrap_or_else(|| "auto".to_string()),
            is_rtl: i18n::is_rtl_code(&effective_language),
            effective_language,
            tray_icon: self
                .config
                .tray_icon
                .clone()
                .unwrap_or_else(|| "app".to_string()),
            status_text,
            tray_tooltip,
            config_path: self.config_path.display().to_string(),
            labels,
            reminders,
        }
    }

    fn build_due_notifications(&self, due_ids: Vec<u32>) -> Vec<DueNotificationDto> {
        if due_ids.is_empty() {
            return Vec::new();
        }
        self.apply_effective_language();
        let snooze_label = i18n::tr("snooze");
        let mut due = Vec::with_capacity(due_ids.len());
        for id in due_ids {
            if let Some(r) = self.config.reminders.iter().find(|r| r.id == id) {
                let raw_name = r.display_name();
                let title = if raw_name.trim().is_empty() {
                    "Taktos".to_string()
                } else {
                    raw_name
                };
                let body = i18n::trf("notification_body", &[("n", &r.minutes.to_string())]);
                due.push(DueNotificationDto {
                    id: r.id,
                    title,
                    body,
                    snooze_label: snooze_label.clone(),
                    minutes: r.minutes,
                });
            }
        }
        due
    }

    /// Ultra-lightweight background poll: advances scheduler without building UI snapshot JSON.
    pub fn poll_due(&mut self) -> Vec<DueNotificationDto> {
        self.poll_due_at(SystemTime::now())
    }

    pub fn poll_due_at(&mut self, now: SystemTime) -> Vec<DueNotificationDto> {
        self.reload_if_modified_externally(now);
        let due_ids = self.scheduler.tick(&self.config, now);
        self.build_due_notifications(due_ids)
    }

    pub fn tick(&mut self) -> TickResultDto {
        self.tick_at(SystemTime::now())
    }

    pub fn tick_at(&mut self, now: SystemTime) -> TickResultDto {
        self.reload_if_modified_externally(now);
        let due_ids = self.scheduler.tick(&self.config, now);
        let due = self.build_due_notifications(due_ids);
        TickResultDto {
            state: self.snapshot_at(now),
            due,
        }
    }

    /// Lightweight per-second tick for visible UI countdown patching:
    /// avoids serializing all 18 UI labels, config path, display names, and minutes strings.
    pub fn tick_fast(&mut self) -> FastTickResultDto {
        self.tick_fast_at(SystemTime::now())
    }

    pub fn tick_fast_at(&mut self, now: SystemTime) -> FastTickResultDto {
        let reloaded = self.reload_if_modified_externally(now);
        let due_ids = self.scheduler.tick(&self.config, now);
        let due = self.build_due_notifications(due_ids);
        self.apply_effective_language();

        let off_label = if self.cached_labels_lang == i18n::code() {
            self.cached_labels.off.clone()
        } else {
            i18n::tr("off")
        };

        let mut items = Vec::with_capacity(self.config.reminders.len());
        for r in &self.config.reminders {
            let remaining = self.scheduler.remaining(r.id, now);
            let countdown_text = if !self.config.enabled {
                String::new()
            } else if !r.enabled {
                off_label.clone()
            } else {
                remaining.map(scheduler::clock).unwrap_or_default()
            };
            items.push(CountdownItemDto {
                id: r.id,
                remaining_secs: remaining.map(|d| d.as_secs()),
                countdown_text,
            });
        }

        let status_text = self.compute_status_text(now);
        let tray_tooltip = format!("Taktos — {status_text}");

        FastTickResultDto {
            status_text,
            tray_tooltip,
            items,
            due,
            needs_full_sync: reloaded,
        }
    }

    /// Event-driven sleep duration (ms) for hidden/minimized background timer.
    /// Returns -1 when paused or no reminders are enabled (zero background wakeups).
    pub fn next_due_ms(&self) -> i64 {
        self.next_due_ms_at(SystemTime::now())
    }

    pub fn next_due_ms_at(&self, now: SystemTime) -> i64 {
        if !self.config.enabled {
            return -1;
        }
        match self.scheduler.next(&self.config, now) {
            None => -1,
            Some((_, left)) => {
                let raw = left.as_millis().min(MAX_BACKGROUND_SLEEP_MS as u128) as i64;
                raw.clamp(MIN_BACKGROUND_SLEEP_MS, MAX_BACKGROUND_SLEEP_MS)
            }
        }
    }

    pub fn set_master(&mut self, on: bool) -> AppStateDto {
        let now = SystemTime::now();
        if self.config.enabled != on {
            self.config.enabled = on;
            self.scheduler.restart_all(&self.config, now);
            self.persist();
        }
        self.snapshot_at(now)
    }

    pub fn set_reminder_enabled(&mut self, id: u32, on: bool) -> AppStateDto {
        let now = SystemTime::now();
        let changed = if let Some(r) = self.config.get_mut(id) {
            if r.enabled != on {
                r.enabled = on;
                true
            } else {
                false
            }
        } else {
            false
        };
        if changed {
            if let Some(r) = self.config.reminders.iter().find(|r| r.id == id) {
                self.scheduler.restart(&self.config, r, now);
            }
            self.persist();
        }
        self.snapshot_at(now)
    }

    pub fn set_reminder_minutes(&mut self, id: u32, minutes: u32) -> AppStateDto {
        let now = SystemTime::now();
        let clamped = minutes.clamp(MIN_MINUTES, MAX_MINUTES);
        let changed = if let Some(r) = self.config.get_mut(id) {
            if r.minutes != clamped {
                r.minutes = clamped;
                true
            } else {
                false
            }
        } else {
            false
        };
        if changed {
            if let Some(r) = self.config.reminders.iter().find(|r| r.id == id) {
                self.scheduler.restart(&self.config, r, now);
            }
            self.persist();
        }
        self.snapshot_at(now)
    }

    pub fn rename_reminder(&mut self, id: u32, text: &str) -> AppStateDto {
        self.apply_effective_language();
        if let Some(r) = self.config.get_mut(id) {
            let old = r.name.clone();
            r.rename(text);
            if r.name != old {
                self.persist();
            }
        }
        self.snapshot()
    }

    pub fn add_reminder(&mut self) -> AddReminderResultDto {
        let now = SystemTime::now();
        let id = self.config.next_id();
        let new_r = Reminder::preset(id, i18n::NEW_PRESET, 30, true);
        self.scheduler.restart(&self.config, &new_r, now);
        self.config.reminders.push(new_r);
        self.persist();
        AddReminderResultDto {
            created_id: id,
            state: self.snapshot_at(now),
        }
    }

    pub fn delete_reminder(&mut self, id: u32) -> AppStateDto {
        let before = self.config.reminders.len();
        self.config.reminders.retain(|r| r.id != id);
        if self.config.reminders.len() != before {
            self.scheduler.remove(id);
            self.persist();
        }
        self.snapshot()
    }

    pub fn snooze(&mut self, id: u32, minutes: u32) -> AppStateDto {
        let now = SystemTime::now();
        let mins = if minutes == 0 {
            DEFAULT_SNOOZE_MINUTES
        } else {
            minutes.clamp(MIN_MINUTES, MAX_MINUTES)
        };
        self.scheduler
            .snooze(id, Duration::from_secs(u64::from(mins) * 60), now);
        self.snapshot_at(now)
    }

    pub fn set_language(&mut self, code: &str) -> AppStateDto {
        let trimmed = code.trim();
        let next = if trimmed.is_empty() || trimmed.eq_ignore_ascii_case("auto") {
            None
        } else {
            Some(i18n::resolve(trimmed).to_string())
        };
        if self.config.language != next {
            self.config.language = next;
            self.persist();
        }
        self.refresh_cached_labels();
        self.snapshot()
    }

    pub fn set_tray_icon(&mut self, style: &str) -> AppStateDto {
        let norm = style.trim().to_ascii_lowercase();
        let next = match norm.as_str() {
            "clock" | "timer" | "bell" | "pulse" | "ring" => Some(norm),
            _ => None,
        };
        if self.config.tray_icon != next {
            self.config.tray_icon = next;
            self.persist();
        }
        self.snapshot()
    }

    pub fn available_languages() -> Vec<LanguageInfo> {
        i18n::available_languages()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::i18n::test_support::LangGuard;
    use std::sync::atomic::{AtomicU64, Ordering};

    fn temp_config(tag: &str) -> PathBuf {
        static COUNTER: AtomicU64 = AtomicU64::new(0);
        let n = COUNTER.fetch_add(1, Ordering::Relaxed);
        let dir = std::env::temp_dir().join(format!(
            "taktos_eng_test_{}_{}_{}",
            tag,
            std::process::id(),
            n
        ));
        let _ = std::fs::remove_dir_all(&dir);
        std::fs::create_dir_all(&dir).unwrap();
        dir.join("config.toml")
    }

    #[test]
    fn full_lifecycle_add_rename_adjust_snooze_delete() {
        let _g = LangGuard::set("en");
        let path = temp_config("lifecycle");
        let mut eng = TaktosEngine::new_with_path(path.clone(), "en-US");
        let s0 = eng.snapshot();
        assert!(s0.is_first_run);
        assert!(s0.enabled);
        assert_eq!(s0.reminders.len(), 5);
        assert_eq!(s0.reminders[0].display_name, "Drink water");

        // Add reminder
        let added = eng.add_reminder();
        assert_eq!(added.created_id, 6);
        assert_eq!(added.state.reminders.len(), 6);
        assert_eq!(added.state.reminders[5].display_name, "New reminder");

        // Rename reminder
        let renamed = eng.rename_reminder(6, "Feed the cat");
        assert_eq!(renamed.reminders[5].display_name, "Feed the cat");

        // Switch language -> presets translate, custom name stays!
        let es = eng.set_language("es-MX");
        assert_eq!(es.effective_language, "es-MX");
        assert_eq!(es.reminders[0].display_name, "Tomar agua");
        assert_eq!(es.reminders[5].display_name, "Feed the cat");

        // Adjust minutes
        let adj = eng.set_reminder_minutes(6, 45);
        assert_eq!(adj.reminders[5].minutes, 45);

        // Snooze
        let sn = eng.snooze(6, 5);
        assert!(sn.reminders[5].remaining_secs.unwrap() <= 300);

        // Delete
        let del = eng.delete_reminder(6);
        assert_eq!(del.reminders.len(), 5);

        // Master off
        let off = eng.set_master(false);
        assert!(!off.enabled);
        assert_eq!(off.status_text, "En pausa");

        // poll_due returns empty immediately when paused, and next_due_ms returns -1 (zero wakeups)
        assert!(eng.poll_due().is_empty());
        assert_eq!(eng.next_due_ms(), -1);

        // Resume and verify fast tick + positive next_due_ms
        let on = eng.set_master(true);
        assert!(on.enabled);
        let next_ms = eng.next_due_ms();
        assert!((250..=15_000).contains(&next_ms));
        let fast = eng.tick_fast();
        assert!(!fast.needs_full_sync);
        assert_eq!(fast.items.len(), 5);

        let _ = std::fs::remove_dir_all(path.parent().unwrap());
    }
}
