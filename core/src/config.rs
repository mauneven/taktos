//! `%LOCALAPPDATA%\Taktos\config.toml`: the master switch, optional language,
//! and the reminder list.
//!
//! A reminder Taktos created (`preset = "water"`) has no stored name, so it
//! follows the active language. Once the user renames it, the text is stored
//! in `name` and never touched again. Minutes and on/off state are independent
//! of the name.

use serde::{Deserialize, Serialize};
use std::collections::HashSet;
use std::io::Write;
use std::path::Path;

use crate::{i18n, paths};

pub const MIN_MINUTES: u32 = 1;
pub const MAX_MINUTES: u32 = 120;

fn yes() -> bool {
    true
}

#[derive(Serialize, Deserialize, Clone, Debug, PartialEq)]
pub struct Reminder {
    pub id: u32,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub preset: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub name: Option<String>,
    pub minutes: u32,
    #[serde(default = "yes")]
    pub enabled: bool,
}

impl Reminder {
    pub fn preset(id: u32, preset: &str, minutes: u32, enabled: bool) -> Self {
        Reminder {
            id,
            preset: Some(preset.to_string()),
            name: None,
            minutes,
            enabled,
        }
    }

    /// The user's own name, or the preset's name in the current language.
    pub fn display_name(&self) -> String {
        self.name
            .clone()
            .or_else(|| self.preset.as_deref().and_then(i18n::preset_name))
            .unwrap_or_default()
    }

    /// Text typed in the name field. Typing the preset's own translation
    /// back keeps the reminder localized; anything else is a custom name.
    pub fn rename(&mut self, text: &str) {
        let localized = self.preset.as_deref().and_then(i18n::preset_name);
        if localized.as_deref() == Some(text) {
            self.name = None;
        } else {
            self.name = Some(text.to_string());
        }
    }
}

#[derive(Serialize, Deserialize, Clone, Debug, PartialEq)]
pub struct Config {
    #[serde(default = "yes")]
    pub enabled: bool,
    /// Optional explicit language code (e.g. `"en"`, `"es-MX"`).
    /// When `None`, Taktos follows the Windows display language automatically.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub language: Option<String>,
    /// System tray icon style: `"app"`, `"clock"`, `"timer"`, `"bell"`, `"pulse"`, `"ring"`.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub tray_icon: Option<String>,
    #[serde(default, rename = "reminder")]
    pub reminders: Vec<Reminder>,
}

impl Default for Config {
    fn default() -> Self {
        let reminders = i18n::PRESETS
            .iter()
            .enumerate()
            .map(|(i, (preset, minutes, enabled))| {
                Reminder::preset(i as u32 + 1, preset, *minutes, *enabled)
            })
            .collect();
        Config {
            enabled: true,
            language: None,
            tray_icon: None,
            reminders,
        }
    }
}

pub enum Loaded {
    /// No config existed; defaults were written.
    FirstRun(Config),
    Existing(Config),
}

impl Config {
    pub fn load() -> Loaded {
        Config::load_from(&paths::config_file())
    }

    pub fn save(&self) -> std::io::Result<()> {
        self.save_to(&paths::config_file())
    }

    /// Reads a config file. A missing file is a first run: defaults are written.
    /// A broken file is kept aside as `*.toml.broken`.
    pub fn load_from(path: &Path) -> Loaded {
        match std::fs::read_to_string(path) {
            Ok(raw) => match toml::from_str::<Config>(&raw) {
                Ok(mut cfg) => {
                    cfg.sanitize();
                    Loaded::Existing(cfg)
                }
                Err(err) => {
                    let backup = path.with_extension("toml.broken");
                    let _ = std::fs::remove_file(&backup);
                    let _ = std::fs::rename(path, &backup);
                    eprintln!(
                        "taktos: {} is invalid ({err}); moved it to {} and started fresh",
                        path.display(),
                        backup.display()
                    );
                    let cfg = Config::default();
                    let _ = cfg.save_to(path);
                    Loaded::Existing(cfg)
                }
            },
            Err(_) => {
                let cfg = Config::default();
                if let Err(err) = cfg.save_to(path) {
                    eprintln!("taktos: could not write {}: {err}", path.display());
                }
                Loaded::FirstRun(cfg)
            }
        }
    }

    fn sanitize(&mut self) {
        if let Some(ref lang) = self.language {
            let trimmed = lang.trim();
            if trimmed.is_empty() || trimmed.eq_ignore_ascii_case("auto") {
                self.language = None;
            } else {
                self.language = Some(i18n::resolve(trimmed).to_string());
            }
        }

        if let Some(ref icon) = self.tray_icon {
            let norm = icon.trim().to_ascii_lowercase();
            self.tray_icon = match norm.as_str() {
                "clock" | "timer" | "bell" | "pulse" | "ring" => Some(norm),
                _ => None,
            };
        }

        let mut seen = HashSet::new();
        let mut next = self.reminders.iter().map(|r| r.id).max().unwrap_or(0);
        for r in &mut self.reminders {
            r.minutes = r.minutes.clamp(MIN_MINUTES, MAX_MINUTES);
            if r.id == 0 || !seen.insert(r.id) {
                next += 1;
                r.id = next;
                seen.insert(r.id);
            }
        }
    }

    /// Atomic write: a crash mid-save never leaves a half-written config.
    pub fn save_to(&self, path: &Path) -> std::io::Result<()> {
        if let Some(dir) = path.parent() {
            std::fs::create_dir_all(dir)?;
        }
        let body = toml::to_string_pretty(self).map_err(std::io::Error::other)?;
        let tmp = path.with_extension("toml.tmp");
        {
            let mut f = std::fs::File::create(&tmp)?;
            f.write_all(
                b"# Taktos reminders: every `minutes`, a notification, then the clock restarts.\n\
                  # `preset` reminders follow the active language until you give them a `name`.\n\n",
            )?;
            f.write_all(body.as_bytes())?;
            f.sync_all()?;
        }
        // On Windows `std::fs::rename` fails if the target exists; replace cleanly.
        if path.exists() {
            let _ = std::fs::remove_file(path);
        }
        std::fs::rename(&tmp, path)
    }

    pub fn next_id(&self) -> u32 {
        self.reminders.iter().map(|r| r.id).max().unwrap_or(0) + 1
    }

    pub fn get_mut(&mut self, id: u32) -> Option<&mut Reminder> {
        self.reminders.iter_mut().find(|r| r.id == id)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::i18n::test_support::LangGuard;
    use std::sync::atomic::{AtomicU64, Ordering};

    fn temp_dir(tag: &str) -> std::path::PathBuf {
        static COUNTER: AtomicU64 = AtomicU64::new(0);
        let n = COUNTER.fetch_add(1, Ordering::Relaxed);
        let dir = std::env::temp_dir().join(format!(
            "taktos_cfg_test_{}_{}_{}",
            tag,
            std::process::id(),
            n
        ));
        let _ = std::fs::remove_dir_all(&dir);
        std::fs::create_dir_all(&dir).unwrap();
        dir
    }

    #[test]
    fn roundtrip() {
        let cfg = Config::default();
        let text = toml::to_string_pretty(&cfg).unwrap();
        assert!(!text.contains("name ="), "presets must not store a name");
        let back: Config = toml::from_str(&text).unwrap();
        assert_eq!(cfg, back);
    }

    #[test]
    fn rename_keeps_or_breaks_localization() {
        let _g = LangGuard::set("en");
        let mut r = Reminder::preset(1, "water", 20, true);
        let localized = r.display_name();
        r.rename(&localized);
        assert_eq!(r.name, None);
        r.rename("Agua!");
        assert_eq!(r.name.as_deref(), Some("Agua!"));
        assert_eq!(r.display_name(), "Agua!");
    }

    #[test]
    fn sanitize_fixes_ids_and_ranges() {
        let mut cfg: Config = toml::from_str(
            r#"
            [[reminder]]
            id = 1
            name = "a"
            minutes = 0
            [[reminder]]
            id = 1
            name = "b"
            minutes = 999
            "#,
        )
        .unwrap();
        cfg.sanitize();
        assert!(cfg.enabled);
        assert_eq!(cfg.reminders[0].minutes, MIN_MINUTES);
        assert_eq!(cfg.reminders[1].minutes, MAX_MINUTES);
        assert_ne!(cfg.reminders[0].id, cfg.reminders[1].id);
        assert!(cfg.reminders[1].enabled);
    }

    #[test]
    fn first_run_writes_defaults_and_survives_edits() {
        let dir = temp_dir("first_run");
        let path = dir.join("config.toml");
        let Loaded::FirstRun(mut cfg) = Config::load_from(&path) else {
            panic!("missing file should be FirstRun");
        };
        assert_eq!(cfg, Config::default());
        assert!(path.is_file());

        cfg.reminders[0].minutes = 55;
        cfg.reminders[2].rename("Walk the dog");
        cfg.save_to(&path).unwrap();

        let Loaded::Existing(back) = Config::load_from(&path) else {
            panic!("second load should be Existing");
        };
        assert_eq!(back, cfg);
        assert!(
            std::fs::read_to_string(&path)
                .unwrap()
                .starts_with("# Taktos reminders")
        );
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn broken_file_is_backed_up() {
        let dir = temp_dir("broken");
        let path = dir.join("config.toml");
        std::fs::write(&path, "this is [not toml").unwrap();
        let Loaded::Existing(cfg) = Config::load_from(&path) else {
            panic!("broken file should not be FirstRun");
        };
        assert_eq!(cfg, Config::default());
        let kept = dir.join("config.toml.broken");
        assert_eq!(std::fs::read_to_string(kept).unwrap(), "this is [not toml");
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn defaults_match_pharos() {
        let cfg = Config::default();
        assert!(cfg.enabled);
        let minutes: Vec<u32> = cfg.reminders.iter().map(|r| r.minutes).collect();
        assert_eq!(minutes, [20, 24, 40, 10, 30]);
        let on: Vec<bool> = cfg.reminders.iter().map(|r| r.enabled).collect();
        assert_eq!(on, [true, false, true, true, true]);
    }
}
