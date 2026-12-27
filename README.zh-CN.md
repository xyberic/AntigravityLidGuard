# AntigravityLidGuard（agy守护）

**简体中文** | [English](README.md)

一个轻量、零第三方依赖的 Windows 系统托盘守护程序。用于在 **Google Antigravity 运行中** 防止 Windows 11 **Modern Standby（S0 低电量待机）** 在合盖或锁屏后冻结远程遥控或中断网络；支持合盖自动锁屏、独立的 10 秒延迟开关、仅电池守护模式（含“仅本次有效，下次亮屏自动关闭”）以及合盖断电保护。

---

## 背景说明

在支持 **Modern Standby（S0）** 的 Windows 11 笔记本上，合盖或锁屏灭屏后会直接进入 S0 低电量待机：

- **Desktop Activity Moderator（DAM）** 会冻结传统桌面进程（包括 Antigravity），导致远程会话离线与后台任务暂停；
- Wi-Fi / PCIe / USB 网卡会进入低功耗状态或被限流，导致长连接中断。

**AntigravityLidGuard** 直接调用 Windows 原生 Win32 API（`powrprof.dll`、`user32.dll`、`kernel32.dll`）动态切换电源参数：**无需管理员权限与 UAC 弹窗**，退出或条件不满足时自动恢复默认电源设置。

---

## 工作逻辑一览

| 当前场景 | 电源策略 | 合盖 / 断电行为 |
| :--- | :--- | :--- |
| **插电 + Antigravity 运行中** | 自动应用当前方案的 AC 守护参数（合盖不操作、锁屏不灭屏、关闭 PCIe ASPM 与 USB 选择性暂停）并持有 `ES_SYSTEM_REQUIRED` | 合盖瞬间自动锁屏（`LockWorkStation()`），电脑、网络与 Antigravity 保持在线 |
| **插电 + Antigravity 已退出** | 恢复 `baseline.json` 中的默认 AC 参数（可在设置中单独开关 10 秒延迟） | 正常睡眠 |
| **仅电池 — 电池守护 `关闭`（默认）** | 立刻撤销 AC 守护；不改动电池（DC）电源策略 | 遵循原生电池睡眠；若合盖状态下断电，按设定执行 `休眠` / `睡眠` / `关闭`（可单独开关 10 秒延迟） |
| **仅电池 — 电池守护 `仅本次有效`** | 临时应用电池（DC）守护参数；下次亮屏或开盖后自动切回 `关闭` 并恢复默认 DC 参数 | 合盖自动锁屏并在电池模式下保持在线，下次亮屏自动失效 |
| **仅电池 — 电池守护 `始终启用`** | Antigravity 运行期间同步应用电池（DC）守护；退出后自动恢复默认 DC 参数 | 合盖自动锁屏并在电池模式下保持在线 |

---

## 安装指南

**环境要求**：Windows 10 / 11（64 位），无需额外运行库或 SDK。

### 方式一：下载 Release 直接运行

1. 前往 [Releases](https://github.com/xyberic/AntigravityLidGuard/releases/latest) 页面下载压缩包。
2. 解压至固定目录（例如 `C:\Tools\AntigravityLidGuard`）。
3. *（可选）* 核对 `SHA256SUMS.txt` 校验值：
   ```powershell
   Get-FileHash .\AntigravityLidGuard-*-win-x64.zip -Algorithm SHA256
   ```
4. 双击 **`AntigravityLidGuard.exe`**（或运行 `powershell -ExecutionPolicy Bypass -File .\control-start.ps1`）。
5. 右键右下角托盘图标（`agy守护`）可勾选开机自启或打开「设置」。

### 方式二：从源码编译

直接使用 Windows 内置的 `.NET Framework 4.x` 编译器（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）：

```powershell
git clone https://github.com/xyberic/AntigravityLidGuard.git
cd AntigravityLidGuard

# 1. 编译 AntigravityLidGuard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. 运行内置自检
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--test' -Wait
Get-Content .\selftest.txt

# 3. 注册开机自启并启动到托盘
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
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
    PROC["进程检测 (3s)<br/>Antigravity.exe"] --> SM["GuardStateMachine"]
    WND --> SM
    WND --> ONCE["OnceBatteryTracker"]
    WND --> UP["UnplugWhileClosedPolicy"]
    SM --> CTRL["PowerProfileController<br/>(powrprof.dll AC / DC)"]
    WND -- "开盖 -> 合盖<br/>(守护中)" --> LOCK["LockWorkStation()<br/>自动锁屏"]
    UP -- "合盖下断电" --> HIB["SetSuspendState()<br/>休眠 / 睡眠"]
```

### 目录结构

```text
AntigravityLidGuard/
├── src/
│   ├── NativeMethods.cs           # Win32 P/Invoke 与电源设置 GUID
│   ├── Config.cs                  # AC/DC 默认基线与用户配置 (JSON)
│   ├── Logger.cs                  # 有界滚动日志写入器（上限 256 KB）
│   ├── PowerProfileController.cs  # AC/DC 电源读写、唤醒锁与休眠控制
│   ├── Policies.cs                # 状态机（守护、合盖断电、仅本次电池模式）
│   ├── PowerEventWindow.cs        # 隐藏 NativeWindow，接收硬件合盖/电源/屏幕消息
│   ├── SettingsForm.cs            # 原生 WinForms 设置窗口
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

鼠标悬停在托盘圆点上显示 `agy守护`（**绿色** = 守护中，**灰色** = 正常模式）。

右键菜单（双击托盘图标可直接打开设置）：
- **状态行**：实时显示模式、电源状态、Antigravity 状态与开合盖状态
- **设置...**：
  - **仅电池时启用守护**：`关闭` / `仅本次有效`（下次亮屏或开盖后自动关闭） / `始终启用`
  - **延迟设置**（两项独立开关）：`关闭 Antigravity 后延迟 10 秒`、`合盖断电后延迟 10 秒`
  - **合盖断电保护**：`休眠` / `睡眠` / `关闭`
- **开机自动启动**
- **查看运行日志**
- **恢复默认电源并退出**

### 命令行参数

| 参数 | 说明 |
| :--- | :--- |
| `--test` | 运行内置状态机、权限与 AC/DC 电源读写自检（输出至 `selftest.txt`） |
| `--stop` | 向正在运行的实例发送 `WM_CLOSE` 实现优雅退出与策略还原 |
| `--restore` | 按 `baseline.json` 恢复默认 AC 与 DC 电源策略 |
| `--install-autostart` | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 开机自启 |
| `--uninstall-autostart` | 移除当前用户开机自启项 |

---

## 开源协议

[MIT](LICENSE)
