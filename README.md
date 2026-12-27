# AntigravityLidGuard

[简体中文](README.zh-CN.md) | **English**

A lightweight, zero-dependency Windows system tray daemon that keeps your laptop and network awake when closing the lid on AC power while **Google Antigravity** is running — preventing Windows **Modern Standby (S0)** from freezing Antigravity Remote Control or dropping network connections — while automatically locking the screen on lid close and hibernating safely if unplugged while closed.

---

## Why This Exists

On Windows 11 laptops with **Modern Standby (S0 Low Power Idle)**, closing the lid or letting the lock screen turn off the display immediately puts the system into S0 standby:

- **Desktop Activity Moderator (DAM)** freezes desktop applications (including Antigravity), causing remote sessions and background tasks to go offline.
- Wi-Fi / PCIe / USB network adapters enter low-power sleep or get throttled, interrupting long-lived connections.

**AntigravityLidGuard** manages this dynamically via native Win32 APIs (`powrprof.dll`, `user32.dll`, `kernel32.dll`) — **no Administrator rights or UAC prompts required**, and **battery (DC) power settings are never modified**.

---

## Behavior Overview

| Condition | AC Power Settings Applied | When Closing the Lid / Unplugging |
| :--- | :--- | :--- |
| **Plugged in (AC) + Antigravity running** (window open or minimized in background) | Automatically switches active AC scheme to Keep-Awake: Lid Action = `Do Nothing`, Console Lock Display Off = `Never`, PCIe ASPM = `Off`, USB Selective Suspend = `Disabled`, plus `ES_SYSTEM_REQUIRED` wake lock | Instantly locks the workstation (`LockWorkStation()`) via hardware lid-switch event while keeping CPU, network, and Antigravity active |
| **Plugged in (AC) + Antigravity exited** (10s debounce to survive restarts/updates) | Automatically restores baseline AC settings (`baseline.json`) and releases wake lock | Normal Windows sleep |
| **On Battery (DC)** | Immediately restores baseline AC settings and releases wake lock; DC battery settings are untouched | Normal Windows battery sleep |
| **Unplugged while lid is already closed (AC → DC)** | Immediately drops Keep-Awake and starts a 10-second grace timer (cancelled if replugged or lid opened) | Automatically triggers **Hibernate** (default, zero heat/drain in a backpack) or **Sleep**, switchable in tray menu |

---

## Installation

**Requirements**: Windows 10 / 11 (64-bit). No runtime or SDK installation needed.

### Option 1: Download Prebuilt Release (Recommended)

1. Go to the [Releases](https://github.com/xyberic/AntigravityLidGuard/releases/latest) page and download **`AntigravityLidGuard-v1.0.0-win-x64.zip`**.
2. Extract the archive to a permanent folder of your choice (for example `C:\Tools\AntigravityLidGuard`).
   > Avoid keeping it inside `Downloads` or temporary folders if you plan to enable startup on login.
3. *(Optional)* Verify the file hash against `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\AntigravityLidGuard-v1.0.0-win-x64.zip -Algorithm SHA256
   ```
4. Launch the tray daemon:
   - Double-click **`AntigravityLidGuard.exe`**, or run:
     ```powershell
     powershell -ExecutionPolicy Bypass -File .\control-start.ps1
     ```
   - *(If Windows Defender SmartScreen prompts on first launch because the binary is unsigned, click **More info → Run anyway**, or build it yourself using Option 2.)*
5. Enable startup on Windows login (no admin required):
   - Right-click the tray dot icon (`agy守护`) → check **开机自动启动** (Run at startup), or run:
     ```powershell
     Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
     ```

### Option 2: Build from Source (Zero External Dependencies)

Compiles directly using the built-in Windows `.NET Framework 4.x` C# compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) — no Visual Studio or .NET SDK required.

```powershell
git clone https://github.com/xyberic/AntigravityLidGuard.git
cd AntigravityLidGuard

# Compile AntigravityLidGuard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Run built-in self-tests (state machines, privilege & AC power roundtrip checks)
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--test' -Wait
Get-Content .\selftest.txt

# Enable autostart and launch in system tray
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
powershell -ExecutionPolicy Bypass -File .\control-start.ps1
```

### Quick Verification

1. Plug in your charger and open **Google Antigravity** → the tray icon turns **green**.
2. Close your laptop lid and open it again → Windows should immediately show the **Lock Screen**, while your remote session stays online.
3. *(Optional)* Open `guard.log` from the tray menu to confirm `Open -> Closed -> LockWorkStation() called (ok=True)`.

### Uninstall

Run the included uninstall script to stop the daemon, remove the login autostart entry, and restore default AC power settings:

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

Then delete the folder.

---

## Architecture

```mermaid
flowchart LR
    HW["Win32 Power Events<br/>(Lid Switch / AC-DC)"] --> WND["PowerEventWindow"]
    PROC["Process Poll (3s)<br/>Antigravity.exe"] --> SM["GuardStateMachine<br/>(10s Exit Debounce)"]
    WND --> SM
    WND --> UP["UnplugWhileClosedPolicy<br/>(10s Grace Delay)"]
    SM --> CTRL["PowerProfileController<br/>(powrprof.dll AC-only)"]
    WND -- "Open -> Closed<br/>(KeepAwake Active)" --> LOCK["LockWorkStation()"]
    UP -- "AC -> DC while Closed<br/>(Grace Elapsed)" --> HIB["SetSuspendState()<br/>Hibernate / Sleep"]
```

### Project Layout

```text
AntigravityLidGuard/
├── src/
│   ├── NativeMethods.cs           # Win32 P/Invoke & power setting GUIDs
│   ├── Config.cs                  # AC baseline & unplug protection config (JSON)
│   ├── Logger.cs                  # Bounded rolling log writer (256 KB cap)
│   ├── PowerProfileController.cs  # AC-only powrprof.dll read/write & suspend helper
│   ├── Policies.cs                # Pure state machines (KeepAwake & Unplug-while-closed)
│   ├── PowerEventWindow.cs        # Hidden NativeWindow for hardware lid/power events
│   ├── AutostartManager.cs        # HKCU\...\Run registry helper
│   ├── GuardTrayContext.cs        # System tray UI & lifecycle orchestration
│   └── Program.cs                 # Entrypoint, single-instance mutex, CLI & self-tests
├── baseline.json                  # Restored AC baseline & unplug action settings
├── build.ps1                      # Zero-dependency build via built-in .NET 4.x csc.exe
├── control-start.ps1              # Detached startup wrapper (safe for redirected stdout)
├── control-stop.ps1               # Graceful stop + AC baseline restore
└── uninstall.ps1                  # Stop daemon, remove autostart, restore AC baseline
```

---

## System Tray & CLI Reference

### Tray Icon & Menu

Hovering over the tray dot displays `agy守护`:
- **Green dot**: Keep-Awake + Lid Auto-Lock active (AC + Antigravity running)
- **Gray dot**: Normal mode (on battery or Antigravity not running)

Right-click the tray icon to:
- View live status (`AC/DC`, `Antigravity` running state, `Open/Closed` lid state)
- Switch **Unplug-while-lid-closed protection**: `Hibernate (Recommended)` / `Sleep` / `Off`
- Toggle **Run at Windows startup**
- Open `guard.log`
- **Restore default power settings & exit**

### CLI Flags

| Flag | Description |
| :--- | :--- |
| `--test` | Runs automated state-machine, privilege, and AC power roundtrip checks (`selftest.txt`) |
| `--stop` | Sends `WM_CLOSE` to the running instance for graceful exit and baseline restore |
| `--restore` | Restores baseline AC power settings from `baseline.json` and clears wake lock |
| `--install-autostart` | Registers current-user login autostart in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` |
| `--uninstall-autostart` | Removes the current-user login autostart entry |

---

## Configuration (`baseline.json`)

```json
{
  "LidActionAc": 1,
  "VideoConLockAc": 30,
  "PcieAspmAc": 2,
  "UsbSelectiveSuspendAc": 1,
  "UnplugLidAction": "Hibernate",
  "UnplugLidDelaySeconds": 10
}
```

- `LidActionAc`: AC lid-close action restored in Normal mode (`1` = Sleep, `0` = Do Nothing, `2` = Hibernate).
- `VideoConLockAc`: AC lock-screen display-off timeout in seconds restored in Normal mode (`30` = 30s).
- `PcieAspmAc`: AC PCIe Link State Power Management restored in Normal mode (`2` = Maximum savings).
- `UsbSelectiveSuspendAc`: AC USB Selective Suspend restored in Normal mode (`1` = Enabled).
- `UnplugLidAction`: Action triggered when unplugged while lid is closed (`"Hibernate"`, `"Sleep"`, or `"Off"`).
- `UnplugLidDelaySeconds`: Grace delay in seconds (`3`–`120`, default `10`) before suspending on unplug.

---

## Notes & Tips

- **Antigravity App settings**: Keep **Run in background** enabled; turning off Antigravity's built-in **Keep computer awake** is recommended so battery sleep is strictly respected when unplugged.
- **Thermals**: Do not place a plugged-in, lid-closed laptop inside a bag or on soft bedding while Keep-Awake is active. Once unplugged, the 10-second Hibernate guard automatically powers the laptop down safely.
- **Switching Windows Power Plans**: If you switch between Power Saver / Balanced / High Performance / Ultimate plans while Keep-Awake is active, `AntigravityLidGuard` automatically detects the scheme change and re-applies AC keep-awake settings.

---

## License

[MIT](LICENSE)
