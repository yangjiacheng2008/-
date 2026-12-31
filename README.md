# 触控板开关 · TouchpadSwitch

一个给 Windows 笔记本用的轻量小工具：**一键禁用 / 恢复触控板**，防止打字时误触。单个 exe、绿色免安装。

![已启用](screenshots/01-main.png)
![已禁用](screenshots/03-disabled.png)

## 功能

- **一键切换**：主界面大按钮，在“禁用触控板 / 恢复触控板”之间切换。
- **全局热键**：`Ctrl + Alt + T` 快速禁用 / 恢复（窗口在托盘中也有效）。
- **关闭到托盘**：点 ×、Alt+F4 只隐藏到托盘并在气泡提示，不退出程序。
- **托盘菜单**：打开主窗口 / 禁用或恢复触控板 / 退出并恢复触控板。
- **退出自动恢复**：通过“退出并恢复触控板”退出时，自动把被本程序禁用的触控板恢复。
- **重启后仍保持禁用**（可选）：勾选后禁用是持久的，重启电脑触控板仍保持禁用，直到在此程序里点“恢复触控板”。
- **登录 Windows 时自动运行**（可选）：通过“任务计划程序”的登录触发器以最高权限在托盘静默启动，登录时不弹 UAC。
- **诊断**：右上角“诊断”可查看识别到的设备节点、状态与错误码，便于排查。

## 系统要求

- Windows 10 / Windows 11（64 位）。
- .NET Framework 4.8（Windows 10 1903 及以后自带，无需额外安装）。
- 需要管理员权限：禁用 / 恢复设备节点是系统级操作，启动时会弹出 UAC，请选择“是”。

## 使用方法

1. 双击运行 `TouchpadSwitch.exe`，在 UAC 提示中点“是”。
2. 状态卡片显示“触控板已启用”时，点蓝色 **禁用触控板**；显示“触控板已禁用”时，点绿色 **恢复触控板**。
3. 想更快：任何时候按 `Ctrl + Alt + T` 切换（窗口隐藏到托盘时也有效）。
4. 关闭窗口（×）会最小化到托盘；要彻底退出，请点托盘菜单或界面右下角的 **退出并恢复**，它会先恢复触控板再退出。

### 两个选项

| 选项 | 作用 |
| --- | --- |
| 重启后仍保持禁用 | 禁用时带上“持久”标志，重启后依旧禁用；恢复时清除。**注意**：勾选后若电脑重启，开机时触控板仍是禁用状态，重新打开本程序点“恢复触控板”即可。 |
| 登录 Windows 时自动运行 | 注册登录触发的计划任务（名称 `TouchpadSwitch_Autostart`），登录后以最高权限启动到托盘（参数 `--minimized`）。取消勾选即删除任务。 |

### 如果程序被强制关闭了怎么办

- 没有勾选“重启后仍保持禁用”时：重启电脑后系统会重新启用触控板（非持久禁用只在当前会话有效）。
- 勾选了“重启后仍保持禁用”时：重新运行本程序（管理员），点“恢复触控板”。
- 也可以随时在“设备管理器”里找到“鼠标和其他指针设备”下的触摸板，右键“启用设备”。

## 工作原理与安全设计

- 通过 Windows 的 SetupAPI / Configuration Manager API 枚举 **鼠标类（Mouse）+ HID 类** 的设备节点，用 HID Usage Page (`0x0D` 数字化仪) / Usage (`0x05` 触摸板) 以及设备名（Touchpad / 触摸板 / Precision Touchpad 等）识别触控板，再调用 `CM_Disable_DevNode` / `CM_Enable_DevNode` 切换启用状态。
- **只处理被识别为触控板、且不是外接鼠标的设备节点**（含它关联的 HID 集合）；外接鼠标、键盘不受影响。
- 禁用默认是 **非持久** 的（`CM_DISABLE_UI_NOT_OK`，不含 `CM_DISABLE_PERSIST`），重启即恢复；只有勾选“重启后仍保持禁用”才会加上持久位。
- 程序关闭 / 退出时若有被本程序禁用的设备会自动恢复；崩溃窗口的异常处理也会写 `%LOCALAPPDATA%\TouchpadSwitch\error.log`。
- 设置保存在 `%LOCALAPPDATA%\TouchpadSwitch\settings.ini`（`persist=1`、当前已禁用的设备 ID 等）。

## 已验证（本机真机测试）

测试环境：Windows 10.0.26300，HID 标准触摸板（`HID\UNIW0001`，2 个关联设备节点）。

- 通过界面按钮禁用：设备管理状态变为 `CM_PROB_DISABLED`，界面变绿显示“恢复触控板”；点“恢复触控板”后设备回到 `CM_PROB_NONE`、运行正常。
- 勾选“重启后仍保持禁用”后禁用：注册表设备 `ConfigFlags` 的持久位被置上，恢复后清除。
- 全局热键 `Ctrl + Alt + T` 可禁用 / 恢复。
- 关闭到托盘后进程仍存活，热键仍可切换，重新打开窗口正常（句柄不变）。
- “退出并恢复触控板”可恢复设备并退出进程。
- 另外通过 API 级自动测试验证了：禁用、扫描、恢复、持久禁用、持久恢复。

> 说明：“登录 Windows 时自动运行”与“重启电脑后仍保持禁用”的跨重启行为按系统机制实现，本机验证到注册表持久位 / 任务创建逻辑层面，未实际重启电脑验证。开发期间的测试脚本和日志不包含在本仓库中，也不属于程序运行所需文件。

## 源码与构建

源码在 `src\`（C#，.NET Framework 4.x WinForms，无第三方依赖）：

- `Native.cs`：SetupAPI / Configuration Manager / HID / Win32 的 P/Invoke。
- `DeviceManager.cs`：触控板识别、`Scan`、`Disable`、`Enable`、诊断文本。
- `MainForm.cs`：主界面、托盘、热键、设置与退出恢复逻辑。
- `UiHelpers.cs`：圆角卡片、圆角按钮、触控板图标、托盘图标。
- `Program.cs`：入口、管理员权限检测、单实例、诊断模式。
- `AppSettings.cs`：读写 `%LOCALAPPDATA%\TouchpadSwitch\settings.ini`。
- `AutoStart.cs`：任务计划程序自启；`app.manifest`：高 DPI 感知清单。

重新生成 `dist\TouchpadSwitch.exe`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

`build.ps1` 使用系统自带的 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译，无需 Visual Studio 或 Windows SDK。

---

版本 1.0 · 2026-12-31
