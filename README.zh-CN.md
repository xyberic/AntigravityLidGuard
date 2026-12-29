# LidGuard

**简体中文** | [English](README.md)

一个轻量、零第三方依赖的 Windows 系统托盘守护程序。用于在选定的应用或 CLI 工具运行时，防止 Windows 11 **Modern Standby（S0 低电量待机）** 在合盖或锁屏后冻结远程会话或中断网络；支持多进程预设与自定义添加、合盖自动锁屏、独立 10 秒延迟开关、仅电池守护模式（含“仅本次有效”）以及合盖断电保护。

---

## 背景说明

在支持 **Modern Standby（S0）** 的 Windows 11 笔记本上，合盖或锁屏灭屏后会直接进入 S0 低电量待机：

- **Desktop Activity Moderator（DAM）** 会冻结传统桌面进程与命令行工具，导致远程会话离线与后台任务暂停；
- Wi-Fi / PCIe / USB 网卡会进入低功耗状态或被限流，导致长连接中断。

**LidGuard** 直接调用 Windows 原生 Win32 API（`powrprof.dll`、`user32.dll`、`kernel32.dll`）动态切换电源参数：**无需管理员权限与 UAC 弹窗**，退出或目标进程关闭后自动恢复默认电源设置。

---

## 支持的守护进程

内置常用预设（在托盘「设置...」中自由勾选）：
- **Antigravity**（`Antigravity.exe`、`Antigravity IDE.exe`，默认勾选）
- **WorkBuddy**（`WorkBuddy.exe`）
- **OpenCode**（`opencode.exe`、`opencode-cli.exe`，同时兼容 Node/Bun 启动）
- **Claude Code**（`claude.exe`，同时兼容 Node/Bun 启动）
- **UU远程**（`GameViewer.exe`、`GameViewerServer.exe`、`UURemote.exe`）
- **Codex**（`codex.exe`，同时兼容 Node/Bun/Python 启动）

同时也支持**自定义添加任意进程**：可直接输入进程名（如 `ToDesk.exe`），或点击「选择...」从当前正在运行的进程列表中一键添加。

---

## 工作逻辑一览

| 当前场景 | 电源策略 | 合盖 / 断电行为 |
| :--- | :--- | :--- |
| **插电 + 任一已勾选进程运行中** | 自动应用当前方案的 AC 守护参数（合盖不操作、锁屏不灭屏、关闭 PCIe ASPM 与 USB 选择性暂停）并持有 `ES_SYSTEM_REQUIRED` | 合盖瞬间自动锁屏（`LockWorkStation()`），电脑、网络与目标进程保持在线 |
| **插电 + 已勾选进程均未运行** | 恢复 `baseline.json` 中的默认 AC 参数（可在设置中单独开关 10 秒延迟） | 正常睡眠 |
| **未插电（使用电池）— `不守护`（默认）** | 立刻撤销 AC 守护；不改动电池（DC）电源策略 | 遵循原生电池睡眠；若合盖状态下断电，按设定执行 `休眠` / `睡眠` / `关闭`（可单独开关 10 秒延迟） |
| **未插电（使用电池）— `仅本次有效`** | 临时应用电池（DC）守护参数；下次亮屏或开盖后自动切回 `不守护` 并恢复默认 DC 参数 | 合盖自动锁屏并在电池模式下保持在线，下次亮屏自动失效 |
| **未插电（使用电池）— `允许守护`** | 目标进程运行期间插电与电池下均保持守护；退出后自动恢复默认 DC 参数 | 合盖自动锁屏并在电池模式下保持在线 |

---

## 安装指南

**环境要求**：Windows 10 / 11（64 位），无需额外运行库或 SDK。

### 方式一：下载 Release 直接运行

1. 前往 [Releases](https://github.com/xyberic/LidGuard/releases) 页面下载压缩包。
2. 解压至固定目录（例如 `C:\Tools\LidGuard`）。
3. *（可选）* 核对 `SHA256SUMS.txt` 校验值：
   ```powershell
   Get-FileHash .\LidGuard-*-win-x64.zip -Algorithm SHA256
   ```
4. 双击 **`LidGuard.exe`**（或运行 `powershell -ExecutionPolicy Bypass -File .\control-start.ps1`）。
5. 右键或双击右下角托盘圆点（`LidGuard`）打开「设置...」勾选要守护的进程或开启开机自启。

### 方式二：从源码编译

直接使用 Windows 内置的 `.NET Framework 4.x` 编译器（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）：

```powershell
git clone https://github.com/xyberic/LidGuard.git
cd LidGuard

# 1. 编译 LidGuard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. 运行内置自检
Start-Process -FilePath .\LidGuard.exe -ArgumentList '--test' -Wait
Get-Content .\selftest.txt

# 3. 注册开机自启并启动到托盘
Start-Process -FilePath .\LidGuard.exe -ArgumentList '--install-autostart' -Wait
powershell -ExecutionPolicy Bypass -File .\control-start.ps1
```

### 卸载

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

脚本会停止进程、取消开机自启，并恢复默认 AC / DC 电源策略。

---

## 架构概览

```mermaid
flowchart LR
    HW["Win32 硬件电源事件<br/>(合盖 / 电源 / 屏幕)"] --> WND["PowerEventWindow"]
    PROC["ProcessMonitor (3s)<br/>预设 + 自定义 + CLI"] --> SM["GuardStateMachine"]
    WND --> SM
    WND --> ONCE["OnceBatteryTracker"]
    WND --> UP["UnplugWhileClosedPolicy"]
    SM --> CTRL["PowerProfileController<br/>(powrprof.dll AC / DC)"]
    WND -- "开盖 -> 合盖<br/>(守护中)" --> LOCK["LockWorkStation()<br/>自动锁屏"]
    UP -- "合盖下断电" --> HIB["SetSuspendState()<br/>休眠 / 睡眠"]
```

### 目录结构

```text
LidGuard/
├── src/
│   ├── NativeMethods.cs           # Win32 P/Invoke、Per-Monitor DPI 与电源 GUID
│   ├── Config.cs                  # 预设与自定义进程列表、AC/DC 默认基线配置
│   ├── ProcessMonitor.cs          # 单次快照进程匹配 + CLI 命令行按需检测
│   ├── TrayIconFactory.cs         # 4 倍超采样高 DPI 原生托盘指示灯
│   ├── Logger.cs                  # 有界滚动日志写入器（上限 256 KB）
│   ├── PowerProfileController.cs  # AC/DC 电源读写、唤醒锁与休眠控制
│   ├── Policies.cs                # 状态机（守护、合盖断电、仅本次电池模式）
│   ├── PowerEventWindow.cs        # 隐藏 NativeWindow，接收硬件合盖/电源/屏幕消息
│   ├── SettingsForm.cs            # 高 DPI 原生 WinForms 设置与进程选择窗口
│   ├── AutostartManager.cs        # HKCU\...\Run 开机自启管理
│   ├── GuardTrayContext.cs        # 系统托盘菜单与生命周期协调
│   └── Program.cs                 # 程序入口、单实例互斥锁、CLI 与自检测试
├── baseline.json                  # 默认 AC/DC 基线与用户配置
├── build.ps1                      # 使用 Windows 内置 .NET 4.x csc.exe 编译
├── control-start.ps1              # 独立进程启动脚本
├── control-stop.ps1               # 优雅退出并恢复默认电源策略
└── uninstall.ps1                  # 一键停止、移除自启并恢复电源设置
```

---

## 托盘菜单、设置项与命令行参数

鼠标悬停在高分托盘圆点上显示 `LidGuard`（**青蓝色** = 守护中，**浅灰色** = 正常模式）。

右键菜单（双击托盘图标可直接打开设置）：
- **状态行**：实时显示模式、电源状态、当前命中的守护进程与开合盖状态
- **设置...**：
  - **守护进程**：自由勾选预设，或手动输入 / 点击「选择...」添加自定义进程
  - **未插电（使用电池）时**：`不守护` / `仅本次有效`（下次亮屏或开盖后自动关闭） / `允许守护`
  - **延迟设置**（两项独立开关）：`守护进程退出后延迟 10 秒`、`合盖断电后延迟 10 秒`
  - **合盖断电保护**：`休眠` / `睡眠` / `关闭`
- **开机自动启动**
- **查看运行日志**
- **恢复默认电源并退出**

### 命令行参数

| 参数 | 说明 |
| :--- | :--- |
| `--test` | 运行内置状态机、多进程匹配、高分图标、权限与 AC/DC 电源读写自检（输出至 `selftest.txt`） |
| `--stop` | 向正在运行的实例发送 `WM_CLOSE` 实现优雅退出与策略还原 |
| `--restore` | 按 `baseline.json` 恢复默认 AC 与 DC 电源策略 |
| `--install-autostart` | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 开机自启 |
| `--uninstall-autostart` | 移除当前用户开机自启项 |

---

## 开源协议

[MIT](LICENSE)
