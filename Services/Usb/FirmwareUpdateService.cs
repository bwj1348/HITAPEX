using System.Collections.Concurrent;
using System.Diagnostics;
using HITAPEX.Models;
using HITAPEX.Models.Usb;

namespace HITAPEX.Services.Usb;

/// <summary>
/// 固件更新流程阶段枚举。
/// </summary>
public enum FirmwareUpdatePhase
{
    /// <summary>空闲，未开始更新</summary>
    Idle,
    /// <summary>检查设备当前处于正常模式还是更新模式</summary>
    CheckingMode,
    /// <summary>发送切换命令，使设备从正常模式进入更新模式</summary>
    SwitchingToUpdateMode,
    /// <summary>等待设备以更新模式重新连接</summary>
    WaitingForUpdateModeDevice,
    /// <summary>等待基座蓝牙芯片进入 BOOT 更新模式（通过设备信息包的蓝牙模式字节判断）</summary>
    WaitingForBluetoothUpdateMode,
    /// <summary>发送更新开始命令</summary>
    StartingUpdate,
    /// <summary>传输固件数据包</summary>
    TransferringData,
    /// <summary>发送更新完成命令，设备执行固件写入和校验</summary>
    CompletingUpdate,
    /// <summary>更新成功完成</summary>
    Success,
    /// <summary>更新失败</summary>
    Failed,
    /// <summary>更新被取消</summary>
    Cancelled
}

/// <summary>
/// 固件更新进度信息。
/// </summary>
public class FirmwareUpdateProgress
{
    /// <summary>当前更新阶段</summary>
    public FirmwareUpdatePhase Phase { get; set; } = FirmwareUpdatePhase.Idle;
    /// <summary>状态描述文本（用于 UI 显示）</summary>
    public string StatusMessage { get; set; } = "";
    /// <summary>当前传输的数据包序号</summary>
    public int CurrentPacket { get; set; }
    /// <summary>总数据包数</summary>
    public int TotalPackets { get; set; }
    /// <summary>当前组件名称（如"蓝牙芯片"、"主控芯片"）</summary>
    public string ComponentName { get; set; } = "";
    /// <summary>当前组件序号（从 0 开始）</summary>
    public int ComponentIndex { get; set; }
    /// <summary>组件总数，多组件更新时用于把单组件进度折算为整体进度</summary>
    public int ComponentCount { get; set; } = 1;

    /// <summary>传输进度百分比（0-100），多组件时为整体进度</summary>
    public int ProgressPercent
    {
        get
        {
            var packetPercent = TotalPackets > 0 ? (int)(CurrentPacket * 100L / TotalPackets) : 0;
            if (ComponentCount <= 1) return Math.Clamp(packetPercent, 0, 100);

            var overall = (ComponentIndex * 100L + packetPercent) / ComponentCount;
            return (int)Math.Clamp(overall, 0, 100);
        }
    }

    /// <summary>错误信息（失败时设置）</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>设备唯一标识</summary>
    public string DeviceKey { get; set; } = "";
    /// <summary>设备显示名称</summary>
    public string DeviceName { get; set; } = "";
}

/// <summary>
/// 固件更新结果。
/// </summary>
public class FirmwareUpdateResult
{
    /// <summary>更新是否成功</summary>
    public bool Success { get; set; }
    /// <summary>失败时的错误信息</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>更新后的主控固件版本号</summary>
    public string NewVersion { get; set; } = "";
    /// <summary>更新后的蓝牙芯片固件版本号（仅基座）</summary>
    public string NewBluetoothVersion { get; set; } = "";
}

/// <summary>
/// 基座固件更新包：蓝牙芯片固件 + 主控双核固件。
/// 任一字段为 null 表示本次不更新该组件。
/// </summary>
public class BaseFirmwareUpdatePackage
{
    /// <summary>蓝牙芯片固件数据</summary>
    public byte[]? BluetoothData { get; set; }
    /// <summary>蓝牙芯片目标版本号</summary>
    public string? BluetoothVersion { get; set; }
    /// <summary>主控核心1固件数据</summary>
    public byte[]? Core1Data { get; set; }
    /// <summary>主控核心2固件数据</summary>
    public byte[]? Core2Data { get; set; }
    /// <summary>主控芯片目标版本号</summary>
    public string? MainControllerVersion { get; set; }

    /// <summary>是否需要更新蓝牙芯片</summary>
    public bool HasBluetooth => BluetoothData is { Length: > 0 };
    /// <summary>是否需要更新主控芯片</summary>
    public bool HasMainController => Core1Data is { Length: > 0 } || Core2Data is { Length: > 0 };
}

/// <summary>
/// 固件更新服务 —— 执行完整的设备固件更新流程。
/// 面盘/踏板：模式检测 → 切换更新模式 → 等待重连 → 开始 → 传输 → 完成。
/// 基座：蓝牙芯片（0x7711）→ 主控核心1（0x5634）→ 主控核心2（0x7812）串行刷写。
/// </summary>
/// <remarks>
/// 协议参考：docs/乘游直驱方向盘与PC软件usb通信协议 v0.1.md 第 6 节"设备固件更新"。
/// 数据包大小：MaxFirmwareChunkSize=54 字节，连续 10 次超时自动中止。
/// </remarks>
public class FirmwareUpdateService
{
    private readonly IUsbSerialManager _manager;
    private readonly DeviceProtocolService _protocol;

    private const int MaxFirmwareChunkSize = 54;
    private const int DataPacketTimeoutMs = 1500;
    private const int CompleteCommandTimeoutMs = 5000;
    private const int MaxConsecutiveTimeouts = 10;
    private const int DeviceReconnectTimeoutMs = 10000;
    private const int BluetoothModePollIntervalMs = 500;

    private readonly SemaphoreSlim _updateGate = new(1, 1);
    private CancellationTokenSource? _currentUpdateCts;
    private readonly ConcurrentDictionary<string, DeviceUpdateWaiter> _deviceWaiters = new();

    private sealed record DeviceUpdateWaiter(
        VidPidPair Target,
        TaskCompletionSource<UsbDeviceInfo> Completion);

    /// <summary>是否正在执行固件更新</summary>
    public bool IsUpdating => _updateGate.CurrentCount == 0;

    /// <summary>固件更新进度变化事件</summary>
    public event Action<FirmwareUpdateProgress>? ProgressChanged;
    /// <summary>调试日志事件（用于 UI 日志面板）</summary>
    public event Action<string>? DebugLog;

    // 协议命令码 — 固件更新专用，由 FirmwareUpdateService 管理
    public const int SwitchModeSubCommand = 0x2026;
    public const int WheelDeviceCommand = 0x7913;
    public const int PedalDeviceCommand = 0x7A14;
    public const int SwitchWheelCommand = 0xF3F3;
    public const int SwitchPedalCommand = 0xF4F4;
    public const int SwitchBluetoothCommand = 0xF2F2;
    public const int SwitchMainControllerCommand = 0xF0F0;
    public const int BluetoothDeviceCommand = 0x7711;
    public const int MainChipCore1Command = 0x5634;
    public const int MainChipCore2Command = 0x7812;

    /// <summary>
    /// 初始化固件更新服务。
    /// </summary>
    /// <param name="manager">USB 串口管理器，用于设备通信</param>
    /// <param name="protocol">设备协议服务，用于构建/解析命令帧</param>
    public FirmwareUpdateService(IUsbSerialManager manager, DeviceProtocolService protocol)
    {
        _manager = manager;
        _protocol = protocol;
        _manager.DeviceConnected += OnDeviceConnected;
    }

    private void OnDeviceConnected(UsbDeviceInfo device)
    {
        DebugLog?.Invoke($"设备已连接: {device.DeviceKey} (VID={device.Vid:X4}, PID={device.Pid:X4})");

        // 只通知等待同一更新模式 VID/PID 的等待者
        if (!DeviceRegistry.IsUpdateMode(device.Vid, device.Pid))
            return;

        foreach (var waiter in _deviceWaiters.Values)
        {
            if (waiter.Target.Vid == device.Vid &&
                waiter.Target.Pid == device.Pid &&
                waiter.Completion.TrySetResult(device))
            {
                break;
            }
        }
    }

    /// <summary>
    /// 尝试开始一个固件更新会话。同一时刻只允许一个会话，第二个调用立即失败。
    /// </summary>
    private bool TryBeginUpdateSession(CancellationToken external, out CancellationTokenSource sessionCts)
    {
        if (!_updateGate.Wait(0))
        {
            sessionCts = null!;
            return false;
        }

        try
        {
            sessionCts = CancellationTokenSource.CreateLinkedTokenSource(external);
            Volatile.Write(ref _currentUpdateCts, sessionCts);
            return true;
        }
        catch
        {
            _updateGate.Release();
            throw;
        }
    }

    /// <summary>
    /// 结束更新会话：只清理本次会话自己的 CTS，避免误 Dispose 其他会话。
    /// </summary>
    private void EndUpdateSession(CancellationTokenSource sessionCts)
    {
        if (ReferenceEquals(Volatile.Read(ref _currentUpdateCts), sessionCts))
            Volatile.Write(ref _currentUpdateCts, null);

        sessionCts.Dispose();
        _updateGate.Release();
    }

    private void ReportProgress(FirmwareUpdateProgress progress)
    {
        Debug.WriteLine($"[FirmwareUpdate] {progress.Phase}: {progress.StatusMessage} ({progress.ProgressPercent}%)");
        DebugLog?.Invoke($"[{progress.Phase}] {progress.StatusMessage}");
        ProgressChanged?.Invoke(progress);
    }

    /// <summary>
    /// 根据 VID/PID 从 DeviceRegistry 查设备类型，返回对应的固件更新设备命令码。
    /// </summary>
    public static int GetDeviceCommandForVid(int vid, int pid)
    {
        var deviceType = DeviceRegistry.GetDeviceType(vid, pid);
        return deviceType == DeviceType.Pedal ? PedalDeviceCommand : WheelDeviceCommand;
    }

    /// <summary>
    /// 根据 VID/PID 从 DeviceRegistry 查设备类型，构建切换更新模式的命令帧。
    /// </summary>
    public static byte[] GetSwitchModeCommandForVid(int vid, int pid)
    {
        var deviceType = DeviceRegistry.GetDeviceType(vid, pid);
        var cmd = deviceType == DeviceType.Pedal ? SwitchPedalCommand : SwitchWheelCommand;
        return DeviceProtocolService.BuildSwitchModeCommand(cmd);
    }

    /// <summary>
    /// Determine the device type based on VID/PID (from DeviceRegistry).
    /// </summary>
    public static DeviceType GetDeviceTypeFromVidPid(int vid, int pid)
    {
        return DeviceRegistry.GetDeviceType(vid, pid);
    }

    /// <summary>
    /// Get device display name based on VID/PID (from DeviceRegistry).
    /// </summary>
    public static string GetDeviceDisplayName(int vid, int pid)
    {
        return DeviceRegistry.GetDisplayName(vid, pid);
    }

    /// <summary>
    /// Check if a device is in update mode based on its PID (from DeviceRegistry).
    /// </summary>
    public static bool IsUpdateMode(int vid, int pid)
    {
        return DeviceRegistry.IsUpdateMode(vid, pid);
    }

    /// <summary>
    /// 计算固件数据需要的数据包数量（每包最多 54 字节）。
    /// </summary>
    private static int GetPacketCount(int dataLength) =>
        (dataLength + MaxFirmwareChunkSize - 1) / MaxFirmwareChunkSize;

    // ════════════════════════════════════════════════════════════════
    // 面盘 / 踏板 固件更新
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// Execute the complete firmware update flow for wheel / pedal.
    /// </summary>
    public async Task<FirmwareUpdateResult> UpdateFirmwareAsync(
        UsbDeviceInfo device,
        FirmwareVersionInfo firmwareInfo,
        byte[] firmwareData,
        CancellationToken ct = default)
    {
        if (!TryBeginUpdateSession(ct, out var sessionCts))
            return Failure("已有固件更新正在进行，请等待当前更新结束");

        var linkedCt = sessionCts.Token;

        var progress = new FirmwareUpdateProgress
        {
            DeviceKey = device.DeviceKey,
            DeviceName = firmwareInfo.DeviceName ?? "",
            ComponentCount = 1,
            ComponentIndex = 0
        };

        try
        {
            var deviceCommand = GetDeviceCommandForVid(device.Vid, device.Pid);
            var deviceName = GetDeviceDisplayName(device.Vid, device.Pid);
            progress.ComponentName = deviceName;

            // Step 1: Check if device is in update mode or normal mode
            progress.Phase = FirmwareUpdatePhase.CheckingMode;
            progress.StatusMessage = $"正在检查{deviceName}模式...";
            ReportProgress(progress);

            var currentDevice = device;
            var inUpdateMode = IsUpdateMode(currentDevice.Vid, currentDevice.Pid);

            // Step 2: If normal mode, switch to update mode
            if (!inUpdateMode)
            {
                progress.Phase = FirmwareUpdatePhase.SwitchingToUpdateMode;
                progress.StatusMessage = $"正在切换{deviceName}到更新模式...";
                ReportProgress(progress);

                var descriptor = DeviceRegistry.FindByVidPid(currentDevice.Vid, currentDevice.Pid);
                if (descriptor == null)
                    return Failure($"未注册的设备型号: VID={currentDevice.Vid:X4}, PID={currentDevice.Pid:X4}");

                // 先注册等待器，再发送切换命令，避免设备快速重连时漏掉事件
                var waiter = RegisterUpdateModeWaiter(descriptor.UpdateMode);
                if (waiter == null)
                    return Failure("已有等待更新模式设备的请求");

                try
                {
                    var switchCmd = GetSwitchModeCommandForVid(currentDevice.Vid, currentDevice.Pid);
                    DebugLog?.Invoke($"发送切换模式命令 -> {deviceName}: {BitConverter.ToString(switchCmd.Take(4).ToArray())}");

                    if (!_manager.SendToDevice(currentDevice.DeviceKey, switchCmd))
                        return Failure("发送切换更新模式命令失败");

                    // Wait for device to reconnect in update mode
                    progress.Phase = FirmwareUpdatePhase.WaitingForUpdateModeDevice;
                    progress.StatusMessage = "等待设备以更新模式重新连接...";
                    ReportProgress(progress);

                    var reconnected = await WaitForUpdateModeDeviceAsync(waiter, linkedCt);
                    if (reconnected == null)
                    {
                        if (linkedCt.IsCancellationRequested)
                            return ReportCancelled(progress);

                        return Failure("等待设备进入更新模式超时，请检查设备连接");
                    }

                    currentDevice = reconnected;
                    DebugLog?.Invoke($"设备已进入更新模式: {currentDevice.DeviceKey}");
                }
                finally
                {
                    RemoveWaiter(waiter);
                }
            }

            var flashResult = await FlashComponentAsync(
                currentDevice.DeviceKey, deviceCommand, firmwareData, sendStartCommand: true,
                packetOffset: 0, packetTotal: GetPacketCount(firmwareData.Length),
                progress, linkedCt);

            if (flashResult != null) return flashResult;

            // 设备回复 status=0 即视为更新完成，设备随后会自行复位进入正常模式
            progress.Phase = FirmwareUpdatePhase.Success;
            progress.StatusMessage = "固件更新成功";
            ReportProgress(progress);

            return new FirmwareUpdateResult
            {
                Success = true,
                NewVersion = firmwareInfo.Version
            };
        }
        catch (OperationCanceledException)
        {
            return ReportCancelled(progress);
        }
        catch (Exception ex)
        {
            return ReportException(progress, ex);
        }
        finally
        {
            EndUpdateSession(sessionCts);
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 基座 固件更新（蓝牙芯片 → 主控核心1 → 主控核心2）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 执行基座固件更新：先刷蓝牙芯片（0x7711），再依次刷主控核心1（0x5634）与核心2（0x7812）。
    /// 协议要求主控失败后重试需从该芯片的步骤1重新开始，因此任一步失败即中止后续步骤。
    /// </summary>
    /// <param name="device">当前基座设备（正常模式或更新模式均可）</param>
    /// <param name="package">待刷写的固件数据包</param>
    /// <param name="ct">取消令牌</param>
    public async Task<FirmwareUpdateResult> UpdateBaseFirmwareAsync(
        UsbDeviceInfo device,
        BaseFirmwareUpdatePackage package,
        CancellationToken ct = default)
    {
        if (!TryBeginUpdateSession(ct, out var sessionCts))
            return Failure("已有固件更新正在进行，请等待当前更新结束");

        var linkedCt = sessionCts.Token;

        // 基座已处于主控更新模式时，固件信息包不可用，只能执行主控更新
        var alreadyInUpdateMode = IsUpdateMode(device.Vid, device.Pid);
        var doBluetooth = package.HasBluetooth && !alreadyInUpdateMode;
        var doMainController = package.HasMainController;

        var progress = new FirmwareUpdateProgress
        {
            DeviceKey = device.DeviceKey,
            DeviceName = GetDeviceDisplayName(device.Vid, device.Pid),
            ComponentCount = Math.Max(1, (doBluetooth ? 1 : 0) + (doMainController ? 1 : 0)),
            ComponentIndex = 0
        };

        try
        {
            if (!doBluetooth && !doMainController)
                return Failure("没有需要更新的固件组件");

            if (alreadyInUpdateMode && package.HasBluetooth)
                DebugLog?.Invoke("基座处于更新模式，跳过蓝牙芯片更新");

            var componentIndex = 0;

            // ── 蓝牙芯片 ──
            if (doBluetooth)
            {
                progress.ComponentIndex = componentIndex;
                progress.ComponentName = "蓝牙芯片";
                progress.CurrentPacket = 0;
                progress.TotalPackets = 0;

                progress.Phase = FirmwareUpdatePhase.CheckingMode;
                progress.StatusMessage = "正在检查蓝牙芯片模式...";
                ReportProgress(progress);

                var info = await GetDeviceInfoAsync(device, DeviceType.Base);
                if (info == null)
                    return Failure("无法获取基座设备信息");

                if (!info.IsBluetoothInUpdateMode)
                {
                    progress.Phase = FirmwareUpdatePhase.SwitchingToUpdateMode;
                    progress.StatusMessage = "正在切换蓝牙芯片到更新模式...";
                    ReportProgress(progress);

                    if (!_manager.SendToDevice(device.DeviceKey,
                        DeviceProtocolService.BuildSwitchModeCommand(SwitchBluetoothCommand)))
                        return Failure("发送蓝牙芯片切换更新模式命令失败");

                    progress.Phase = FirmwareUpdatePhase.WaitingForBluetoothUpdateMode;
                    progress.StatusMessage = "等待蓝牙芯片进入更新模式...";
                    ReportProgress(progress);

                    if (!await WaitForBluetoothUpdateModeAsync(device, linkedCt))
                    {
                        // 协议 6.2 步骤3：仍为正常模式时从步骤1重新开始（重发切换命令）
                        DebugLog?.Invoke("蓝牙芯片未进入更新模式，重发切换命令...");
                        if (!_manager.SendToDevice(device.DeviceKey,
                            DeviceProtocolService.BuildSwitchModeCommand(SwitchBluetoothCommand)))
                            return Failure("发送蓝牙芯片切换更新模式命令失败");

                        if (!await WaitForBluetoothUpdateModeAsync(device, linkedCt))
                            return Failure("等待蓝牙芯片进入更新模式超时，请重试");
                    }
                }

                var btResult = await FlashComponentAsync(
                    device.DeviceKey, BluetoothDeviceCommand, package.BluetoothData!, sendStartCommand: true,
                    packetOffset: 0, packetTotal: GetPacketCount(package.BluetoothData!.Length),
                    progress, linkedCt);

                if (btResult != null) return btResult;
                componentIndex++;

                // 蓝牙芯片刷写完成后会自动复位，留出切换主控前的缓冲时间
                await Task.Delay(1000, linkedCt);
            }

            // ── 主控芯片（核心1 + 核心2） ──
            if (doMainController)
            {
                progress.ComponentIndex = componentIndex;
                progress.ComponentName = "主控芯片";
                progress.CurrentPacket = 0;
                progress.TotalPackets = 0;

                progress.Phase = FirmwareUpdatePhase.CheckingMode;
                progress.StatusMessage = "正在检查主控芯片模式...";
                ReportProgress(progress);

                var currentDevice = device;
                if (!IsUpdateMode(currentDevice.Vid, currentDevice.Pid))
                {
                    var descriptor = DeviceRegistry.FindByVidPid(currentDevice.Vid, currentDevice.Pid);
                    if (descriptor == null)
                        return Failure($"未注册的设备型号: VID={currentDevice.Vid:X4}, PID={currentDevice.Pid:X4}");

                    // 先注册等待器，再发送切换命令，避免设备快速重连时漏掉事件
                    var waiter = RegisterUpdateModeWaiter(descriptor.UpdateMode);
                    if (waiter == null)
                        return Failure("已有等待更新模式设备的请求");

                    try
                    {
                        progress.Phase = FirmwareUpdatePhase.SwitchingToUpdateMode;
                        progress.StatusMessage = "正在切换主控芯片到更新模式...";
                        ReportProgress(progress);

                        if (!_manager.SendToDevice(currentDevice.DeviceKey,
                            DeviceProtocolService.BuildSwitchModeCommand(SwitchMainControllerCommand)))
                            return Failure("发送切换主控更新模式命令失败");

                        progress.Phase = FirmwareUpdatePhase.WaitingForUpdateModeDevice;
                        progress.StatusMessage = "等待基座以更新模式重新连接...";
                        ReportProgress(progress);

                        var reconnected = await WaitForUpdateModeDeviceAsync(waiter, linkedCt);
                        if (reconnected == null)
                        {
                            if (linkedCt.IsCancellationRequested)
                                return ReportCancelled(progress);

                            return Failure("等待基座进入更新模式超时，请检查设备连接");
                        }

                        currentDevice = reconnected;
                        DebugLog?.Invoke($"基座已进入更新模式: {currentDevice.DeviceKey}");
                    }
                    finally
                    {
                        RemoveWaiter(waiter);
                    }
                }

                var core1 = package.Core1Data;
                var core2 = package.Core2Data;
                var packetTotal = (core1 is { Length: > 0 } ? GetPacketCount(core1.Length) : 0)
                                  + (core2 is { Length: > 0 } ? GetPacketCount(core2.Length) : 0);

                // 核心1：更新开始 → 数据传输 → 更新完成
                if (core1 is { Length: > 0 })
                {
                    var r1 = await FlashComponentAsync(
                        currentDevice.DeviceKey, MainChipCore1Command, core1, sendStartCommand: true,
                        packetOffset: 0, packetTotal: packetTotal, progress, linkedCt);
                    if (r1 != null) return r1;
                }

                // 核心2：协议 6.3 未定义"更新开始"命令，直接传输数据后发送完成命令
                if (core2 is { Length: > 0 })
                {
                    var r2 = await FlashComponentAsync(
                        currentDevice.DeviceKey, MainChipCore2Command, core2, sendStartCommand: false,
                        packetOffset: core1 is { Length: > 0 } ? GetPacketCount(core1.Length) : 0,
                        packetTotal: packetTotal, progress, linkedCt);
                    if (r2 != null) return r2;
                }
            }

            progress.Phase = FirmwareUpdatePhase.Success;
            progress.StatusMessage = "固件更新成功";
            ReportProgress(progress);

            return new FirmwareUpdateResult
            {
                Success = true,
                NewVersion = package.MainControllerVersion ?? "",
                NewBluetoothVersion = package.BluetoothVersion ?? ""
            };
        }
        catch (OperationCanceledException)
        {
            return ReportCancelled(progress);
        }
        catch (Exception ex)
        {
            return ReportException(progress, ex);
        }
        finally
        {
            EndUpdateSession(sessionCts);
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 单组件刷写（更新开始 → 数据包 → 更新完成）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 对单个组件执行"更新开始 → 固件数据 → 更新完成"三段握手。
    /// </summary>
    /// <param name="deviceKey">目标设备 Key（基座进入更新模式后为重连后的新 Key）</param>
    /// <param name="deviceCommand">设备命令码（0x7913 / 0x7A14 / 0x7711 / 0x5634 / 0x7812）</param>
    /// <param name="firmwareData">固件数据</param>
    /// <param name="sendStartCommand">是否发送更新开始命令（主控核心2 无此命令）</param>
    /// <param name="packetOffset">该组件在整体数据包进度中的起始偏移</param>
    /// <param name="packetTotal">整体数据包总数</param>
    /// <returns>成功返回 null，失败返回失败结果</returns>
    private async Task<FirmwareUpdateResult?> FlashComponentAsync(
        string deviceKey,
        int deviceCommand,
        byte[] firmwareData,
        bool sendStartCommand,
        int packetOffset,
        int packetTotal,
        FirmwareUpdateProgress progress,
        CancellationToken ct)
    {
        var name = progress.ComponentName;

        // ── 更新开始命令 ──
        if (sendStartCommand)
        {
            progress.Phase = FirmwareUpdatePhase.StartingUpdate;
            progress.StatusMessage = $"{name}：正在发送更新开始命令...";
            ReportProgress(progress);

            var startCmd = DeviceProtocolService.BuildUpdateStartCommand(deviceCommand);
            var startResponse = await _protocol.SendCommandAsync(deviceKey, startCmd, 3000);

            if (startResponse == null)
            {
                DebugLog?.Invoke($"{name}：未收到更新开始回复，3秒后重试...");
                await Task.Delay(3000, ct);
                startResponse = await _protocol.SendCommandAsync(deviceKey, startCmd, 3000);
            }

            if (startResponse == null)
                return Failure($"{name}未响应更新开始命令");

            var startStatus = DeviceProtocolService.ParseUpdateStartResponse(startResponse, deviceCommand);
            DebugLog?.Invoke($"{name}：更新开始回复状态={startStatus}");

            if (startStatus != 0)
            {
                var errorMsg = startStatus == 3 ? "擦除FLASH失败" : $"未知失败状态: {startStatus}";
                return Failure($"{name}更新开始失败: {errorMsg}");
            }
        }

        // ── 固件数据包 ──
        progress.Phase = FirmwareUpdatePhase.TransferringData;
        progress.CurrentPacket = packetOffset;
        progress.TotalPackets = packetTotal;
        progress.StatusMessage = $"{name}：正在传输固件数据 (0/{packetTotal})...";
        ReportProgress(progress);

        var consecutiveTimeouts = 0;
        var sentPackets = 0;

        for (int dataIndex = 0; dataIndex < firmwareData.Length; dataIndex += MaxFirmwareChunkSize)
        {
            ct.ThrowIfCancellationRequested();

            var chunkSize = Math.Min(MaxFirmwareChunkSize, firmwareData.Length - dataIndex);
            var chunk = new byte[chunkSize];
            Array.Copy(firmwareData, dataIndex, chunk, 0, chunkSize);

            var dataCmd = DeviceProtocolService.BuildFirmwareDataCommand(deviceCommand, dataIndex, chunk);
            var dataResponse = await _protocol.SendCommandAsync(deviceKey, dataCmd, DataPacketTimeoutMs);

            if (dataResponse != null)
            {
                var receivedCount = DeviceProtocolService.ParseFirmwareDataResponse(dataResponse, deviceCommand);
                var expectedReceived = dataIndex + chunkSize;

                if (receivedCount == expectedReceived)
                {
                    consecutiveTimeouts = 0;
                    DebugLog?.Invoke($"{name}：数据包 {sentPackets + 1}/{GetPacketCount(firmwareData.Length)}: 索引={dataIndex}, 设备已收到={receivedCount}");
                }
                else
                {
                    // 迟到应答 / 设备未收到当前包：按超时处理，避免把上一包的回复当成本包成功
                    consecutiveTimeouts++;
                    DebugLog?.Invoke($"{name}：数据包 {sentPackets + 1}/{GetPacketCount(firmwareData.Length)}: 设备已收到={receivedCount}，期望={expectedReceived} (连续异常: {consecutiveTimeouts})");

                    if (consecutiveTimeouts >= MaxConsecutiveTimeouts)
                        return Failure($"{name}连续 {MaxConsecutiveTimeouts} 个数据包应答不匹配，更新已停止");
                }
            }
            else
            {
                consecutiveTimeouts++;
                DebugLog?.Invoke($"{name}：数据包 {sentPackets + 1}/{GetPacketCount(firmwareData.Length)}: 无回复 (连续超时: {consecutiveTimeouts})");

                if (consecutiveTimeouts >= MaxConsecutiveTimeouts)
                    return Failure($"{name}连续 {MaxConsecutiveTimeouts} 个数据包未收到回复，更新已停止");
            }

            sentPackets++;
            progress.CurrentPacket = packetOffset + sentPackets;
            progress.StatusMessage = $"{name}：正在传输固件数据 ({sentPackets}/{GetPacketCount(firmwareData.Length)})...";
            ReportProgress(progress);
        }

        // ── 更新完成命令 ──
        progress.Phase = FirmwareUpdatePhase.CompletingUpdate;
        progress.StatusMessage = $"{name}：正在完成固件更新...";
        ReportProgress(progress);

        var completeCmd = DeviceProtocolService.BuildUpdateCompleteCommand(deviceCommand);
        var completeResponse = await _protocol.SendCommandAsync(deviceKey, completeCmd, CompleteCommandTimeoutMs);

        if (completeResponse == null)
        {
            DebugLog?.Invoke($"{name}：未收到完成回复，5秒后重试...");
            await Task.Delay(5000, ct);
            completeResponse = await _protocol.SendCommandAsync(deviceKey, completeCmd, CompleteCommandTimeoutMs);
        }

        if (completeResponse == null)
            return Failure($"{name}未响应更新完成命令");

        var completeStatus = DeviceProtocolService.ParseUpdateCompleteResponse(completeResponse, deviceCommand);
        DebugLog?.Invoke($"{name}：更新完成回复状态={completeStatus}");

        if (completeStatus != 0)
        {
            var errorMsg = completeStatus switch
            {
                1 => "固件数据长度不对",
                2 => "固件数据校验不对",
                3 => "擦除失败",
                _ => $"未知失败状态: {completeStatus}"
            };
            return Failure($"{name}更新失败: {errorMsg}");
        }

        return null;
    }

    // ════════════════════════════════════════════════════════════════
    // 模式切换等待
    // ════════════════════════════════════════════════════════════════

    private DeviceUpdateWaiter? RegisterUpdateModeWaiter(VidPidPair target)
    {
        var waiter = new DeviceUpdateWaiter(
            target,
            new TaskCompletionSource<UsbDeviceInfo>(
                TaskCreationOptions.RunContinuationsAsynchronously));

        return _deviceWaiters.TryAdd(GetWaiterKey(target), waiter) ? waiter : null;
    }

    private void RemoveWaiter(DeviceUpdateWaiter waiter)
    {
        ((ICollection<KeyValuePair<string, DeviceUpdateWaiter>>)_deviceWaiters)
            .Remove(new KeyValuePair<string, DeviceUpdateWaiter>(
                GetWaiterKey(waiter.Target), waiter));
    }

    private static string GetWaiterKey(VidPidPair target) =>
        $"{target.Vid:X4}:{target.Pid:X4}";

    /// <summary>
    /// 等待设备以更新模式重新枚举连接（面盘 / 踏板 / 基座主控通用）。
    /// waiter 必须在发送切换命令之前注册，避免设备快速重连时漏掉事件。
    /// </summary>
    /// <returns>重连后的设备信息；超时或被取消时返回 null</returns>
    private async Task<UsbDeviceInfo?> WaitForUpdateModeDeviceAsync(
        DeviceUpdateWaiter waiter,
        CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(DeviceReconnectTimeoutMs);

        try
        {
            return await waiter.Completion.Task
                .WaitAsync(timeoutCts.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// 轮询设备信息包，等待基座蓝牙芯片进入 BOOT 更新模式（offset 28 = 0xF0）。
    /// 基座本身不会重新枚举，因此不能使用设备连接事件。
    /// </summary>
    private async Task<bool> WaitForBluetoothUpdateModeAsync(UsbDeviceInfo device, CancellationToken ct)
    {
        var elapsed = Stopwatch.StartNew();

        while (elapsed.ElapsedMilliseconds < DeviceReconnectTimeoutMs)
        {
            ct.ThrowIfCancellationRequested();

            var info = await GetDeviceInfoAsync(device, DeviceType.Base);
            if (info?.IsBluetoothInUpdateMode == true)
                return true;

            await Task.Delay(BluetoothModePollIntervalMs, ct);
        }

        return false;
    }

    // ════════════════════════════════════════════════════════════════
    // 辅助方法
    // ════════════════════════════════════════════════════════════════

    private static FirmwareUpdateResult Failure(string message) =>
        new() { Success = false, ErrorMessage = message };

    private FirmwareUpdateResult ReportCancelled(FirmwareUpdateProgress progress)
    {
        progress.Phase = FirmwareUpdatePhase.Cancelled;
        progress.StatusMessage = "更新已取消";
        ReportProgress(progress);
        return Failure("更新已取消");
    }

    private FirmwareUpdateResult ReportException(FirmwareUpdateProgress progress, Exception ex)
    {
        DebugLog?.Invoke($"更新异常: {ex.Message}");
        progress.Phase = FirmwareUpdatePhase.Failed;
        progress.StatusMessage = $"更新失败: {ex.Message}";
        progress.ErrorMessage = ex.Message;
        ReportProgress(progress);

        return Failure(ex.Message);
    }

    /// <summary>
    /// Get device info from a connected device.
    /// Sends the Get Device Info command and parses the response.
    /// </summary>
    public async Task<DeviceInfoResponse?> GetDeviceInfoAsync(UsbDeviceInfo device, DeviceType deviceType)
    {
        DebugLog?.Invoke($"正在获取设备信息: {device.DeviceKey} (类型={deviceType})");

        var cmd = DeviceProtocolService.BuildGetDeviceInfoCommand(deviceType);
        var response = await _protocol.SendCommandAsync(device.DeviceKey, cmd);

        if (response == null)
        {
            DebugLog?.Invoke($"获取设备信息无响应: {device.DeviceKey}");
            return null;
        }

        return DeviceProtocolService.ParseDeviceInfoResponse(response);
    }

    /// <summary>
    /// Compare two firmware version strings (e.g., "v1.0" vs "1.0").
    /// Returns true if apiVersion is newer than deviceVersion.
    /// </summary>
    public static bool IsNewerVersion(string deviceVersion, string apiVersion)
    {
        if (string.IsNullOrWhiteSpace(apiVersion))
            return false;

        var apiVer = apiVersion.TrimStart('v', 'V');
        var devVer = deviceVersion.TrimStart('v', 'V');

        if (Version.TryParse(apiVer, out var apiV) && Version.TryParse(devVer, out var devV))
        {
            return apiV > devV;
        }

        return string.Compare(apiVer, devVer, StringComparison.OrdinalIgnoreCase) > 0;
    }

    public void CancelUpdate()
    {
        try
        {
            Volatile.Read(ref _currentUpdateCts)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 会话刚好结束，忽略
        }
    }
}
