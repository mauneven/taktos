//! Native Rust C-ABI library (`taktos_core.dll`) for Taktos.

pub mod config;
pub mod engine;
pub mod i18n;
pub mod paths;
pub mod scheduler;

use engine::TaktosEngine;
use serde::Serialize;
use std::ffi::{c_char, CStr, CString};
use std::sync::{Mutex, OnceLock};

static ENGINE: OnceLock<Mutex<TaktosEngine>> = OnceLock::new();

fn engine_with_locale(locale: &str) -> &'static Mutex<TaktosEngine> {
    ENGINE.get_or_init(|| Mutex::new(TaktosEngine::new(locale)))
}

fn engine() -> &'static Mutex<TaktosEngine> {
    engine_with_locale("en")
}

#[derive(Serialize)]
struct FfiEnvelope<T: Serialize> {
    ok: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    data: Option<T>,
    #[serde(skip_serializing_if = "Option::is_none")]
    error: Option<String>,
}

fn to_c_json<T: Serialize>(result: Result<T, String>) -> *mut c_char {
    let env = match result {
        Ok(data) => FfiEnvelope {
            ok: true,
            data: Some(data),
            error: None,
        },
        Err(err) => FfiEnvelope {
            ok: false,
            data: None,
            error: Some(err),
        },
    };
    let json = serde_json::to_string(&env)
        .unwrap_or_else(|_| r#"{"ok":false,"error":"Serialization failed"}"#.to_string());
    CString::new(json)
        .unwrap_or_else(|_| CString::new(r#"{"ok":false,"error":"Invalid UTF-8"}"#).unwrap())
        .into_raw()
}

unsafe fn from_c_str(ptr: *const c_char) -> String {
    if ptr.is_null() {
        return String::new();
    }
    CStr::from_ptr(ptr).to_string_lossy().into_owned()
}

#[no_mangle]
pub unsafe extern "C" fn taktos_init(system_locale: *const c_char) -> *mut c_char {
    let locale = from_c_str(system_locale);
    let guard = match engine_with_locale(&locale).lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.snapshot()))
}

#[no_mangle]
pub unsafe extern "C" fn taktos_free_string(ptr: *mut c_char) {
    if !ptr.is_null() {
        let _ = CString::from_raw(ptr);
    }
}

#[no_mangle]
pub extern "C" fn taktos_get_state() -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.refresh_snapshot()))
}

#[no_mangle]
pub extern "C" fn taktos_tick() -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.tick()))
}

/// Lightweight per-second tick for visible countdown patching (~80% smaller JSON payload).
#[no_mangle]
pub extern "C" fn taktos_tick_fast() -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.tick_fast()))
}

/// Event-driven sleep duration in milliseconds for background timer (-1 = sleep indefinitely).
#[no_mangle]
pub extern "C" fn taktos_next_due_ms() -> i64 {
    let guard = match engine().lock() {
        Ok(g) => g,
        Err(_) => return 2000,
    };
    guard.next_due_ms()
}

/// Zero-allocation fast path for hidden/minimized background polling:
/// returns NULL when no reminders are due, avoiding all JSON serialization and heap allocations.
#[no_mangle]
pub extern "C" fn taktos_poll_due() -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(_) => return std::ptr::null_mut(),
    };
    let due = guard.poll_due();
    if due.is_empty() {
        return std::ptr::null_mut();
    }
    to_c_json(Ok(due))
}

#[no_mangle]
pub extern "C" fn taktos_set_master(enabled: bool) -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.set_master(enabled)))
}

#[no_mangle]
pub extern "C" fn taktos_set_reminder_enabled(id: u32, enabled: bool) -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.set_reminder_enabled(id, enabled)))
}

#[no_mangle]
pub extern "C" fn taktos_set_reminder_minutes(id: u32, minutes: u32) -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.set_reminder_minutes(id, minutes)))
}

#[no_mangle]
pub unsafe extern "C" fn taktos_rename_reminder(
    id: u32,
    text: *const c_char,
) -> *mut c_char {
    let name = from_c_str(text);
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.rename_reminder(id, &name)))
}

#[no_mangle]
pub extern "C" fn taktos_add_reminder() -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.add_reminder()))
}

#[no_mangle]
pub extern "C" fn taktos_delete_reminder(id: u32) -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.delete_reminder(id)))
}

#[no_mangle]
pub extern "C" fn taktos_snooze(id: u32, minutes: u32) -> *mut c_char {
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.snooze(id, minutes)))
}

#[no_mangle]
pub unsafe extern "C" fn taktos_set_language(code: *const c_char) -> *mut c_char {
    let lang = from_c_str(code);
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.set_language(&lang)))
}

#[no_mangle]
pub unsafe extern "C" fn taktos_set_tray_icon(style: *const c_char) -> *mut c_char {
    let icon = from_c_str(style);
    let mut guard = match engine().lock() {
        Ok(g) => g,
        Err(e) => return to_c_json::<()>(Err(format!("Engine lock poisoned: {e}"))),
    };
    to_c_json(Ok(guard.set_tray_icon(&icon)))
}

#[no_mangle]
pub extern "C" fn taktos_get_languages() -> *mut c_char {
    to_c_json(Ok(TaktosEngine::available_languages()))
}
