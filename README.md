<p align="left">
  <img src="app/Assets/Taktos.svg" width="64" height="64" alt="Taktos icon" />
</p>

# Taktos

Gentle, native **Windows 11** interval reminders built with **WinUI 3 (Windows App SDK)** + a **100% Rust core engine** (`taktos_core.dll`).

Every *N* minutes, a Windows 11 notification arrives. Then the clock starts over. Inspired directly by [Pharos](https://github.com/mauneven/pharos) and engineered with the same native Windows 11 Fluent architecture as **Skopos** and **Sonor**.

## Highlights

- **Effortless, Native Windows 11 Fluent UI (`app/`)**:
  - Authentic `MicaBackdrop` (Mica Alt), seamless extended Windows 11 titlebar, `Segoe UI Variable`, and `Segoe Fluent Icons`, automatically matching Windows Light and Dark themes.
  - **Pick the minutes**: Drag any reminder's slider (`1` to `120` minutes). The live tabular countdown on the right restarts automatically each time a notification fires.
  - **Check what you want**: Unchecked reminders stay quiet. The master switch at the top pauses or resumes everything at once.
  - **Edit in place**: Click the pencil (`e`) to rename or delete reminders, create new ones with **+ New reminder**, toggle **Start at login**, or pick any of the **50 built-in languages** (defaults automatically to your Windows language, including full RTL layout for Arabic, Persian, Hebrew, and Urdu).
  - **Native Windows 11 Notifications**: Fires native Windows 11 Action Center toast notifications with a one-click **Snooze 5 min** button.
  - **Lives quietly in the System Tray**: Closing the window hides it to the tray and trims its working set — reminders keep running silently in the background.
- **100% Rust Core Engine (`core/` → `taktos_core.dll`)**:
  - Exact Pharos scheduler: per-reminder clocks, quiet sleep-wake recovery (after sleep, clocks restart quietly instead of firing a backlog), and live TOML config reload.
  - Saves everything cleanly to `%LOCALAPPDATA%\Taktos\config.toml` (built-in preset reminders follow your language until you rename them).

## Keyboard Shortcuts

| Key | Action |
| --- | --- |
| `j` `k` / `↑` `↓` | Move between reminders |
| `h` `l` / `←` `→` | Fewer / more minutes (`Shift`: ±5 min) |
| `Space` / `Enter` | Turn a reminder on or off |
| `t` | Pause or resume everything |
| `e` | Toggle edit mode |
| `n` `r` `x` | New, rename, delete |
| `Esc` / `Ctrl+W` | Exit edit mode, or hide to tray |

## Command Line

```text
Taktos.exe               Open the window (focuses existing instance if running)
Taktos.exe --background  Start quietly in the system tray
Taktos.exe --toggle      Show or hide the window
Taktos.exe --snooze <id> Snooze reminder <id> for 5 minutes
```

## Building & Installing

```powershell
.\scripts\build-release.ps1
.\scripts\install-local.ps1
```

## License

MIT License — see [LICENSE](LICENSE).
