//! Filesystem paths for Taktos configuration on Windows.

use std::path::PathBuf;

pub fn config_dir() -> PathBuf {
    if let Ok(custom) = std::env::var("TAKTOS_CONFIG_DIR") {
        if !custom.trim().is_empty() {
            return PathBuf::from(custom);
        }
    }
    if let Some(dirs) = directories::BaseDirs::new() {
        return dirs.data_local_dir().join("Taktos");
    }
    if let Ok(local_app_data) = std::env::var("LOCALAPPDATA") {
        return PathBuf::from(local_app_data).join("Taktos");
    }
    PathBuf::from(".").join("Taktos")
}

pub fn config_file() -> PathBuf {
    config_dir().join("config.toml")
}
