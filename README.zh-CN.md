# AntigravityLidGuard（agy守护）

**简体中文** | [English](README.md)

一个极轻量、零第三方依赖的 Windows 系统托盘守护程序。用于在 **插电且 Google Antigravity 运行中** 时，防止 Windows 11 **Modern Standby（S0 低电量待机）** 在合盖或锁屏后冻结 Antigravity 远程遥控或中断网络连接；同时在合盖瞬间自动锁屏，并在合盖拔电时自动深度休眠以防装包发烫。

---

## 背景痛点

在支持 **Modern Standby（S0）** 的现代 Windows 11 笔记本上，只要合盖或锁屏后显示器熄灭，系统就会立即进入 S0 低电量待机：

- **Desktop Activity Moderator（DAM）** 会直接冻结传统桌面进程（包括 Antigravity），导致远程遥控离线与后台任务中断；
- Wi-Fi / PCIe / USB 网卡会被压入低功耗状态或限流，导致长连接断开。

**AntigravityLidGuard** 直接调用 Windows 原生 Win32 API（`powrprof.dll`、`user32.dll`、`kernel32.dll`）实现动态管控：**全程无需管理员权限与 UAC 弹窗**，且**绝不修改电池（DC）模式下的任何电源策略**。

---

## 工作逻辑一览

| 当前场景 | 交流电（AC）策略 | 合盖 / 拔电行为 |
| :--- | :--- | :--- |
| **插着电 + Antigravity 运行中**（前台或后台驻留） | 自动切换当前电源方案的 AC 参数：合盖 `不采取任何操作`、锁屏灭屏 `从不`、关闭 PCIe ASPM 与 USB 选择性暂停，并持有 `ES_SYSTEM_REQUIRED` 系统唤醒锁 | 监听硬件合盖开关，合盖瞬间**毫秒级自动锁屏**（`LockWorkStation()`），电脑、网络与 Antigravity 保持在线 |
| **插着电 + Antigravity 已退出**（含 10 秒防重启抖动） | 自动恢复 `baseline.json` 中记录的默认 AC 参数并释放唤醒锁 | 恢复 Windows 正常合盖睡眠 |
| **使用电池（DC）** | 立刻撤销保活并释放唤醒锁；电池（DC）电源策略全程一丝不动 | 遵循 Windows 原生电池睡眠规则 |
| **合着盖子中途拔掉电源（AC → DC）** | 立刻退出保活并启动 **10 秒安全缓冲**（期间插回电源或掀盖自动取消） | 10 秒后自动进入 **深度休眠（Hibernate）**（装包 0 耗电、0 发烫），可在托盘菜单切换为「睡眠」或「关闭」 |

---

## 安装指南

**环境要求**：Windows 10 / 11（64 位），无需额外安装运行库或 SDK。

### 方式一：直接下载 Release 开箱即用（推荐）

1. 前往 [Releases](https://github.com/xyberic/AntigravityLidGuard/releases/latest) 页面，下载 **`AntigravityLidGuard-v1.0.0-win-x64.zip`**。
2. 解压到一个固定目录（例如 `C:\Tools\AntigravityLidGuard`）。
   > 如需开启开机自启，请勿放在临时目录或随时会清理的 `下载` 目录。
3. *（可选）* 核对安装包 SHA-256 校验值（与 Release 中的 `SHA256SUMS.txt` 对比）：
   ```powershell
   Get-FileHash .\AntigravityLidGuard-v1.0.0-win-x64.zip -Algorithm SHA256
   ```
4. 启动程序：
   - 直接双击 **`AntigravityLidGuard.exe`**，或在 PowerShell 中运行：
     ```powershell
     powershell -ExecutionPolicy Bypass -File .\control-start.ps1
     ```
   - *（由于未购买商业代码签名证书，首次运行若触发 Windows SmartScreen 提示，点击「更多信息 → 仍要运行」即可；如需完全自编译，请看方式二。）*
5. 开启开机自启（无需管理员权限）：
   - 右键右下角托盘圆点（悬停显示 `agy守护`）→ 勾选 **开机自动启动**；或执行：
     ```powershell
     Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
     ```

### 方式二：从源码编译安装（零依赖）

直接调用 Windows 内置的 `.NET Framework 4.x` 编译器（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`），无需安装 Visual Studio 或 .NET SDK：

```powershell
git clone https://github.com/xyberic/AntigravityLidGuard.git
cd AntigravityLidGuard

# 1. 编译生成 AntigravityLidGuard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. 运行内置自检（验证状态机、休眠权限与 AC 电源读写）
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--test' -Wait
Get-Content .\selftest.txt

# 3. 开启开机自启并启动到系统托盘
Start-Process -FilePath .\AntigravityLidGuard.exe -ArgumentList '--install-autostart' -Wait
powershell -ExecutionPolicy Bypass -File .\control-start.ps1
```

### 快速验证是否生效

1. 插上电源并打开 **Google Antigravity** → 托盘小圆点变为**绿色**。
2. 合上笔记本盖子再重新打开 → 应直接进入 Windows **锁屏界面**，同时远程会话与网络保持在线。
3. *（可选）* 右键托盘 → **查看运行日志**，可看到 `Open -> Closed` 与 `LockWorkStation() called (ok=True)` 记录。

### 卸载方式

运行内置卸载脚本即可停止进程、取消开机自启并恢复默认交流电源策略：

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

随后直接删除程序目录即可。

---

## 架构概览

```mermaid
flowchart LR
    HW["Win32 硬件电源事件<br/>(合盖开关 / AC-DC 切换)"] --> WND["PowerEventWindow"]
    PROC["进程检测 (3s)<br/>Antigravity.exe"] --> SM["GuardStateMachine<br/>(10s 退出防抖)"]
    WND --> SM
    WND --> UP["UnplugWhileClosedPolicy<br/>(10s 拔电缓冲)"]
    SM --> CTRL["PowerProfileController<br/>(powrprof.dll 仅改 AC)"]
    WND -- "开盖 -> 合盖<br/>(保活激活中)" --> LOCK["LockWorkStation()<br/>自动锁屏"]
    UP -- "合盖下 AC -> DC<br/>(缓冲结束)" --> HIB["SetSuspendState()<br/>深度休眠 / 睡眠"]
```

### 目录结构

```text
AntigravityLidGuard/
├── src/
│   ├── NativeMethods.cs           # Win32 P/Invoke 声明与电源设置 GUID
│   ├── Config.cs                  # 默认 AC 基线与合盖拔电保护配置 (JSON)
│   ├── Logger.cs                  # 有界滚动日志写入器（上限 256 KB）
│   ├── PowerProfileController.cs  # 仅 AC 电源读写、唤醒锁与休眠控制
│   ├── Policies.cs                # 纯状态机逻辑（保活防抖 & 合盖拔电策略）
│   ├── PowerEventWindow.cs        # 隐藏 NativeWindow，接收硬件合盖与电源消息
│   ├── AutostartManager.cs        # HKCU\...\Run 开机自启管理
│   ├── GuardTrayContext.cs        # 系统托盘界面、菜单与生命周期协调
│   └── Program.cs                 # 程序入口、单实例互斥锁、CLI 与自检测试
├── baseline.json                  # 默认 AC 电源基线与拔电保护配置
├── build.ps1                      # 使用 Windows 内置 .NET 4.x csc.exe 零依赖编译
├── control-start.ps1              # 独立进程启动脚本（避免父终端重定向句柄阻塞）
├── control-stop.ps1               # 优雅退出（清理托盘图标 + 还原 AC 电源基线）
└── uninstall.ps1                  # 一键停止、移除自启并还原电源设置
```

---

## 托盘菜单与命令行参数

### 系统托盘说明

鼠标悬停在托盘圆点上显示 `agy守护`：
- **绿色圆点**：保活 + 合盖自动锁屏生效中（插电且 Antigravity 运行中）
- **灰色圆点**：正常模式（电池供电或 Antigravity 未运行）

右键菜单支持：
- 查看实时状态（插电/电池、Antigravity 运行态、开盖/合盖态）
- 切换 **合盖拔电保护（10 秒）**：`深度休眠（推荐，装包 0 发烫）` / `睡眠（秒醒）` / `关闭`
- 开关 **开机自动启动**
- 查看运行日志（`guard.log`）
- **恢复默认电源并退出**

### 命令行参数

| 参数 | 说明 |
| :--- | :--- |
| `--test` | 运行内置自动化自检并输出结果至 `selftest.txt` |
| `--stop` | 向正在运行的实例发送 `WM_CLOSE` 实现优雅退出与策略还原 |
| `--restore` | 按 `baseline.json` 立即恢复默认 AC 电源策略并释放唤醒锁 |
| `--install-autostart` | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 开机自启 |
| `--uninstall-autostart` | 移除当前用户开机自启项 |

---

## 配置文件（`baseline.json`）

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

- `LidActionAc`：正常模式下还原的插电合盖动作（`1` = 睡眠，`0` = 不采取任何操作，`2` = 休眠）。
- `VideoConLockAc`：正常模式下还原的插电锁屏灭屏超时，单位秒（默认 `30`）。
- `PcieAspmAc`：正常模式下还原的插电 PCIe 链接状态电源管理（`2` = 最大节能）。
- `UsbSelectiveSuspendAc`：正常模式下还原的插电 USB 选择性暂停（`1` = 已启用）。
- `UnplugLidAction`：合盖拔电后的保护动作（`"Hibernate"` / `"Sleep"` / `"Off"`）。
- `UnplugLidDelaySeconds`：合盖拔电缓冲秒数（`3`–`120`，默认 `10`）。

---

## 使用建议

- **Antigravity App 设置**：保持 **Run in background（后台运行）** 开启；建议关闭 Antigravity 自带的 **Keep computer awake**，交由本程序按「仅插电保活」统一接管，确保拔电时电池睡眠绝对生效。
- **散热提醒**：插电合盖保活时请将笔记本放在硬质桌面，切勿插电合盖塞包或覆盖软物；拔掉电源 10 秒后程序会自动触发深度休眠彻底断电。
- **电源计划联动**：在保活状态下切换 Windows 电源计划（节能 / 平衡 / 高性能 / 卓越性能）时，程序会自动识别新方案并同步应用 AC 保活参数。

---

## 开源协议

[MIT](LICENSE)
