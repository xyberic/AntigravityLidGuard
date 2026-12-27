# AntigravityLidGuard

[简体中文](README.zh-CN.md) | **English**

A lightweight, zero-dependency Windows system tray daemon that keeps your laptop and network awake when closing the lid while **Google Antigravity** is running — preventing Windows **Modern Standby (S0)** from freezing Antigravity Remote Control or interrupting network connections — with automatic workstation lock on lid close, configurable battery keep-awake mode, and unplug-while-closed power protection.

---

## Why This Exists

On Windows 11 laptops with **Modern Standby (S0 Low Power Idle)**, closing the lid or letting the lock screen turn off the display puts the system into S0 standby:

- **Desktop Activity Moderator (DAM)** freezes desktop applications (including Antigravity), causing remote sessions and background tasks to go offline.
- Wi-Fi / PCIe / USB network adapters enter low-power sleep or get throttled, dropping long-lived connections.

**AntigravityLidGuard** manages this dynamically via native Win32 APIs (`powrprof.dll`, `user32.dll`, `kernel32.dll`) — **no Administrator rights or UAC prompts required**, and baseline power settings are automatically restored when idle or on exit.

---

## Behavior Overview

| Condition | Power Settings Applied | Lid Close / Unplug Behavior |
| :--- | :--- | :--- |
| **AC power + Antigravity running** | Switches active AC scheme to Keep-Awake (`LidAction=0`, `VideoConLock=0`, `ASPM=0`, `UsbSuspend=0`) and holds `ES_SYSTEM_REQUIRED` | Instantly locks the workstation (`LockWorkStation()`) on physical lid close while keeping CPU, network, and Antigravity active |
| **AC power + Antigravity exited** | Restores baseline AC settings from `baseline.json` (with optional 10s delay to tolerate restarts) | Normal Windows sleep |
| **Battery (DC) — Battery mode `Off` (default)** | Immediately restores baseline AC settings; DC settings are untouched | Normal Windows battery sleep; if unplugged while lid is closed, triggers configured action (`Hibernate` / `Sleep` / `Off`, with optional 10s delay) |
| **Battery (DC) — Battery mode `Once`** | Keeps DC settings awake for the current cycle; automatically resets to `Off` and restores DC baseline on the next screen-on / lid-open | Locks on lid close and stays awake on battery until the next time the screen wakes or lid opens |
| **Battery (DC) — Battery mode `Always`** | Applies Keep-Awake to DC settings whenever Antigravity is running; restores DC baseline when Antigravity exits or daemon stops | Locks on lid close and stays awake on battery |

---

## Installation

**Requirements**: Windows 10 / 11 (64-bit). No external runtime or SDK needed.

### Option 1: Download Prebuilt Release

1. Download the latest archive from the [Releases](https://github.com/xyberic/AntigravityLidGuard/releases/latest) page.
2. Extract it to a permanent folder (for example `C:\Tools\AntigravityLidGuard`).
3. *(Optional)* Verify the archive against `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\AntigravityLidGuard-*-win-x64.zip -Algorithm SHA256
   ```
4. Launch **`AntigravityLidGuard.exe`** (or run `powershell -ExecutionPolicy Bypass -File .\control-start.ps1`).
5. Right-click the tray icon (`agy守护`) to enable startup on login or open **Settings**.

### Option 2: Build from Source

Compiles directly with the built-in Windows `.NET Framework 4.x` compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`):

```powershell
git clone https://github.com/xyberic/AntigravityLidGuard.git
cd AntigravityLidGuard

# Compile AntigravityLidGuard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Run built-in self-tests
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--test' -Wait
Get-Content .\selftest.txt

# Enable autostart and launch in system tray
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
powershell -ExecutionPolicy Bypass -File .\control-start.ps1
```

### Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

Stops the daemon, removes the login autostart entry, and restores baseline AC/DC power settings.

---

## Architecture

```mermaid
flowchart LR
    HW["Win32 Power Events<br/>(Lid / AC-DC / Display)"] --> WND["PowerEventWindow"]
    PROC["Process Poll (3s)<br/>Antigravity.exe"] --> SM["GuardStateMachine"]
    WND --> SM
    WND --> ONCE["OnceBatteryTracker"]
    WND --> UP["UnplugWhileClosedPolicy"]
    SM --> CTRL["PowerProfileController<br/>(powrprof.dll AC & DC)"]
    WND -- "Open -> Closed<br/>(KeepAwake Active)" --> LOCK["LockWorkStation()"]
    UP -- "AC -> DC while Closed" --> HIB["SetSuspendState()<br/>Hibernate / Sleep"]
```

### Project Layout

```text
AntigravityLidGuard/
├── src/
│   ├── NativeMethods.cs           # Win32 P/Invoke & power setting GUIDs
│   ├── Config.cs                  # Baseline AC/DC & user settings (JSON)
│   ├── Logger.cs                  # Bounded rolling log writer (256 KB cap)
│   ├── PowerProfileController.cs  # AC/DC powrprof.dll read/write & suspend helper
│   ├── Policies.cs                # Pure state machines (KeepAwake, Unplug, Once-battery)
│   ├── PowerEventWindow.cs        # Hidden NativeWindow for hardware lid/power/display events
│   ├── SettingsForm.cs            # Native WinForms settings dialog
│   ├── AutostartManager.cs        # HKCU\...\Run registry helper
│   ├── GuardTrayContext.cs        # System tray icon, menu & lifecycle coordinator
│   └── Program.cs                 # Entrypoint, single-instance mutex, CLI & self-tests
├── baseline.json                  # Restored AC/DC baseline & user settings
├── build.ps1                      # Zero-dependency build via built-in .NET 4.x csc.exe
├── control-start.ps1              # Detached startup wrapper
├── control-stop.ps1               # Graceful stop + baseline power restore
└── uninstall.ps1                  # Stop daemon, remove autostart, restore baseline
```

---

## Tray Menu, Settings & CLI

Hovering over the tray dot displays `agy守护` (**green** = active, **gray** = normal).

Right-click menu (or double-click icon to open Settings):
- **Status line**: live mode, power source, Antigravity status, lid state
- **设置... (Settings)**:
  - **Battery keep-awake**: `Off` / `Once` (auto-disables on next screen-on or lid-open) / `Always`
  - **Delay toggles (independent)**: toggle 10s delay after Antigravity exits; toggle 10s delay after unplugging while lid is closed
  - **Unplug-while-closed action**: `Hibernate` / `Sleep` / `Off`
- **开机自动启动 (Run at startup)**
- **查看运行日志 (Open log)**
- **恢复默认电源并退出 (Restore default power & exit)**

### CLI Flags

| Flag | Description |
| :--- | :--- |
| `--test` | Runs automated policy, privilege, and AC/DC power roundtrip checks (`selftest.txt`) |
| `--stop` | Sends `WM_CLOSE` to the running instance for graceful exit and baseline restore |
| `--restore` | Restores baseline AC and DC power settings from `baseline.json` |
| `--install-autostart` | Registers current-user login autostart in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` |
| `--uninstall-autostart` | Removes the current-user login autostart entry |

---

## License

[MIT](LICENSE)
