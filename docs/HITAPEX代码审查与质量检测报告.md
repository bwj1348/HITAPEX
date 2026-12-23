# HITAPEX 代码审查与质量检测报告

> **审查日期**：2026-11-30  
> **代码基线**：当前工作区（含未提交修改）  
> **审查范围**：主程序 `HITAPEX.csproj` + `installer/` 下 Setup / Uninstaller / Installer.Core  
> **审查方式**：全量源码阅读、模块交叉核对、`dotnet build` 编译验证  
> **排除范围**：基座参数页及基座专属未完成区域（详见 §2.2）

---

## 1. 执行摘要

### 1.1 编译验证结果

| 工程 | 结果 | 错误 | 警告 |
|---|---|---|---|
| `HITAPEX.csproj` | 成功 | 0 | 36 |
| `HITAPEX.Setup.csproj` | 成功 | 0 | 2 |
| `HITAPEX.Uninstaller.csproj` | 成功 | 0 | 0 |

结论：项目**不存在语法错误**，可以正常编译。现有的 36 个主程序警告主要来自可空性（CS8602 / CS8618 / CS8625）和一处未等待的 `BeginInvoke`（CS4014），建议纳入 CI 门禁逐步清零。

### 1.2 问题统计

| 级别 | 数量 | 说明 |
|---|---|---|
| P0 严重 | 10 项 | 发布阻断、安全、数据破坏、启动挂起 |
| P1 高 | 19 组 | 稳定性、并发、数据一致性、主要功能缺陷 |
| P2 中低 | 14 组 | 可维护性、性能、冗余、体验问题 |
| 架构专项 | 7 个主题 | 分层、重复、数据源、可观测性、测试、依赖、权限 |

### 1.3 总体评价

**做得较好的部分**

- USB 发现 / 通道 / 协议 / 固件升级分层清晰，`Build*` 与 `Parse*` 成对设计，协议扩展成本低。
- 遥测侧有 `validFlags` 掩码、`Pack=1` 的 512B 结构体、固定步长 60Hz 循环，协议边界考虑较完整。
- 预设导入有字段完整性与值域校验，本地化采用标记扩展统一驱动文案/字体/间距。
- 安装器与主程序分层独立，安装器具备流式解压、备份、静默更新、AOT 卸载器等工程化设计。

**主要风险**

1. **串口协议层缺少帧重组与应答关联**，在真实并发/高频遥测下可能错帧，固件升级存在“假成功”风险。
2. **异步生命周期与 CTS 管理薄弱**：遥测 `Dispose` 不停止、固件升级共享 CTS、多个“置位后提前 return”的锁泄漏。
3. **持久化普遍非原子**：本地缓存、预设缓存、遥测配置直接覆盖写，崩溃/断电可能损坏用户数据。
4. **安装器信任边界不足**：Zip Slip、默认路径阻断、失败状态卡死、卸载器任意目录删除。
5. **凭证与配置硬编码**：Strapi Token、内网地址在四个服务中重复出现，反编译即可获取。

---

## 2. 审查范围与方法

### 2.1 已审查模块

| 模块 | 主要文件 |
|---|---|
| 应用外壳 | `App.xaml.cs`、`MainWindow.xaml.cs`、`SplashWindow.xaml.cs`、`ViewModels/*` |
| 设备参数 UI | `Views/DeviceParameters/*`（不含 `BaseParameterControl`） |
| 主页面 | `HomeUserControl`、`GameUserControl`、`SettingsUserControl`、`LoginPopup`、`HelpUserControl`、`DeviceUserControl` |
| USB / HID / 固件 | `Services/Usb/*`、`Models/Usb/*` |
| 遥测 | `TelemetryAPI`、`TelemetryService`、`TelemetryPacketBuilder`、`TelemetryConfigService`、`TelemetrySupportService`、`TelemetryUdpSettingsService`、`TelemetryAutoStartService` |
| 数据 / API / 预设 | `Services/Data/*`、`PresetService`、`PresetApplyService`、`PresetEncryptor`、`DevicePresetStateService`、`DevicePresetNameRefreshService` |
| 游戏集成 | `GameLauncher`、`GameProcessMonitor`、`GameProcessRegistry`、`SteamInstallService` |
| 基础设施 | `Helpers/*`、`Controls/*`、`Properties/Settings.Designer.cs`、`app.manifest` |
| 安装器 | `installer/HITAPEX.Setup/*`、`installer/Installer.Core/*`、`installer/HITAPEX.Uninstaller/*` |

### 2.2 排除项

按用户要求，以下“基座功能尚未完善”的区域不作为问题清单对象：

- `Views/DeviceParameters/BaseParameterControl.xaml.cs` 中的 TODO 区域：
  - L174、L199：参数等价比较 / `ParametersEqual`
  - L586：基座预设保存
  - L764：基座预设另存为
  - L776：基座预设导出
  - L924：应用基座预设参数
  - L1069：力反馈映射曲线下发（协议待定义）
- 基座专属且尚未定稿的协议字段/交互。

说明：USB、遥测、预设持久化、安装器等**跨模块共用代码**仍纳入审查；其中涉及基座专属分支的共性问题，待基座功能定稿后需再复核一次。

### 2.3 验证方式

- 逐文件阅读全量 C# 源码，重点核对调用链、线程模型、资源释放、异常边界。
- 对关键问题回读源码确认行号与上下文，避免仅凭模式匹配下结论。
- 执行以下命令验证可编译性：

```powershell
dotnet build d:\work\HITAPEX\HITAPEX.csproj -c Debug --nologo
dotnet build d:\work\HITAPEX\installer\HITAPEX.Setup\HITAPEX.Setup.csproj -c Debug --nologo
dotnet build d:\work\HITAPEX\installer\HITAPEX.Uninstaller\HITAPEX.Uninstaller.csproj -c Debug --nologo
```

---

## 3. 问题分级标准

| 级别 | 定义 | 处理建议 |
|---|---|---|
| **P0** | 发布阻断、可直接造成数据破坏、提权/凭证泄露、启动挂起、核心功能永久失效 | 发布前必须修复 |
| **P1** | 稳定性/并发缺陷、资源泄漏、主要功能在特定场景失效、用户数据可能丢失 | 优先修复 |
| **P2** | 可维护性、可读性、性能、重复代码、体验与规范问题 | 迭代修复 |

---

## 4. P0 严重问题（10 项）

### P0-1 串口接收没有按 64 字节帧重组

- **位置**：[DeviceSerialChannel.cs:225-291](../Services/Usb/DeviceSerialChannel.cs#L225-L291)、[DeviceProtocolService.cs:98-104](../Services/Usb/DeviceProtocolService.cs#L98-L104)
- **代码证据**：

```csharp
var bytesRead = await _serialPort.BaseStream.ReadAsync(
    readBuffer, 0, Math.Min(readBuffer.Length, bytesToRead), token);
...
var rawData = new byte[bytesRead];
Array.Copy(readBuffer, 0, rawData, 0, bytesRead);
RawDataReceived?.Invoke(this, rawData);
```

- **问题描述**：协议是固定 64 字节帧，但读取循环把 `BytesToRead` 的任意切片直接当作“一帧完整响应”向上投递。全链路没有累积缓冲区、帧边界识别或残帧保留逻辑。
- **影响**：
  - 115200 波特率下 64 字节约 5.5ms，一次 1ms 轮询很容易读到两帧粘连，第二帧被静默丢弃。
  - 半帧到达时，解析出的命令/状态字节是垃圾值，参数读回错位、固件升级丢包或失败。
- **优化建议**：
  1. 在 `DeviceSerialChannel` 内维护 `List<byte>`/环形缓冲区，按 `FrameSize = 64` 切分后再触发 `RawDataReceived`。
  2. 不足一帧的残帧保留到下一次 `ReadAsync`；连续出现非法帧时记录并清空缓冲。
  3. 为帧重组补充单元测试，覆盖粘连帧、半帧、连续多帧三种情况。
- **修复状态**：✅ 已修复（2026-12-01）。`DeviceSerialChannel` 已加入 64 字节帧重组；代码级 13 项测试 + com0com 真实串口 19 项测试全部通过；主程序编译 0 errors / 36 warnings（无新增）。

### P0-2 应答不校验命令码，任意入站数据都能完成等待

- **位置**：[DeviceProtocolService.cs:103-120](../Services/Usb/DeviceProtocolService.cs#L103-L120)、[DeviceProtocolService.cs:363-405](../Services/Usb/DeviceProtocolService.cs#L363-L405)、[FirmwareUpdateService.cs:608-635](../Services/Usb/FirmwareUpdateService.cs#L608-L635)
- **代码证据**：

```csharp
if (_pendingCommands.TryGetValue(device.DeviceKey, out var tcs))
{
    if (!tcs.Task.IsCompleted)
        tcs.TrySetResult(data);
}
```

```csharp
if (dataResponse != null)
{
    consecutiveTimeouts = 0;
    var receivedCount = DeviceProtocolService.ParseFirmwareDataResponse(dataResponse, deviceCommand);
```

- **问题描述**：`SendCommandAsync` 只按“设备 Key”配对，不校验响应帧头 `0xC0/0xC1`、命令号、设备类型或包序号。只要串口上有任意字节进入，当前等待就会被满足。
- **影响**：
  - 上一包的迟到回复、预设名分片、其他业务的应答会“偷走”当前等待。
  - 固件数据阶段 `consecutiveTimeouts` 被无关流量清零，连续超时保护可能永不触发。
  - 完成命令可能被旧回复确认，界面报告“更新成功”，但设备固件实际未写入，存在变砖风险。
- **优化建议**：
  1. 发送前记录 `expectedCommand`（以及可选的序号），在 `OnRawDataReceived` 中匹配成功后再 `TrySetResult`。
  2. 固件数据阶段校验 `ParseFirmwareDataResponse` 返回的索引/长度与期望值一致；不一致视为超时或协议错误。
  3. 对迟到响应设置过滤（记录最后已消费的序号/时间戳）。
- **修复状态**：✅ 已修复（2026-12-01）。`SendCommandAsync` 现在保存命令帧，`OnRawDataReceived` 校验帧头、命令号、设备类型/按键索引后才完成等待；固件 0x80xx 按 `0xC0 + 子命令 + 设备命令` 匹配，并校验设备回报的累计接收字节数。协议匹配测试 13 项全部通过，真实串口回归 19 项全部通过。

### P0-3 同设备并发 `SendCommandAsync` 互相取消，`finally` 会删掉别人的 TCS

- **位置**：[DeviceProtocolService.cs:319-380](../Services/Usb/DeviceProtocolService.cs#L319-L380)、[DeviceProtocolService.cs:1058-1091](../Services/Usb/DeviceProtocolService.cs#L1058-L1091)
- **代码证据**：

```csharp
if (_pendingCommands.TryRemove(deviceKey, out var oldTcs))
    oldTcs.TrySetCanceled();

var tcs = new TaskCompletionSource<byte[]?>();
_pendingCommands[deviceKey] = tcs;
...
finally
{
    _pendingCommands.TryRemove(deviceKey, out _);
}
```

- **问题描述**：键只到设备粒度。调用 A 被 B 顶掉后，A 的 `finally` 会把 B 刚注册的 TCS 从字典里移除；B 的响应到来时无人接收，只能等满超时。A 还会收到 `TaskCanceledException`。
- **影响**：
  - 并发读取设备参数时“除最后一个外全部超时”，业务侧只能靠串行 await 规避。
  - 固件升级过程中若混入并发命令，`OperationCanceledException` 会被固件流程捕获并误报“更新已取消”，升级被中途硬停。
- **优化建议**：
  1. 改为“每设备命令队列 + 每命令独立 TCS”串行发送；或至少用唯一令牌绑定 TCS，`finally` 只移除自己注册的实例。
  2. 对并发调用显式返回业务错误，而不是静默 `TrySetCanceled`。
  3. 为命令配对补充并发测试。
- **修复状态**：✅ 已修复（2026-12-01）。同设备命令通过 `_deviceCommandLocks` 串行化，排队与响应共享超时预算；`finally` 只移除自己注册的挂起命令；预设名读取共用同一把锁。协议测试 29 项全部通过（其中 P0-3 并发/串行化 16 项），真实串口回归 19 项通过。注意：同步的 `SetPresetName` 仍是 fire-and-forget，不占用该锁。

### P0-4 `TelemetryService.Dispose()` 实际不会停止采集

- **位置**：[TelemetryService.cs:955-978](../Services/TelemetryService.cs#L955-L978)、[TelemetryService.cs:296-306](../Services/TelemetryService.cs#L296-L306)、[TelemetryService.cs:465-549](../Services/TelemetryService.cs#L465-L549)
- **代码证据**：

```csharp
lock (_lock)
{
    if (_disposed) return;
    _disposed = true;
}

StopPreview();
Stop();   // Stop() 内部：if (_disposed) return;
```

- **问题描述**：`_disposed` 在 `Stop()` 之前已置 true，`Stop()` 立即返回，`StopInternal()` 从未执行：CTS 不取消、线程不 Join、`TelemetryAPI.StopTelemetry()` 不调用、`OnStopped` 不触发。
- **影响**：
  - 应用退出/服务释放后，60Hz 采集线程仍可能继续运行并持续向设备广播。
  - 若应用内重建 `TelemetryService`，会出现双份采集与重复下发。
- **优化建议**：
  1. `Dispose` 中先执行 `StopInternal()`（或先 `Stop()`），最后再置 `_disposed`。
  2. 或让 `StopInternal` 不受 `_disposed` 影响，仅 `Start` 检查 `_disposed`。
  3. 增加 `Dispose` 后线程已退出的断言/日志。
- **修复状态**：✅ 已修复（2026-12-03）。`Dispose` 现在先置 `_disposed`，再调用不检查该标志的 `StopCore()`；`StopCore` 只在 `_lock` 内摘取线程/CTS 并重置状态，Join、`StopTelemetry()`、`OnStopped` 均在 `_lock` 外执行。生命周期测试 21 项全部通过。

### P0-5 安装器 Zip Slip：路径前缀校验可被 `..` 绕过

- **位置**：[FileInstaller.cs:54-94](../installer/Installer.Core/FileInstaller.cs#L54-L94)
- **代码证据**：

```csharp
var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
var isDir = relative.EndsWith(Path.DirectorySeparatorChar);
var target = Path.GetFullPath(Path.Combine(destDir, relative));
if (!target.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
    return InstallResult.Fail("Setup.ErrBadEntry");
```

- **问题描述**：`Path.Combine + GetFullPath` 会先解析 `..`，随后只做字符串前缀比较，没有校验目录分隔符边界。条目 `..\AppEvil\x.exe` 归一化后是 `C:\App\..\AppEvil\x.exe` → `C:\AppEvil\x.exe`，仍通过 `StartsWith(destFull)`。
- **影响**：安装器以 `requireAdministrator` 运行，恶意/被替换的 payload 可向安装目录之外投放任意文件，属于典型提权链的一环。
- **优化建议**：
  1. 归一化后要求 `target.StartsWith(destFull + Path.DirectorySeparatorChar, OrdinalIgnoreCase)`。
  2. 或使用 `Path.GetRelativePath(destFull, target)`，拒绝以 `..` 开头或为绝对路径的结果。
  3. 对目录条目与文件条目使用同一套校验。
- **修复状态**：✅ 已修复（2026-12-04）。`destRoot` 以目录分隔符结尾，目标路径必须位于 `destRoot` 之下（或等于安装根目录）；不再接受 `HITAPEXEvil` 这类同前缀兄弟目录。Zip Slip 测试 18 项全部通过，覆盖同前缀兄弟目录、父目录、绝对路径、目录条目、大小写和正常安装。
  - 残留：未解析 junction/symlink。如果安装目录内预置了指向外部的 reparse point，仍可能越界写；建议后续在解压前检查路径组件或使用全新临时目录。

### P0-6 安装器默认路径被误判为非法，且安装前不再复核路径

- **位置**：[HITAPEX.Setup/MainWindow.xaml.cs:344-400](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L344-L400)、[HITAPEX.Setup/MainWindow.xaml.cs:680-708](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L680-L708)、[PathValidator.cs:54-85](../installer/Installer.Core/PathValidator.cs#L54-L85)、[CustomizePanelWindow.xaml.cs:46-52](../installer/HITAPEX.Setup/Views/CustomizePanelWindow.xaml.cs#L46-L52)
- **代码证据**：

```csharp
public bool PathOk { get; private set; }   // 默认 false

private void OnInstallRequested()
{
    if (_installStarted) return;
    if (_customPanel is { PathOk: false })
    {
        InfoDialog(...);
        return;
    }
```

- **问题描述**：`PathOk` 只在自定义面板 `Loaded` 或 `TextChanged` 时赋值。用户不展开“自定义设置”时，`PathOk` 恒为 false，点击“立即安装”直接被拦截。`StartInstallAsync` 内也没有对 `_ctx.TargetDir` 重新调用 `PathValidator.Validate`。
- **影响**：
  - 默认安装流程不可用（除非用户先打开一次自定义面板）。
  - 任何绕过 UI 的入口（静默更新读注册表、绑定值被改写）失去最终路径校验。
- **优化建议**：
  1. 在 `StartInstallAsync` 开头强制执行 `PathValidator.Validate(_ctx.TargetDir, requiredBytes)`，失败即中止并展示真实 `ErrorKey`。
  2. `PathOk` 初始化为“默认路径 + 当前设置”的校验结果，面板仅负责覆盖。
  3. `OnInstallRequested` 只做前置提示，不作为唯一校验点。
- **修复状态**：✅ 已修复（2026-12-15）。
  - 新增 `TryValidateTargetDir` / `GetRequiredBytes`，`OnInstallRequested` 与 `StartInstallAsync`（含静默更新）统一以 `PathValidator.Validate(_ctx.TargetDir, requiredBytes)` 为权威校验，失败时展示真实 `ErrorKey` 对应文案；
  - 校验通过后用 `NormalizedPath` 写回 `_ctx.TargetDir`，去掉尾部 `\`、解析 `..`；
  - `PathValidationResult` 新增 `NormalizedPath`，不再复用 `ErrorArg` 承载成功路径；
  - `CustomizePanelWindow` 构造时立即校验一次，默认路径下 `PathOk`/错误提示即正确，面板不再作为安装门闩；
  - `PathValidator` 补齐 `C:\Windows` 精确匹配（含 `C:\Windows\..\Windows`）。
  - 路径校验测试 16 项全部通过。

### P0-7 安装失败分支未复位状态，窗口无法关闭、无法重试

- **位置**：[HITAPEX.Setup/MainWindow.xaml.cs:701-703](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L701-L703)、[HITAPEX.Setup/MainWindow.xaml.cs:856-863](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L856-L863)、[HITAPEX.Setup/MainWindow.xaml.cs:541-550](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L541-L550)
- **代码证据**：

```csharp
if (!result.Success)
{
    var restored = backup != null && BackupManager.Restore(_ctx.TargetDir, backup);
    ...
    ShowError(result.Error ?? string.Empty, restored);
    return;   // _installing / _installStarted 未复位
}
```

- **问题描述**：`_installing = true` 时 `Window_Closing` 会取消关闭，`_installStarted = true` 时再次安装直接 return。失败路径两者都没有复位；payload 缺失分支也只复位了 `_installing`。
- **影响**：
  - 安装失败后用户点“确定”回到欢迎页，再点“安装”无效。
  - 右上角 X 也无法关闭窗口，只能结束进程。
- **优化建议**：
  1. 用 `try/finally` 统一复位 `_installing` / `_installStarted`，不要依赖各分支手工清理。
  2. 把“安装流程状态”抽成独立状态机，失败/取消/成功都走统一出口。
- **修复状态**：✅ 已修复（2026-12-15）。
  - `StartInstallAsync` 增加 `succeeded` 标志与 `try/finally`，所有失败/异常/取消路径统一复位 `_installing` 与 `_installStarted`；
  - 成功路径（向导完成页、静默更新成功）保留 `_installStarted=true`，防止重复触发；
  - `Window_Closing` 对静默更新放行，避免程序自身 `Close()` 被 `_installing` 拦截；
  - 静默更新新增目标目录校验失败退出码 `4`。
  - 说明：状态复位逻辑需在真实安装向导中做一次手动回归（失败后重试、关闭窗口）。

### P0-8 卸载器 `--drop-self` 接受任意目录，提权递归删除

- **位置**：[HITAPEX.Uninstaller/Program.cs:32-40](../installer/HITAPEX.Uninstaller/Program.cs#L32-L40)、[SelfRemoval.cs:71-146](../installer/Installer.Core/SelfRemoval.cs#L71-L146)、[UninstallerCore.cs:14-45](../installer/Installer.Core/UninstallerCore.cs#L14-L45)、[PathValidator.cs:86-181](../installer/Installer.Core/PathValidator.cs#L86-L181)
- **代码证据**：

```csharp
if (args.Length >= 3
    && args[0].Equals(SelfRemoval.DropSelfArg, StringComparison.OrdinalIgnoreCase))
{
    WriteLog("main: --drop-self mode");
    var parentPid = args.Length >= 4 && int.TryParse(args[3], out var pid) ? pid : 0;
    SelfRemoval.DropSelf(args[1], args[2], parentPid);
    return 0;
}
```

```csharp
if (Directory.Exists(appDir))
    Directory.Delete(appDir, recursive: true);
```

- **问题描述**：`--drop-self` 在进入任何 UI/确认之前直接执行；`appDir` 未校验是否等于注册表 `InstallLocation`，也未拒绝盘符根、系统目录、用户目录。卸载器 manifest 为 `requireAdministrator`。
- **影响**：任何能拉起该 exe 的调用方（快捷方式、脚本、其他进程）都能让高完整性进程递归删除任意目录。
- **优化建议**：
  1. `--drop-self` 仅允许与自身同目录，或与 HKLM 记录一致，并经过 `PathValidator` 级别校验。
  2. 路径归一化后强制拒绝盘符根、Windows 系统目录、用户目录。
  3. 其他情况拒绝并写日志，不执行删除。
- **修复状态**：✅ 已修复（2026-12-15）。
  - 新增 `PathValidator.IsSafeUninstallTarget`：要求目标目录与 HKLM `InstallLocation` 完全一致，并拒绝盘符根、Windows 目录及其子目录、Program Files / 用户目录 / 临时目录等关键目录本身；
  - `SelfRemoval.DropSelf` 在删除前执行该校验，并要求原卸载器确实位于目标目录内，校验失败只写日志、不删除；
  - `UninstallerCore.Run` 在产生任何副作用（计划任务、快捷方式、注册表）之前完成校验，不安全时返回退出码 `2`，`SafeRun` 会向用户展示失败；
  - 注册表卸载项的删除推迟到目录删除之后，既作为自删除校验的锚点，也避免"注册表已删但目录还在"的孤儿状态；
  - 仅当卸载器自身位于安装目录内时才委托 `--drop-self`，否则改用重启时删除兜底；
  - 临时副本自删除限定在 `%TEMP%` 内，避免被直接调用时误删安装目录中的卸载器。
  - 测试：卸载目标校验 + `UninstallerCore` 拒绝未登记目录共 15 项全部通过；Zip Slip 18 项回归通过。
  - 残留：正常卸载/自删除的真实设备流程仍需在安装后的环境手动回归一次。

### P0-9 Strapi API Token 与内网地址硬编码并复制四份

- **位置**：[GameDataService.cs:19-38](../Services/Data/GameDataService.cs#L19-L38)、[ApiEnvironment.cs:1-56](../Services/Data/Api/ApiEnvironment.cs#L1-L56)、[FirmwareApiService.cs:76-82](../Services/Data/Api/FirmwareApiService.cs#L76-L82)、[ClientInstallerApiService.cs:79-85](../Services/Data/Api/ClientInstallerApiService.cs#L79-L85)、[DevicePresetApiService.cs:23-33](../Services/Data/Api/DevicePresetApiService.cs#L23-L33)、[UserApiService.cs:19-24](../Services/Data/Api/UserApiService.cs#L19-L24)
- **代码证据**（已脱敏）：

```csharp
private const string BaseUrl = "http://192.168.x.x:1337/api";
private const string MediaBaseUrl = "http://192.168.x.x:1337";
private const string ApiToken = "<长 Token，已脱敏>";
```

- **问题描述**：同一长 `ApiToken` 与内网地址在四个服务中各自硬编码；`PasswordHasher`、`PresetEncryptor` 也以常量方式内置密钥/算法参数。
- **影响**：
  - 反编译即可取得可读写预设/固件/安装包接口的长期凭证。
  - 任何一处轮换 Token 需改四处，易漏改导致部分接口 401。
  - 发布版无法直接切换环境。
- **优化建议**：
  1. 立即轮换已入库的 Token。
  2. Token 改为登录后短期 JWT 或服务端签名换取；地址走配置/环境变量。
  3. 统一到单一配置源，避免四处复制。
- **修复状态**：🟡 部分修复（2026-12-15，第 1/7 步）。
  - 已完成：新增 `ApiEnvironment` 作为唯一配置入口，`GameDataService`、`FirmwareApiService`、`ClientInstallerApiService`、`DevicePresetApiService`、`UserApiService` 全部改为引用它；Token 与内网地址在源码中只剩 `ApiEnvironment` 一处（已校验与迁移前逐字节一致）。
  - 地址优先级：环境变量 `HITAPEX_API_BASE_URL` > 用户设置 `ApiBaseUrl` > 内置默认；Token 支持 `HITAPEX_API_TOKEN` 覆盖。
  - 待完成：
    1. `ApiClient` 支持空 Token（不发畸形 `Authorization` 头）；
    2. `Settings.settings` 的 `ApiBaseUrl` 默认值置空；
    3. `api.config.json` 样例 + `.gitignore`；
    4. 配置解析与无 Token 降级测试；
    5. 服务端轮换 Token、改公开只读/JWT 认证；
    6. CI secret 扫描门禁。
  - 风险未消除：Token 仍内置在客户端，反编译可提取；已入库 Token 仍需轮换。

### P0-10 Splash 等待无超时，异常时启动永久挂起

- **位置**：[App.xaml.cs:47-140](../App.xaml.cs#L47-L140)、[App.xaml.cs:151-189](../App.xaml.cs#L151-L189)
- **代码证据**：

```csharp
var splashThread = new Thread(() =>
{
    _splash = new SplashWindow();
    _splash.Loaded += (_, _) => splashReady.Set();
    _splash.Show();
    System.Windows.Threading.Dispatcher.Run();
})
...
splashThread.Start();
splashReady.Wait();
```

- **问题描述**：`SplashWindow` 构造/`Show()` 抛异常时，`Loaded` 不会触发，`splashReady.Wait()` 永久阻塞主线程；没有超时、try/catch 或兜底 `Show()`。`CloseSplash` 的 `Dispatcher.Invoke` 也存在关闭过程中的竞态。
- **影响**：表现为“进程存在但没有任何窗口”的启动僵死，用户只能杀进程。
- **优化建议**：
  1. `splashReady.Wait(TimeSpan.FromSeconds(5))`。
  2. splash 创建与 `Show()` 包 try/catch，失败时记录日志并直接跳过 splash。
  3. `CloseSplash` 增加 `try/catch`，处理 `HasShutdownStarted` 与 `TaskCanceledException`。
- **修复状态**：✅ 已修复（2026-12-15）。
  - `splashReady.Wait(TimeSpan.FromSeconds(5))` 超时兜底，超时后继续启动主窗口并写 `hxp_boot.log`；
  - Splash 线程整体 `try/catch/finally`：构造或 `Show()` 失败只记录日志，`finally` 保证释放等待；
  - 全局异常处理器（`TaskScheduler.UnobservedTaskException`、`DispatcherUnhandledException`）提前到 Splash 之前注册；
  - `CloseSplash` 增加 5 秒超时 `Dispatcher.Invoke` 与异常捕获，`OnExit` 也会回收残留 Splash；
  - 新增 `_splashAbandoned`：超时后 Splash 才创建成功时自行关闭，避免残留置顶窗口。
  - 说明：启动路径属 UI 行为，自动化覆盖成本高；建议临时让 `SplashWindow` 构造函数抛异常做一次手动回归，确认主窗口仍能打开。

---

## 5. P1 高优先级问题（19 组）

### P1-1 固件更新入口在 `try/finally` 之前置锁，提前 return 会永久锁死

- **位置**：[SettingsUserControl.xaml.cs:240-253](../Views/SettingsUserControl.xaml.cs#L240-L253)、[SettingsUserControl.xaml.cs:748-756](../Views/SettingsUserControl.xaml.cs#L748-L756)
- **问题描述**：`_isFirmwareUpdating = true` 与 `_updateCts` 创建发生在 `try` 之前；随后 `Window.GetWindow(this)` 不是 `MainWindow` 时直接 return，`finally` 不执行。之后 `CheckFirmwareUpdatesAsync` 与 `StartDeviceUpdateInternalAsync` 都会被 `_isFirmwareUpdating` 拦截。
- **影响**：本次会话固件检查/刷写永久不可用，只能重启程序；`device.Status` 已被改成“更新中”无法回退。
- **优化建议**：把窗口判断移到置锁之前；或用 `try/finally` 覆盖从置锁到结束的完整流程；状态机统一出口。

### P1-2 USB 重连、状态与轮询兜底存在多处断点

- **位置**：[UsbSerialManager.cs:328-350](../Services/Usb/UsbSerialManager.cs#L328-L350)、[DeviceSerialChannel.cs:226-251](../Services/Usb/DeviceSerialChannel.cs#L226-L251)、[UsbDeviceDiscovery.cs:159-206](../Services/Usb/UsbDeviceDiscovery.cs#L159-L206)
- **问题描述**：
  1. `OnChannelError` 用 `_channels.TryRemove` 丢弃旧通道，但没有 `Disconnect/Dispose`，旧 `SerialPort` 仍占用 COM 口；1 秒后新通道打开同一端口会失败，5 次重连全部失败后设备永久掉线。
  2. 读循环在 `IOException/InvalidOperationException` 时直接 `break`，没有 `SetState(Error)`；`ConnectedDevices` 仍认为在线，WMI 再次到达时因 `State == Connected` 跳过重连。
  3. 轮询兜底 `DeviceRemoved` 只传 `new UsbDeviceInfo { PortName = port }`，`DeviceKey` 变成 `0000:0000_COMx`，与真实 Key 不匹配，通道永远不被移除。
  4. 轮询循环直接读取字段 `_pollCts.Token`；`StopHotplugMonitoring` 置 null/Dispose 后，循环下一轮 `while` 条件触发 NRE，且被 `catch { }` 静默吞掉。
- **影响**：设备掉线后无法自愈、界面显示“已连接”但命令静默失效、热插拔监控停止后无任何线索。
- **优化建议**：
  1. 重连入口加单飞标记（`Interlocked`/`TryAdd`），移除通道前显式 `Disconnect + Dispose`。
  2. 所有读循环退出路径统一 `SetState(Error)` 并触发 `StateChanged`。
  3. 轮询保存完整 `UsbDeviceInfo` 对象，移除时回传原对象。
  4. 循环捕获局部 `CancellationTokenSource`，`Stop` 后等待任务结束；至少记录 `catch` 异常。

### P1-3 HID 通道按 VID/PID 建键且同步阻塞读取

- **位置**：[HidService.cs:107-131](../Services/Usb/HidService.cs#L107-L131)、[HidService.cs:192-215](../Services/Usb/HidService.cs#L192-L215)
- **问题描述**：
  1. 同一物理设备常暴露多个 HID top-level collection，路径不同但 VID/PID 相同；当前以 `HID_{VID}:{PID}` 为键，第二个接口被直接跳过，若目标 report 不在先枚举到的接口上，设备永远收不到数据。
  2. `HidChannel.Read()` 使用同步 `ReadFile`，句柄未以 `FILE_FLAG_OVERLAPPED` 打开；设备静止时会长期阻塞一个线程池线程，取消只能靠 `CloseHandle` 打断。
- **影响**：多接口设备数据缺失；多设备+升级+网络回调共存时线程池饥饿；拔出瞬间存在跨线程 CloseHandle 竞争。
- **优化建议**：
  1. 以设备接口路径（或其稳定哈希）作为通道键。
  2. 使用重叠 I/O + `CancelIoEx`，或 `FileStream(isAsync:true)` 实现可取消读取。
  3. `Read()` 失败时区分“无数据”与“设备错误”，后者置 `State=Error`。

### P1-4 串口写无互斥，遥测带宽已接近链路上限

- **位置**：[DeviceSerialChannel.cs:142-157](../Services/Usb/DeviceSerialChannel.cs#L142-L157)、[TelemetryService.cs:651-695](../Services/TelemetryService.cs#L651-L695)
- **问题描述**：`Send` 被遥测 60Hz 三包、iRacing 360Hz 扭矩包、UI 命令、固件包并发调用，但没有写锁；`SerialPort.Write` 并非文档化线程安全 API，帧可能交错写出。3×64B×60Hz ≈ 11.5KB/s，已等于 115200 8N1 的理论上限，再加 360Hz 必然积压。
- **影响**：半帧污染、`WriteTimeout=500` 抛异常被吞成 `false`、命令响应排队超时。
- **优化建议**：
  1. 通道内增加单一写队列/写锁，所有发送走同一串行化路径。
  2. 命令通道与遥测通道分级限流；评估降低遥测包数/频率或提高波特率。
  3. 记录写队列积压与超时指标。

### P1-5 固件升级无并发互斥，等待器注册时序不可靠

- **位置**：[FirmwareUpdateService.cs:137-231](../Services/Usb/FirmwareUpdateService.cs#L137-L231)、[FirmwareUpdateService.cs:298-372](../Services/Usb/FirmwareUpdateService.cs#L298-L372)、[FirmwareUpdateService.cs:764-810](../Services/Usb/FirmwareUpdateService.cs#L764-L810)、[FirmwareUpdateService.cs:896-906](../Services/Usb/FirmwareUpdateService.cs#L896-L906)、[SettingsUserControl.xaml.cs:82-83](../Views/SettingsUserControl.xaml.cs#L82-L83)
- **问题描述**：
  1. 两次 `UpdateFirmwareAsync`/`UpdateBaseFirmwareAsync` 可同时进入，`_currentUpdateCts` 互相覆盖；先结束者的 `finally` 会 Dispose 后启动者的 CTS，`CancelUpdate()` 可能对已释放 CTS 调用。
  2. 切换模式命令先发出、等待器后注册；设备快速重枚举时 `DeviceConnected` 早于注册，等待器只能超时。
  3. 等待器固定键 `"update_mode"`，`TryAdd` 返回值被忽略；完成时不校验目标 VID/PID，多设备时可能拿到另一台设备。
- **影响**：升级偶发“等待进入更新模式超时”；并发刷写导致固件数据交错；取消按钮失效。
- **优化建议**：
  1. 用 `SemaphoreSlim`/`Interlocked` 做全局单飞，入口拒绝并发。
  2. 先注册等待器并检查已连接设备快照，再发送切换命令。
  3. 等待器按目标 VID/PID 建键并校验事件设备；`TryAdd` 失败直接返回错误。
- **修复状态**：✅ 已修复（2026-12-03）。
  - 服务层增加 `_updateGate` 单飞门闩，第二个升级立即返回“已有固件更新正在进行”；
  - 每个会话使用局部 CTS，`EndUpdateSession` 只清理自己的 CTS；
  - waiter 在发送切换命令前注册，按更新模式 VID/PID 匹配，`TryAdd` 失败返回错误，TCS 使用 `RunContinuationsAsynchronously`；
  - 检查 `SendToDevice` 返回值；
  - Settings 拆分 `_firmwareUpdateCts` 与 `_updateCts`，软件更新不再取消固件 token。
  - P1-5 测试 25 项全部通过；协议 29 项、串口 19 项、生命周期 21 项回归通过。
  - 注意：软件更新入口仍未检查固件更新状态（P1-16），两者同时操作仍需 UI 层统一门闩。

### P1-6 遥测生命周期、DLL 加载与状态门控缺陷

- **位置**：[TelemetryService.cs:165-306](../Services/TelemetryService.cs#L165-L306)、[TelemetryService.cs:465-549](../Services/TelemetryService.cs#L465-L549)、[TelemetryService.cs:559-655](../Services/TelemetryService.cs#L559-L655)、[TelemetryService.cs:701-726](../Services/TelemetryService.cs#L701-L726)、[TelemetryService.cs:955-978](../Services/TelemetryService.cs#L955-L978)
- **问题描述**：
  1. `StartTelemetry/GetLastTelemetryError/StopTelemetry` 均裸调 P/Invoke；`TelemetrySDK.dll` 缺失或位数不符时抛 `DllNotFoundException/BadImageFormatException`，`Start`/`Dispose` 直接从 UI 冒泡。
  2. `_isRunning=true` 在锁内发布，但 `_cts/_loopThread/_torqueCts` 在锁外赋值与启动；`Stop()` 并发进入会 Cancel+Dispose 新 CTS，再 `Start` 可能抛 `ObjectDisposedException` 或产生两个 60Hz 线程。
  3. `StopInternal` 在 `_lock` 内 `Join(500)`、`StopTelemetry()` 并同步触发 `OnStopped`；`LoopProc` 又需要 `_lock` 读 `_currentGameId`，UI 线程可能卡顿 500ms，订阅者在锁内回调存在死锁风险。
  4. `GetTelemetryStatus/IsDataFresh` 门控整段注释，`CurrentStatus` 恒为零值，`OnStatusChanged` 永不触发；游戏暂停/回菜单后仍按旧数据下发。
  5. 采集线程异常退出只写日志，`_isRunning` 不回落；`Start(同一 gameId)` 与 `Reconnect` 都直接返回 true，无法自愈。
- **影响**：UI 崩溃、遥测状态显示失效、设备收到冻结的假数据、采集线程静默死亡。
- **优化建议**：
  1. 在 `TelemetryAPI` 外层增加 `TryLoad/TryStart`，统一捕获 `DllNotFoundException/BadImageFormatException/EntryPointNotFoundException`。
  2. 线程/CTS 的创建、赋值、启动全部移入锁内；`Stop` 只做取消 + Join。
  3. 锁内只切换状态，锁外 Join/StopTelemetry/事件。
  4. 恢复 `IsDataFresh` 门控，至少保证非 Connected 时不 `ProcessFrame`。
  5. 循环退出时在锁内复位 `_isRunning` 并触发 `OnStopped`；`Reconnect` 改为显式 `Stop(); Start(gameId)`。
- **修复状态**：✅ 已修复（2026-12-03）。
  - 引入 `_lifecycleLock` 串行化 `Start/Stop/Dispose/Preview`；
  - 线程与 CTS 在 `_lock` 内创建/发布，再启动线程；
  - `StopCore` 将 Join、`StopTelemetry()`、`OnStopped` 全部移出 `_lock`；
  - 恢复 `GetTelemetryStatus/IsDataFresh` 门控，状态 API 不可用时回退到原下发行为；
  - 采集循环异常时主动 `Stop()`，复位 `_isRunning`；
  - SDK 原生调用增加 `DllNotFoundException/BadImageFormatException/EntryPointNotFoundException` 保护。
  - 生命周期测试 21 项、协议测试 29 项、真实串口测试 19 项全部通过；
  - SDK 缺失降级测试通过：移除 `TelemetrySDK.dll` 后 `Start` 返回 `InitFailed`，不崩溃。
  - 残留：`Stop()`/`Dispose()` 仍会因 `Join(500)` 最多阻塞约 1 秒；如 UI 要求完全非阻塞，可进一步改为异步停止。

### P1-7 遥测配置部署缺少备份、原子写与回滚

- **位置**：[TelemetryConfigService.cs:45-69](../Services/TelemetryConfigService.cs#L45-L69)、[TelemetryConfigService.cs:435-463](../Services/TelemetryConfigService.cs#L435-L463)
- **问题描述**：
  1. `CopyConfigFile` 直接 `File.Copy(..., overwrite: true)` 覆盖 LFS `cfg.txt`、DiRT `hardware_settings_config.xml` 等包含玩家全部画质/输入/分辨率设置的文件，无 `.bak`、无还原入口。
  2. F1 XML、WRCG `UserSettings.cfg`、EA WRC JSON 等直接 `File.WriteAllText/WriteAllLines/doc.Save` 截断写，中断会留下半截文件。
  3. WRC DLL 补丁在备份缺失且主文件已是注入体时，会把注入体备份成“原始文件”，真实原始 DLL 永久丢失；备份/替换/回滚步骤间无原子性。
- **影响**：用户设置不可恢复、游戏可能无法启动；重复部署无法识别“当前是否已注入”。
- **优化建议**：
  1. 统一封装“备份 → 写临时文件 → `File.Replace`”的原子写。
  2. DLL 备份前做长度/哈希比对，确保备份的是原始文件；提供显式“还原补丁”。
  3. 对整文件覆盖改为最小化改写必要键值（如 F1 的 `XDocument` 方式）。

### P1-8 `ApiClient` 的超时、反序列化与幂等重试语义不正确

- **位置**：[ApiClient.cs:96-157](../Services/Data/Api/ApiClient.cs#L96-L157)、[ApiClient.cs:277-342](../Services/Data/Api/ApiClient.cs#L277-L342)
- **问题描述**：
  1. `HttpClient.Timeout` 触发的 `TaskCanceledException` 被当作“用户取消”，直接返回失败，不走重试；与类注释“网络异常重试”矛盾。
  2. 200 响应体为空/非 JSON 时 `JsonSerializer.Deserialize` 抛 `JsonException`，不在任何 catch 内；`result.Data!.Data` 在 `data` 缺失时 NRE。
  3. `SendJsonAsync` 对 POST/PUT/DELETE 的 5xx/网络异常同样重试，未区分幂等性；502/超时时服务端可能已创建记录，重试会重复创建云预设、重复发验证码。
- **影响**：偶发慢响应直接失败；后端半截响应导致未处理异常；云端出现重复数据。
- **优化建议**：
  1. 用 `ex.InnerException is TimeoutException` 区分超时与取消；超时纳入重试。
  2. 反序列化包 try，转 `ApiResult.Failure`；包装响应判空 `result.Data?.Data`。
  3. 仅对 GET/显式幂等接口重试；POST 使用幂等键或仅在连接建立前失败时重试。

### P1-9 会话恢复与 Token 刷新存在误登出与并发问题

- **位置**：[UserApiService.cs:116-133](../Services/Data/Api/UserApiService.cs#L116-L133)、[UserApiService.cs:106-113](../Services/Data/Api/UserApiService.cs#L106-L113)、[ApiClient.cs:74-79](../Services/Data/Api/ApiClient.cs#L74-L79)
- **问题描述**：
  1. `TryRestoreSessionAsync` 对 refresh 的任意失败（断网、超时、5xx）都执行 `ClearToken()`，用户离线启动即被强制登出。
  2. token 刷新无单飞保护；`SetUserToken` 无锁改写 `_jwtToken` 与共享 `DefaultRequestHeaders.Authorization`，并发请求可能读到新旧混合状态。
  3. 401 回调在 HTTP 完成线程同步执行 `ClearToken()`，内部 `Settings.Default.Save()` 与 `LoginStateChanged?.Invoke()` 可能跨线程触碰 UI。
- **影响**：弱网随机登出；refresh token 轮换下并发刷新失败；UI 跨线程异常/user.config 损坏风险。
- **优化建议**：
  1. 仅 `401` 或明确业务码才清 token；网络类失败保留 token 并标记待重试。
  2. 刷新用 `SemaphoreSlim` 单飞；请求级 token 快照构造 Authorization，避免共享可变头。
  3. 401 回调只置标志，`Dispatcher.BeginInvoke` 到 UI 线程统一处理；清 token 加锁防重入。

### P1-10 本地持久化非原子，预设校验与重试策略不足

- **位置**：[LocalGameCacheService.cs:29-49](../Services/Data/Cache/LocalGameCacheService.cs#L29-L49)、[PresetService.cs:188-242](../Services/PresetService.cs#L188-L242)、[PresetService.cs:66-71](../Services/PresetService.cs#L66-L71)、[DevicePresetApiService.cs:279](../Services/Data/Api/DevicePresetApiService.cs#L279)、[PresetApplyService.cs:208-264](../Services/PresetApplyService.cs#L208-L264)
- **问题描述**：
  1. `LocalGameCacheService.Save` 直接 `File.WriteAllText`，Load 任意异常返回空字典；置顶、启动路径、每游戏预设选择可能静默丢失。
  2. `PresetService.WriteCacheEntries/SavePersonalPresets` 持锁但非原子写；`LoadCacheEntries/LoadPersonalPresets` 完全不取锁，后台刷新写入期间 UI 读取可能读到截断内容。
  3. 官方预设首次 API 失败即 `_hasCheckedApi = true`，本进程生命周期不再重试，也没有手动刷新入口。
  4. 云端预设 `ParsePreset` 反序列化 `WheelPresetSnapshot` 后未调用 `Validate()`；`PresetApplyService` 直接 `s.RpmColors[i]`/`ButtonColors[adjIdx]` 访问定长数组，数组长度不足时 `IndexOutOfRangeException`。
- **影响**：用户数据永久丢失且无提示；预设应用静默失败；云端/官方预设异常数据导致崩溃。
- **优化建议**：
  1. 所有写盘用“临时文件 + `File.Replace`”；读取与写入统一 `SemaphoreSlim`。
  2. Load 失败保留旧文件并提示，不要直接返回空集合覆盖。
  3. 首次失败不置 `_hasCheckedApi`，或记录重试时间窗。
  4. 下载/导入后先 `Validate()`，长度不符直接判为无效并记录。

### P1-11 主窗口初始化、DPI 钩子与最小化到托盘缺陷

- **位置**：[App.xaml.cs:96-115](../App.xaml.cs#L96-L115)、[MainWindow.xaml.cs:169-180](../MainWindow.xaml.cs#L169-L180)、[MainWindow.xaml.cs:205-246](../MainWindow.xaml.cs#L205-L246)、[MainWindow.xaml.cs:260-265](../MainWindow.xaml.cs#L260-L265)、[TrayIcon.cs:143-146](../Helpers/TrayIcon.cs#L143-L146)
- **问题描述**：
  1. App 从未显式 `Application.Current.MainWindow = mainWindow`；多个页面用 `Application.Current.MainWindow as MainWindow` 兜底，可能得到 null 或已关闭的 Splash。`ShowUnsavedDialog` 拿不到主窗口时会“放弃修改并直接执行 onSaved”，未保存参数被静默丢弃。
  2. 构造函数先 `InitializeTrayIcon()`，内部 `WindowInteropHelper.EnsureHandle()` 已创建 HWND 并触发 `SourceInitialized`；随后再订阅 `SourceInitialized` 不会再次触发，`WM_DPICHANGED/WM_DISPLAYCHANGE` 钩子实际未挂载。
  3. `StartMinimizedToTray` 只 `Hide()`，窗口从未 `Show()`，`Loaded` 不触发：版本号、更新模式检测、设备连接监听、用户区、DPI 缩放、语言订阅全部跳过。
- **影响**：运行时改缩放/换显示器后界面不再等比缩放；开机自启+最小化到托盘场景下更新模式设备不弹窗、标题版本为空、用户区不刷新；未保存修改在边缘路径丢失。
- **优化建议**：
  1. 显式赋值 `MainWindow = mainWindow`。
  2. 把 `SourceInitialized` 订阅移到 `EnsureHandle` 之前，或直接 `HwndSource.FromHwnd(EnsureHandle()).AddHook(...)`。
  3. 把与“显示”无关的初始化拆到独立 `InitializeCore()`；或在最小化路径先 `Show()` 再 `Hide()` 完成 Loaded。

### P1-12 托盘图标生命周期与退出路径不完整

- **位置**：[MainWindow.xaml.cs:1023-1032](../MainWindow.xaml.cs#L1023-L1032)、[MainWindow.xaml.cs:752-755](../MainWindow.xaml.cs#L752-L755)、[MainWindow.xaml.cs:782-791](../MainWindow.xaml.cs#L782-L791)、[TrayIcon.cs:152-157](../Helpers/TrayIcon.cs#L152-L157)、[TrayIcon.cs:344-371](../Helpers/TrayIcon.cs#L344-L371)
- **问题描述**：
  1. `OnClosed` 在 `base.OnClosed(e)` 之后才 `_trayIcon.Dispose()`；此时窗口已进入关闭流程，`TrayIcon.DeleteIcon` 里的 `EnsureHandle()` 可能抛异常并被 `catch` 吞掉，留下“幽灵托盘图标”或 GDI 句柄泄漏。
  2. `Shell_NotifyIcon(NIM_ADD)` 返回值被忽略，未处理 `TaskbarCreated` 广播；Explorer 重启后图标永久消失。
  3. `GetDefaultIcon` 兜底返回共享的 `SystemIcons.Application`，`Dispose` 却直接 `_icon?.Dispose()`，可能释放系统共享图标句柄。
  4. 托盘退出、关闭按钮（`CloseMinimizedToTray=false`）直接 `Shutdown()`，完全绕过未保存修改检查。
- **影响**：托盘图标残留/消失；退出时未保存参数静默丢失；系统图标句柄被误释放。
- **优化建议**：
  1. `_trayIcon.Dispose()` 移到 `base.OnClosed(e)` 之前；`DeleteIcon` 使用缓存的构造时 handle。
  2. 检查 `Shell_NotifyIcon` 返回值并重试；`RegisterWindowMessage("TaskbarCreated")` 后重建图标。
  3. 只释放自建 `Icon`，对 `SystemIcons.*` 不 Dispose。
  4. 退出统一走 `TryCloseWithUnsavedCheck()`。

### P1-13 未保存修改保护标志可能永久卡死

- **位置**：[MainWindow.xaml.cs:810-838](../MainWindow.xaml.cs#L810-L838)、[MainWindow.xaml.cs:537-548](../MainWindow.xaml.cs#L537-L548)、[SteeringWheelParameterControl.xaml.cs:603](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L603)、[SteeringWheelParameterControl.xaml.cs:651-683](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L651-L683)、[SteeringWheelParameterControl.xaml.cs:785-788](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L785-L788)
- **问题描述**：`_isCheckingUnsavedNavigation = true` 只在 `ShowUnsavedDialog` 的 `onSaved/onCancelled` 回调中复位。但：
  1. 保存失败弹窗的“取消”只 `Hide()`，不回调。
  2. `SaveAsInternal` 在 `App.PresetService == null` 或非 MainWindow 时直接 return，不回调。
  3. `EditPresetPopup` 被用户关闭（未确认）也不回调。
  4. 更新模式弹窗会复用并 `GlobalDialog.Hide()`，同样不触发回调。
- **影响**：之后所有导航点击被 `if (_isCheckingUnsavedNavigation) return;` 静默吞掉，内容区永远停在设备页，只能重启。
- **优化建议**：
  1. `ModalDialog` 增加 `Closed` 事件，`Hide()` 统一触发，用于复位状态。
  2. `try/finally` 或统一 `EndUnsavedCheck()` 覆盖所有出口。
  3. 未保存确认使用独立弹窗实例，避免与其他功能共用 `GlobalDialog`。

### P1-14 全局异常处理注册过晚且无条件吞掉 UI 异常

- **位置**：[App.xaml.cs:79-92](../App.xaml.cs#L79-L92)、[SteeringWheelParameterControl.xaml.cs:799-819](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L799-L819)、[SettingsUserControl.xaml.cs:1036-1081](../Views/SettingsUserControl.xaml.cs#L1036-L1081)
- **问题描述**：
  1. `DispatcherUnhandledException` 在 Splash/本地化之后才注册，`OnStartup` 前半段异常无覆盖；没有 `AppDomain.UnhandledException`；`args.Handled = true` 无条件吞掉所有异常（含不可恢复异常）。
  2. 面盘“另存为/同步云端”、设置页头像上传等 `async void` 内 `await` 文件/HTTP 操作无 try/catch；`IOException/UnauthorizedAccessException/HttpRequestException` 直接逃逸。
- **影响**：启动半初始化状态继续运行、错误被静默掩盖；用户选头像或云同步失败即崩溃。
- **优化建议**：
  1. 尽早注册异常处理器，补 `AppDomain.UnhandledException`；只对已知可恢复异常置 `Handled=true`，其他记录后受控退出。
  2. 所有 `async void` 外壳统一 try/catch，内部改用 `async Task` + 统一异常上报。
  3. 上传前限制文件大小/类型，文件 IO 异常给出可理解提示。

### P1-15 事件订阅与视图生命周期泄漏

- **位置**：[MainWindow.xaml.cs:166-174](../MainWindow.xaml.cs#L166-L174)、[MainWindow.xaml.cs:225-245](../MainWindow.xaml.cs#L225-L245)、[MainWindowViewModel.cs:39](../ViewModels/MainWindowViewModel.cs#L39)、[MainWindowViewModel.cs:107-110](../ViewModels/MainWindowViewModel.cs#L107-L110)、[HomeUserControl.xaml.cs:191-197](../Views/HomeUserControl.xaml.cs#L191-L197)、[HomeUserControl.xaml.cs:431](../Views/HomeUserControl.xaml.cs#L431)、[GameUserControl.xaml.cs:1459-1506](../Views/GameUserControl.xaml.cs#L1459-L1506)、[PedalParameterControl.xaml.cs:2248-2249](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2248-L2249)
- **问题描述**：
  1. `MainWindowViewModel` 在构造函数订阅 `LocalizationService.Instance.PropertyChanged`，无 `IDisposable`、无解绑；`_viewCache` 持有五个页面的整棵视觉树。
  2. MainWindow 的 `LoginStateChanged`、`UsbManager.DeviceConnected`、`LocalizationService.PropertyChanged` 未在 `OnClosed` 解绑。
  3. Home/Game/Pedal/Wheel 对 `UsbManager/HidService/TelemetryService/LocalizationService` 的订阅只加不减；`UnsubscribeHidData` 定义后从未调用。
- **影响**：静态单例 → ViewModel → 视图缓存形成强引用链，UI 无法回收；隐藏页面持续处理 HID/遥测事件并 `Dispatcher.BeginInvoke`；重复挂载时处理器累积。
- **优化建议**：
  1. `MainWindowViewModel` 实现 `IDisposable`，关闭时解绑并清空 `_viewCache`。
  2. 视图订阅与 `Loaded/Unloaded` 配对，或统一 `IDisposable` 由视图缓存管理器释放。
  3. 高频 HID 订阅按可见性开关；删除未使用的 `UnsubscribeHidData` 或真正调用。

### P1-16 设备参数页状态机与下发链路缺陷

- **位置**：[RpmSettingsPopup.xaml.cs:519-550](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L519-L550)、[RpmSettingsPopup.xaml.cs:670-682](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L670-L682)、[SteeringWheelParameterControl.xaml.cs:1989-1993](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1989-L1993)、[SteeringWheelParameterControl.xaml.cs:2840-2886](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L2840-L2886)、[SteeringWheelParameterControl.xaml.cs:2012](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L2012)、[PedalParameterControl.xaml.cs:2285-2303](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2285-L2303)
- **问题描述**：
  1. 转速灯弹窗 `LoadSettings` 先恢复 `rpmSpeed`，随后 `UpdateRightSideMaskedControls()` 在“遥测关闭/爆闪关灯”时把滑块写成 0；关闭弹窗时 `SaveRpmSettings` 读取 0 并经 `OnParameterModified` 下发，原预设值被覆盖。
  2. `_singleButtonAdjIndex` 是跨方法字段；若 `OnParameterModified` 因 `_isApplyingParameters/_isApplyingPreset/!IsLoaded` 提前返回，标志不被消费，后续整包下发只写 1 号按键灯。
  3. 面盘/踏板断开事件只匹配 `DeviceType.Wheel/Pedal`；经基座中转时基座拔出被忽略，页面仍显示“已连接”。
  4. USB/WMI 线程用阻塞 `Dispatcher.Invoke` 回 UI，退出阶段可能抛 `TaskCanceledException` 或与串口锁形成死锁。
  5. 所有 `SendToDevice` 返回值被丢弃，发送失败只写 Debug，UI 仍提示成功。
- **影响**：预设数据被静默改写；整包下发缺灯；设备拔出后 UI 假在线；发送失败无反馈。
- **优化建议**：
  1. 遮罩只改 `IsEnabled/Opacity`，不要改 `Value`；确需约束在 Getter 层映射。
  2. 单键索引改为 `SendWheelParameters(mask, singleIndex)` 参数传递，或在入口按掩码重置。
  3. 断开匹配当前通信目标（含 `_baseDevice`），区分“基座本身断开”与“面盘/踏板断开”。
  4. 统一 `InvokeAsync` + `HasShutdownStarted` 检查；检查 `SendToDevice` 返回值并汇总提示。
  5. 关键写入后至少做一次回读校验。

### P1-17 设置页软件更新/固件更新流程共享状态

- **位置**：[SettingsUserControl.xaml.cs:82](../Views/SettingsUserControl.xaml.cs#L82)、[SettingsUserControl.xaml.cs:1514-1516](../Views/SettingsUserControl.xaml.cs#L1514-L1516)、[SettingsUserControl.xaml.cs:1612-1614](../Views/SettingsUserControl.xaml.cs#L1612-L1614)、[SettingsUserControl.xaml.cs:1711-1713](../Views/SettingsUserControl.xaml.cs#L1711-L1713)、[SettingsUserControl.xaml.cs:2346-2347](../Views/SettingsUserControl.xaml.cs#L2346-L2347)、[SettingsUserControl.xaml.cs:1794-1799](../Views/SettingsUserControl.xaml.cs#L1794-L1799)、[SettingsUserControl.xaml.cs:893-950](../Views/SettingsUserControl.xaml.cs#L893-L950)
- **问题描述**：
  1. 软件更新与固件更新共用 `_updateCts`，任一方 `Cancel()` 会取消另一方；语言切换 `OnLocalizationChanged` 无条件清空 `_isDownloaded/_installerPath/_updateProgress`，下载中切语言会丢失已下载路径。
  2. `schtasks.exe` 在 UI 线程同步 `WaitForExit(8000/10000)`，且重定向输出从不读取；超时后 `ExitCode` 抛异常，子进程可能残留。
  3. 启动安装器后用 `Thread.Sleep(100)` 在 UI 线程轮询最长 1.2 秒。
- **影响**：固件刷写被软件更新意外取消；语言切换后进度/重试失效；设置页卡顿“未响应”。
- **优化建议**：
  1. 软件/固件各持独立 CTS；运行中语言切换只重绘文案，不重置运行态。
  2. `schtasks` 改 `WaitForExitAsync` 并异步读取 stdout/stderr，超时 Kill 并记录。
  3. 轮询改 `await Task.Delay`，避免阻塞 UI。

### P1-18 安装/卸载回滚、清理与卸载结果不可信

- **位置**：[PayloadReader.cs:39-47](../installer/Installer.Core/PayloadReader.cs#L39-L47)、[HITAPEX.Setup/MainWindow.xaml.cs:623-630](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L623-L630)、[HITAPEX.Setup/MainWindow.xaml.cs:700-716](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L700-L716)、[FileInstaller.cs:99-107](../installer/Installer.Core/FileInstaller.cs#L99-L107)、[UninstallerCore.cs:13-64](../installer/Installer.Core/UninstallerCore.cs#L13-L64)
- **问题描述**：
  1. 发布版仍优先使用 exe 同级 `payload.zip`（仅判断文件存在，无 `#if DEBUG`/签名/哈希校验）；安装器要求管理员权限，用户可写目录中的同名 payload 可被替换。
  2. `BackupManager.Restore` 返回值被丢弃；UI 的 `restored` 直接写成 `backup != null`，回滚失败仍提示“已还原”。
  3. `createdFiles.Add(target)` 不区分目标是否原本存在；`CleanupCreated` 对所有记录 `File.Delete`，失败清理会删除用户既有文件。
  4. 卸载恒返回 0；且先删注册表/快捷方式再删文件，删除失败后成为“应用列表已无条目、目录仍残留”的孤儿安装。
- **影响**：提权执行任意 payload；用户文件被误删；卸载失败不可重试；UI 报告与真实状态不一致。
- **优化建议**：
  1. 发布构建强制使用内嵌 payload，外部 payload 仅 DEBUG 启用并校验签名/哈希。
  2. 传播 `Restore` 结果，失败时保留备份并提示手动恢复路径。
  3. 写入前记录“新建/已存在”，只清理本次新建文件。
  4. 卸载先删文件/目录，确认成功后再删注册表/快捷方式；失败返回非 0 并提示“部分卸载”。

### P1-19 登录、验证码倒计时与合规入口缺陷

- **位置**：[LoginPopup.xaml.cs:881-909](../Views/LoginPopup.xaml.cs#L881-L909)、[LoginPopup.xaml.cs:871](../Views/LoginPopup.xaml.cs#L871)、[LoginPopup.xaml.cs:1591](../Views/LoginPopup.xaml.cs#L1591)、[LoginPopup.xaml.cs:30](../Views/LoginPopup.xaml.cs#L30)、[LoginPopup.xaml.cs:772-789](../Views/LoginPopup.xaml.cs#L772-L789)
- **问题描述**：
  1. `StartCodeCountdown` 的 `DispatcherTimer` 是局部变量，无法在再次发码、关闭弹窗、面板切换时停止；多个计时器会各自递减，先结束者提前恢复按钮，可能绕过 60s 冷却。
  2. 倒计时结束直接 `text.Text = ...` 覆盖 XAML 的 `{lex:Loc}` 绑定，切语言后按钮文字不再更新。
  3. `TermsLink_MouseDown` / `PrivacyLink_MouseDown` 为空实现，但登录/注册强制勾选协议，存在合规风险。
  4. 注册页只校验用户名长度，不校验字符集；设置页使用正则校验，两处规则不一致。
- **影响**：验证码按钮状态错乱、可重复请求；多语言文案僵死；用户无法在同意前查看协议。
- **优化建议**：
  1. 用 `Dictionary<Button, DispatcherTimer>` 持有计时器，按按钮先 Stop 旧的；`Hide()` 统一清理。
  2. 文案用绑定，不要直接赋值。
  3. 打开内置/在线协议页；抽共享 `CredentialValidator` 与后端规则对齐。

---

## 6. P2 中低优先级问题（14 组）

### P2-1 编译警告未清零

- **位置**：主程序 36 个警告；Setup 2 个。
- **主要警告**：
  - [TelemetryService.cs:662-708](../Services/TelemetryService.cs#L655-L710)：`App.UsbManager` 可能为 null（CS8602）。
  - [SettingsUserControl.xaml.cs:38-45](../Views/SettingsUserControl.xaml.cs#L38-L45)、[L94](../Views/SettingsUserControl.xaml.cs#L94)：`DeviceItem` 非空属性未初始化（CS8618）。
  - [RpmSettingsPopup.xaml.cs:220/227/544/696](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L218-L228)：可能空引用（CS8602）。
  - [ModalDialog.xaml.cs:303](../Controls/ModalDialog.xaml.cs#L303)：null 转非空（CS8625）。
  - [HomeUserControl.xaml.cs:439](../Views/HomeUserControl.xaml.cs#L439)：未等待 `BeginInvoke`（CS4014，当前为 fire-and-forget，属提示性）。
  - [HITAPEX.Setup/App.xaml.cs:31](../installer/HITAPEX.Setup/App.xaml.cs#L31)：可能空引用（CS8602）。
- **建议**：把警告纳入 CI 门禁；对静态服务访问判空；DTO 属性给默认值或 `required`。

### P2-2 `ModalDialog` 依赖属性回调在 XAML 构建期可能 NRE

- **位置**：[ModalDialog.xaml.cs:107-157](../Controls/ModalDialog.xaml.cs#L107-L157)
- **问题**：`OnTitleChanged/OnDialogContentChanged/OnShowIconChanged/OnShowCloseButtonChanged` 直接访问 `TitleText/DialogContentPresenter/TitleIcon/CloseButton`；若使用方在根元素上设置属性，回调早于 `InitializeComponent` 子树构建，字段为 null。
- **建议**：回调内判空并延迟到 `Loaded` 统一同步，或改用绑定。

### P2-3 `MarqueeBehavior` 生命周期不完整

- **位置**：[MarqueeBehavior.cs:57-71](../Helpers/MarqueeBehavior.cs#L57-L71)、[MarqueeBehavior.cs:150-184](../Helpers/MarqueeBehavior.cs#L150-L184)
- **问题**：匿名 lambda 订阅 `Loaded` 从不退订；`_hookedProperty` 一旦为 true 永久跳过挂接，DataTemplate 复用/重新挂载后仍指向旧 host；元素移除后动画不停。
- **建议**：`Unloaded` 停止动画、解绑事件并复位附加属性；`RestoreText` 清理缓存 DP。

### P2-4 `SkipInkTextBlock` 缓存键不一致导致重复重建

- **位置**：[SkipInkTextBlock.cs:157-206](../Controls/SkipInkTextBlock.cs#L157-L206)
- **问题**：Measure 用 `availableSize.Width`、Render 用 `ActualWidth` 作为同一缓存键，几乎必然 miss，每次重绘都做 `FormattedText` 构建 + `Geometry.Combine`；缓存键不含 `PixelsPerDip/FontSize/Foreground/FontWeight`，DPI 变化后文字发虚。
- **建议**：统一尺寸来源；缓存键加入 DPI/字体/颜色；DPI 变化时主动 `InvalidateGeometryCache()`。

### P2-5 设备型号名与魔法数字硬编码

- **位置**：[SteeringWheelParameterControl.xaml.cs:428-438](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L428-L438)、[PedalParameterControl.xaml.cs:1910-1919](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L1910-L1919)
- **问题**：型号名硬编码中文（“S1面盘”…“A1踏板”），英文界面出现中文；卡片宽度 289、颜色索引 8、12/14 按键数等魔法数字散落。
- **建议**：型号名走资源键；常量集中到设备模型/协议常量类。

### P2-6 重复代码与死代码

- **位置**：[SteeringWheelParameterControl.xaml.cs:1841-1851](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1841-L1851)、[PedalParameterControl.xaml.cs:2400-2444](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2400-L2444)
- **问题**：`SendWheelParameters` 的 if/else 两分支完全相同（注释却相反）；`ApplyCurveTransform(PointCollection,double)` 全文无调用；三份近 90 行 Toast 构建代码逐字重复；面盘/踏板各一份 `UpdatePresetDisplay`。
- **建议**：删除无效分支/重载；抽取 `ToastService`、`PresetDisplayPresenter` 等共享组件。

### P2-7 游戏 ID/端口在五处重复维护

- **位置**：[TelemetryService.cs:614-616](../Services/TelemetryService.cs#L614-L616)、[TelemetryConfigService.cs:20-39](../Services/TelemetryConfigService.cs#L20-L39)
- **问题**：`GameListConfig`、`TelemetryAPI.GameId`、`GameProcessNames`、`ApplyConfig` switch、`DefaultListenPorts` 各自硬编码同一批 ID/端口；`ApplyAdaptiveMaxRpm` 对所有 `maxRpm==0` 的游戏都填 6000，而注释只针对 LFS/RBR/BeamNG。
- **建议**：建立 `GameId → (端口, 配置策略, 是否追踪 maxRpm)` 单一元数据表；自适应逻辑显式限定集合。

### P2-8 首页仪表为随机模拟数据，计时器常驻

- **位置**：[HomeUserControl.xaml.cs:144-172](../Views/HomeUserControl.xaml.cs#L144-L172)、[HomeUserControl.xaml.cs:843-851](../Views/HomeUserControl.xaml.cs#L843-L851)
- **问题**：温度/力反馈/方向盘/踏板/海报共 5 个 `DispatcherTimer` 在 `Loaded` 启动后从不停止（仅两处局部 Stop，非页面卸载）；仪表全部为随机模拟数据，`SetTemperature/SetForceFeedbackValue/SetSteeringAngle/SetPedalValues` 无任何调用方。
- **建议**：明确演示态标注或接入真实 HID/遥测；`Unloaded` 停止全部计时器，可见时恢复；缓存静态色刷。

### P2-9 游戏页遥测订阅泄漏与空转计时器

- **位置**：[GameUserControl.xaml.cs:1453-1506](../Views/GameUserControl.xaml.cs#L1453-L1506)
- **问题**：4 个遥测事件订阅无对应 `-=`；`_packetCount` 只自增不展示；500ms `_telemetryAnimationTimer.Tick` 为空实现，属于无意义唤醒。
- **建议**：删除空计时器/废弃方法；事件在 `Unloaded` 退订；计数按 1s 汇总一次。

### P2-10 软件更新重试启动前不再复核安装包

- **位置**：[SettingsUserControl.xaml.cs:1589-1593](../Views/SettingsUserControl.xaml.cs#L1589-L1593)、[SettingsUserControl.xaml.cs:1696-1717](../Views/SettingsUserControl.xaml.cs#L1696-L1717)
- **问题**：首次下载校验 SHA-256 后，`_installerPath` 长期保留在临时目录；“已下载”重试路径直接 `Process.Start(UseShellExecute=true)`，不再校验哈希/签名。安装器以管理员运行，临时文件被替换可执行。
- **建议**：每次启动前重新校验 SHA-256 与 Authenticode 签名；失败删除并要求重新下载。

### P2-11 安装器取消功能未接线、静默进度文件不可靠

- **位置**：[HITAPEX.Setup/MainWindow.xaml.cs:575-576](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L575-L576)、[SilentUpdateProgress.cs:14-24](../installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs#L14-L24)、[RegistryHelper.cs:34](../installer/Installer.Core/RegistryHelper.cs#L34)
- **问题**：`_ctx.Cancellation` 创建后从不 `Cancel()`，`FileInstaller` 的取消分支不可达；静默进度文件固定名、非原子写、读取端重复硬编码；卸载项 `EstimatedSize` 固定 128KB，与实际体积无关。
- **建议**：接上取消按钮或删除死分支；进度文件用随机名/进程 ID 并原子替换；按实际 payload 计算大小。

### P2-12 可观测性不足且日志含敏感信息

- **位置**：[ApiClient.cs:106-107](../Services/Data/Api/ApiClient.cs#L106-L107)、[ApiClient.cs:283-305](../Services/Data/Api/ApiClient.cs#L283-L305)、[LoginPopup.xaml.cs:689-723](../Views/LoginPopup.xaml.cs#L689-L723)
- **问题**：全项目仅 `Debug.WriteLine`，Release 无可观测性；`ApiClient` 打印完整请求/响应体（含 JWT、密码哈希）；`LoginPopup` 打印邮箱/JWT 尾部。
- **建议**：接入 Serilog/NLog 落盘并轮转；对 `jwt/password/token/email` 脱敏；正文日志仅在受控开关下输出。

### P2-13 客户端密码为无盐单轮 SHA-256

- **位置**：[PasswordHasher.cs:13-19](../Services/PasswordHasher.cs#L13-L19)
- **问题**：无盐、单轮、确定性哈希；该哈希本身成为“可用凭据”，可被重放；若服务端按原样比对，离线暴破成本极低。
- **建议**：传输走 TLS；服务端使用 Argon2/bcrypt/PBKDF2 加盐存储；客户端仅在 TLS 下传输明文口令，或使用服务端下发的盐/挑战。

### P2-14 高频路径性能与同步 IO

- **位置**：[TelemetryService.cs:595-675](../Services/TelemetryService.cs#L595-L675)、[GameProcessRegistry.cs:83-103](../Services/GameProcessRegistry.cs#L83-L103)、[GameDataService.cs:216-237](../Services/Data/GameDataService.cs#L216-L237)
- **问题**：
  1. 遥测每帧新建 `byte[][]` + 3×64B；`GetTargetDevices` 每帧 LINQ + `FindByVidPid`；`OnPacketsDispatched` 在发送锁内同步触发。
  2. `GameProcessRegistry` 每次 `Process.GetCurrentProcess()` 不 Dispose。
  3. Steam 安装状态扫描在 UI 线程同步做注册表/磁盘 IO。
- **建议**：预分配 3 个 64B 包复用、`ArrayPool<byte>`；设备列表在连接变化时缓存；事件移出锁；缓存自身进程名；Steam 扫描放 `Task.Run`。

---

## 7. 架构与可维护性专项

### 7.1 UI 层体量过大

`SteeringWheelParameterControl` 约 2800 行、`PedalParameterControl` 约 2500 行、`SettingsUserControl` 约 2500 行、`PresetListPopup` 约 2000 行。协议下发、状态机、弹窗构建、动画全部写在 code-behind。

**建议**：按“参数快照 VM / 协议下发服务 / 弹窗控制器”逐步拆分；至少先把 `HasUnsavedChanges`、`_isPresetModified`、`_isApplyingPreset` 抽成独立状态机。

### 7.2 模型定义位置不合理

`PresetItem` 定义在 [PresetListPopup.xaml.cs:2174](../Views/DeviceParameters/PresetListPopup.xaml.cs#L2174)，被多个 View 与服务共用。

**建议**：移到 `Models/`，避免 View 之间的隐式依赖。

### 7.3 服务定位器 + 静态事件

`App` 以 11 个静态属性暴露服务，视图直接 `App.XXX` 访问并订阅单例事件，生命周期无人管理。

**建议**：短期统一 `IDisposable`/`Loaded-Unloaded` 配对；长期引入轻量 DI 容器与 `WeakEventManager`。

### 7.4 游戏元数据五处重复

`GameListConfig`、`TelemetryAPI.GameId`、`GameProcessNames`、`TelemetryConfigService.ApplyConfig`、`DefaultListenPorts` 各自硬编码同一批 ID/端口。

**建议**：以 `GameId` 枚举为唯一来源，生成其余映射表；新增游戏只改一处。

### 7.5 样式与控件重复

ComboBox 斜角 Popup、ScrollBar 模板、游戏卡片模板、Toast、AccentGradient 在多个 XAML 中重复 5+ 份。

**建议**：收敛到 `App.xaml` 的共享 ResourceDictionary，减少视觉漂移。

### 7.6 可观测性与测试缺失

无日志框架、无崩溃报告、无自动化测试工程、无 `.editorconfig`。协议 `Build*/Parse*` 是纯静态函数，最适合补单元测试。

**建议**：
- 补协议帧重组、命令配对、预设导入、安装器路径校验、遥测生命周期的单元测试。
- 引入日志框架与崩溃报告。
- 配置 `.editorconfig` 与 CI 警告门禁。

### 7.7 依赖与权限

- `app.manifest` 声明 `requireAdministrator`，每次启动触发 UAC；建议评估降为 `asInvoker`，仅固件刷写/安装器提权。
- `TelemetrySDK.dll` 为 x64 原生库，缺少缺失/位数不符的优雅降级。
- `System.Drawing.Common` 仅 Windows 可用，与当前 WPF 目标一致，但建议在文档中明确平台约束。

---

## 8. 性能优化专题

| 热点 | 现状 | 问题 | 建议 |
|---|---|---|---|
| 遥测打包 | 每帧 `new byte[][]` + 3×64B | 60Hz 下持续 gen0 垃圾 | 预分配包缓冲复用；必要时 `ArrayPool<byte>` |
| 遥测设备枚举 | 每帧 LINQ + `FindByVidPid` | 每帧重复分配/查找 | 连接变化时缓存设备列表 |
| 遥测事件 | `OnPacketsDispatched` 在发送锁内触发 | 订阅者逻辑延长扭矩线程等锁 | 事件移出锁，或仅投递 Dispatcher |
| 串口写 | 遥测 60Hz + 扭矩 360Hz + UI 命令并发 | 带宽饱和、帧交错、命令超时 | 单一写队列/写锁；命令与遥测分级限流 |
| HID 读取 | 同步 `ReadFile` 轮询 | 每设备占用线程池线程 | 重叠 I/O + `CancelIoEx` |
| 首页动画 | 5 个 DispatcherTimer 常驻 | 页面不可见仍 80 次/秒重绘 | `Unloaded` 停止；缓存色刷/几何 |
| 设置页 schtasks | UI 线程 `WaitForExit(8000/10000)` | 最长 8-10 秒卡顿 | `WaitForExitAsync` + 异步读输出 |
| Steam 扫描 | UI 线程同步注册表/磁盘 IO | 慢盘/网络盘卡顿 | `Task.Run` + 结果回 UI |
| HTTP 下载 | 每次 new HttpClient；response 未 Dispose | 端口/句柄占用 | 复用静态 HttpClient；`using var response` |
| 日志 | 全量 Debug.WriteLine | Release 不可观测，高频字符串拼接 | 结构化日志 + 级别控制 |

---

## 9. 安全专项

| 编号 | 风险 | 位置 | 建议 |
|---|---|---|---|
| S-1 | 长期 API Token + 内网地址硬编码四份 | [GameDataService.cs:24-28](../Services/Data/GameDataService.cs#L24-L28) 等 | 外置配置/短期 JWT；立即轮换 |
| S-2 | 安装器 Zip Slip | [FileInstaller.cs:82-107](../installer/Installer.Core/FileInstaller.cs#L82-L107) | 目录边界校验 / `Path.GetRelativePath` |
| S-3 | 卸载器 `--drop-self` 任意目录递归删除 | [Program.cs:32-38](../installer/HITAPEX.Uninstaller/Program.cs#L32-L38) | 校验安装目录/系统目录/盘符根 |
| S-4 | 发布版优先加载外部 `payload.zip` | [PayloadReader.cs:39-47](../installer/Installer.Core/PayloadReader.cs#L39-L47) | 发布强制内嵌并校验签名/哈希 |
| S-5 | 软件更新重试不复核安装包 | [SettingsUserControl.xaml.cs:1589-1593](../Views/SettingsUserControl.xaml.cs#L1589-L1593) | 启动前重新校验 SHA-256/签名 |
| S-6 | API 日志含 JWT/密码哈希/邮箱 | [ApiClient.cs:106-107](../Services/Data/Api/ApiClient.cs#L106-L107) | 日志脱敏 |
| S-7 | 客户端密码无盐 SHA-256 | [PasswordHasher.cs:13-19](../Services/PasswordHasher.cs#L13-L19) | 服务端加盐慢哈希；TLS |
| S-8 | `requireAdministrator` 全生命周期提权 | `app.manifest` | 评估 `asInvoker`，按需提权 |
| S-9 | 预设“加密”实际禁用 | [PresetEncryptor.cs:17-23](../Services/PresetEncryptor.cs#L17-L23) | 明确产品策略：要么启用并保护密钥，要么删除误导性加密设计 |

---

## 10. 修复路线图

### 阶段 1：发布阻断与安全（P0）

1. 串口帧重组 + 应答命令码匹配 + 命令串行化（P0-1/2/3）。
2. 安装器 Zip Slip、默认路径校验、失败状态复位、`--drop-self` 路径约束（P0-5/6/7/8）。
3. Token 外置并轮换（P0-9）。
4. `TelemetryService.Dispose` 真正停止采集（P0-4）。
5. Splash 等待超时与异常兜底（P0-10）。

### 阶段 2：稳定性与数据一致性（P1-1 ~ P1-10）

- 固件更新锁与并发/等待器（P1-1、P1-5）。
- USB 重连/状态机、HID 读取、串口写锁（P1-2/3/4）。
- 遥测生命周期、状态门控、配置备份/原子写（P1-6/7）。
- ApiClient 超时/反序列化/幂等重试、Token 刷新单飞（P1-8/9）。
- 本地缓存与预设校验（P1-10）。

### 阶段 3：UI 流程与可维护性（P1-11 ~ P1-19 + P2）

- 主窗口/DPI/托盘/最小化初始化（P1-11/12）。
- 未保存保护、设备参数页状态机（P1-13/16）。
- 设置页/登录页更新与倒计时流程（P1-17/19）。
- 事件订阅生命周期、全局异常（P1-14/15）。
- 安装/卸载回滚与清理（P1-18）。
- 抽取 Toast/预设展示/游戏元数据/样式资源（P2-6/7）。
- 补日志、测试与 CI 警告门禁（P2-1/12、7.6）。

---

## 附录 A：问题跟踪清单

> 状态统一为“待处理”，修复后由负责人更新为“已修复/已验证”。

| 编号 | 标题 | 级别 | 主要位置 | 状态 |
|---|---|---|---|---|
| P0-1 | 串口接收无 64B 帧重组 | P0 | `Services/Usb/DeviceSerialChannel.cs:225-291` | 已修复（真实串口验证通过） |
| P0-2 | 应答不校验命令码 | P0 | `Services/Usb/DeviceProtocolService.cs:103-120,363-405` | 已修复（协议匹配测试通过） |
| P0-3 | 并发命令互相取消 | P0 | `Services/Usb/DeviceProtocolService.cs:319-380,1058-1091` | 已修复（并发测试通过） |
| P0-4 | Telemetry Dispose 不停采集 | P0 | `Services/TelemetryService.cs:955-978` | 已修复（生命周期测试通过） |
| P0-5 | 安装器 Zip Slip | P0 | `installer/Installer.Core/FileInstaller.cs:54-94` | 已修复（Zip Slip 测试通过） |
| P0-6 | 安装器默认路径阻断 | P0 | `installer/HITAPEX.Setup/MainWindow.xaml.cs:344-400,680-708` | 已修复（路径校验测试通过） |
| P0-7 | 安装失败状态卡死 | P0 | `installer/HITAPEX.Setup/MainWindow.xaml.cs:701-863` | 已修复（待向导手动回归） |
| P0-8 | 卸载器任意目录删除 | P0 | `installer/Installer.Core/SelfRemoval.cs:71-146` | 已修复（安全校验测试通过） |
| P0-9 | Token/内网地址硬编码 | P0 | `Services/Data/Api/ApiEnvironment.cs` | 部分修复（已集中单点，Token 待外置/轮换） |
| P0-10 | Splash 等待无超时 | P0 | `App.xaml.cs:47-140,151-189` | 已修复（待启动路径手动回归） |
| P1-1 | 固件更新锁泄漏 | P1 | `Views/SettingsUserControl.xaml.cs:240-253` | 已修复（窗口检查提前到置锁前） |
| P1-2 | USB 重连/状态/轮询 | P1 | `Services/Usb/*` | 待处理 |
| P1-3 | HID 读取与键 | P1 | `Services/Usb/HidService.cs` | 待处理 |
| P1-4 | 串口写并发/带宽 | P1 | `DeviceSerialChannel.cs` / `TelemetryService.cs` | 待处理 |
| P1-5 | 固件升级并发/等待器 | P1 | `Services/Usb/FirmwareUpdateService.cs:137-906` | 已修复（并发/快速重连测试通过） |
| P1-6 | 遥测生命周期/门控 | P1 | `Services/TelemetryService.cs:165-306,465-549,559-655` | 已修复（生命周期测试通过） |
| P1-7 | 遥测配置备份/原子写 | P1 | `Services/TelemetryConfigService.cs` | 待处理 |
| P1-8 | ApiClient 语义 | P1 | `Services/Data/Api/ApiClient.cs` | 待处理 |
| P1-9 | 会话/Token 刷新 | P1 | `UserApiService.cs` / `ApiClient.cs` | 待处理 |
| P1-10 | 本地持久化/预设校验 | P1 | `LocalGameCacheService.cs` / `PresetService.cs` | 待处理 |
| P1-11 | 主窗口/DPI/最小化 | P1 | `App.xaml.cs` / `MainWindow.xaml.cs` | 待处理 |
| P1-12 | 托盘/退出路径 | P1 | `Helpers/TrayIcon.cs` / `MainWindow.xaml.cs` | 待处理 |
| P1-13 | 未保存标志卡死 | P1 | `MainWindow.xaml.cs` / 参数控件 | 待处理 |
| P1-14 | 全局异常/async void | P1 | `App.xaml.cs` / 多个 View | 待处理 |
| P1-15 | 事件订阅泄漏 | P1 | `MainWindowViewModel` / Home/Game/参数控件 | 待处理 |
| P1-16 | 设备参数页状态机 | P1 | `SteeringWheel/Pedal/Rpm` | 待处理 |
| P1-17 | 设置页更新流程 | P1 | `SettingsUserControl.xaml.cs` | 待处理 |
| P1-18 | 安装/卸载回滚 | P1 | `installer/*` | 待处理 |
| P1-19 | 登录/验证码/合规 | P1 | `Views/LoginPopup.xaml.cs` | 待处理 |
| P2-1 | 编译警告未清零 | P2 | 主程序/Setup | 待处理 |
| P2-2 | ModalDialog DP 回调 NRE | P2 | `Controls/ModalDialog.xaml.cs` | 待处理 |
| P2-3 | MarqueeBehavior 生命周期 | P2 | `Helpers/MarqueeBehavior.cs` | 待处理 |
| P2-4 | SkipInkTextBlock 缓存 | P2 | `Controls/SkipInkTextBlock.cs` | 待处理 |
| P2-5 | 型号名/魔法数字硬编码 | P2 | 参数控件 | 待处理 |
| P2-6 | 重复代码/死代码 | P2 | 多个 View | 待处理 |
| P2-7 | 游戏元数据五处重复 | P2 | `GameListConfig` / `TelemetryService` 等 | 待处理 |
| P2-8 | 首页模拟仪表/计时器 | P2 | `Views/HomeUserControl.xaml.cs` | 待处理 |
| P2-9 | 游戏页空计时器/订阅 | P2 | `Views/GameUserControl.xaml.cs` | 待处理 |
| P2-10 | 更新重试不复核包 | P2 | `Views/SettingsUserControl.xaml.cs` | 待处理 |
| P2-11 | 安装器取消/进度文件 | P2 | `installer/*` | 待处理 |
| P2-12 | 日志可观测性/敏感日志 | P2 | `ApiClient.cs` 等 | 待处理 |
| P2-13 | 密码无盐哈希 | P2 | `Services/PasswordHasher.cs` | 待处理 |
| P2-14 | 高频路径性能/同步 IO | P2 | `TelemetryService` 等 | 待处理 |

---

## 附录 B：审查限制与说明

1. 本次审查以源码静态分析为主，未进行真实设备插拔、固件刷写、弱网/断网、断电写入等破坏性验证。
2. 部分问题属于“特定时序/特定硬件状态”下才会触发的边缘路径，已在各条目中注明触发条件。
3. 基座参数页及基座专属未完成区域未纳入；待基座功能定稿后，建议对 `BaseParameterControl` 与基座固件分支再做一次专项复核。
4. 文档中的行号以当前工作区为准；后续代码修改后需重新定位。
5. 文档不包含任何真实 Token/密钥；敏感值已脱敏。

---

*报告结束。*
