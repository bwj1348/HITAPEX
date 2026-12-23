using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using HITAPEX.Models.Usb;
using HITAPEX.Services;

namespace HITAPEX.Services.Usb;

/// <summary>
/// 设备协议服务 —— 构建和解析 USB 串口通信协议中的各种命令帧和响应帧。
/// 涵盖设备信息查询（0x81xx）、参数设置/获取（0x21xx）、固件更新（0x80xx）、
/// 面盘转速灯/按键灯配置、踏板校准、预设名称读写等协议。
/// 同时提供命令-响应配对机制，支持异步等待设备应答。
/// </summary>
/// <remarks>
/// 协议参考：docs/乘游直驱方向盘与PC软件usb通信协议 v0.1.md
/// 帧大小：固定 64 字节（FrameSize=64）
/// 命令/响应配对：通过 _pendingCommands 字典保存“设备 Key → (命令帧, TCS)”，
/// 收到响应后先校验命令码/设备类型/索引，匹配才完成等待，避免迟到或主动上报帧误配。
/// 同一设备的命令与预设名读取通过 _deviceCommandLocks 串行化。
/// 多包预设名称：通过 _presetNameCollections 收集多包响应后拼接为完整 UTF-8 字符串。
/// </remarks>
public class DeviceProtocolService
{
    private readonly IUsbSerialManager _manager;
    private readonly ConcurrentDictionary<string, PendingCommandState> _pendingCommands = new();

    /// <summary>收到设备信息帧（0x8101 回复或设备主动上报）时触发</summary>
    public event Action<UsbDeviceInfo, DeviceInfoResponse>? DeviceInfoReceived;

    /// <summary>挂起命令：保存原始命令帧，用于校验响应是否匹配</summary>
    private sealed record PendingCommandState(
        byte[] Command,
        TaskCompletionSource<byte[]?> Completion);

    // 多包预设名称收集状态
    private record class PresetNameCollectionState(
        List<PresetNameResponse> Packets,
        TaskCompletionSource<string?> Tcs,
        CancellationTokenSource Cts);

    private readonly ConcurrentDictionary<string, PresetNameCollectionState> _presetNameCollections = new();

    // 同一设备的命令与预设名读取串行化，避免并发覆盖挂起命令/收集状态
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _deviceCommandLocks = new();

    private const int FrameSize = 64;
    private const int DefaultResponseTimeoutMs = 3000;
    private const int PresetNameMaxBytes = 512;
    private const int PresetNameChunkSize = 56;

    /// <summary>
    /// 初始化设备协议服务。
    /// </summary>
    /// <param name="manager">USB 串口管理器，用于发送命令和接收响应</param>
    public DeviceProtocolService(IUsbSerialManager manager)
    {
        _manager = manager;
        _manager.RawDataReceived += OnRawDataReceived;
    }

    /// <summary>
    /// 原始数据接收回调 —— 优先检查是否属于多包预设名称收集，
    /// 否则匹配 _pendingCommands 中的待处理命令-响应对。
    /// </summary>
    private void OnRawDataReceived(UsbDeviceInfo device, byte[] data)
    {
        // 原始数据日志量极大，调试时取消注释
        // Debug.WriteLine($"[Protocol] 收到数据 [{device.DeviceKey}]: {BitConverter.ToString(data)}");

        // 设备信息帧可能是命令回复，也可能是设备按固定周期主动上报，统一解析并通知订阅方
        if (data.Length >= 9 && data[0] == 0xC1 && data[1] == 0x01 && data[2] == 0x81)
        {
            var deviceInfo = ParseDeviceInfoResponse(data);
            if (deviceInfo != null)
                DeviceInfoReceived?.Invoke(device, deviceInfo);
        }

        // 优先处理多包预设名称收集
        if (_presetNameCollections.TryGetValue(device.DeviceKey, out var collection))
        {
            var namePacket = ParsePresetNameResponse(data);
            if (namePacket != null)
            {
                bool isComplete;
                List<PresetNameResponse> capturedPackets;
                lock (collection.Packets)
                {
                    // 首个包直接加入，后续包需校验 DeviceType 一致
                    if (collection.Packets.Count > 0 && namePacket.DeviceType != collection.Packets[0].DeviceType)
                        return;

                    collection.Packets.Add(namePacket);

                    // 在锁内完成完整性检查，避免 TOCTOU 竞态
                    var totalLen = collection.Packets[0].TotalLength;
                    var expectedPackets = Math.Max(1, (totalLen + PresetNameChunkSize - 1) / PresetNameChunkSize);
                    isComplete = collection.Packets.Count >= expectedPackets;
                    capturedPackets = isComplete ? new List<PresetNameResponse>(collection.Packets) : null!;
                }

                if (isComplete)
                {
                    if (_presetNameCollections.TryRemove(device.DeviceKey, out _))
                    {
                        var name = PresetNameResponse.DecodeNameFromPackets(capturedPackets);
                        collection.Tcs.TrySetResult(name);
                        collection.Cts.Cancel();
                    }
                }
                return;
            }
        }

        if (_pendingCommands.TryGetValue(device.DeviceKey, out var pending))
        {
            if (!pending.Completion.Task.IsCompleted)
            {
                if (IsExpectedResponse(pending.Command, data))
                {
                    pending.Completion.TrySetResult(data);
                }
                else
                {
                    Debug.WriteLine(
                        $"[Protocol] 忽略不匹配响应 [{device.DeviceKey}]: " +
                        $"期望 cmd={pending.Command[1]:X2}{pending.Command[2]:X2}, " +
                        $"实际={Convert.ToHexString(data.AsSpan(0, Math.Min(4, data.Length)))}");
                }
            }
        }
    }

    /// <summary>
    /// 构建获取设备信息命令帧（64 字节）。
    /// 协议格式：[0x81, 0x01, 0x81, 设备类型, 0x00...]
    /// </summary>
    public static byte[] BuildGetDeviceInfoCommand(DeviceType deviceType)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;          // 获取命令
        frame[1] = 0x01;          // 0x8101 小端低字节
        frame[2] = 0x81;          // 0x8101 小端高字节
        frame[3] = (byte)deviceType;
        return frame;
    }

    /// <summary>
    /// 解析设备信息响应。
    /// 预期格式：[0xC1, 0x01, 0x81, 设备类型, USB 速度, 固件版本低/高字节, Boot 版本低/高字节, ...]
    /// 设备类型为基座时，额外解析面盘/踏板连接状态与固件版本等扩展字段。
    /// </summary>
    public static DeviceInfoResponse? ParseDeviceInfoResponse(byte[] data)
    {
        if (data == null || data.Length < 9)
            return null;

        if (data[0] != 0xC1 || data[1] != 0x01 || data[2] != 0x81)
            return null;

        var response = new DeviceInfoResponse
        {
            DeviceType = (DeviceType)data[3],
            UsbSpeed = data[4],
            NormalFirmwareVersion = data[5] | (data[6] << 8),
            BootFirmwareVersion = data[7] | (data[8] << 8)
        };

        // 解析基座特有字段（面盘/踏板连接状态及固件版本）
        if (response.DeviceType == DeviceType.Base && data.Length >= 19)
        {
            response.WheelConnectionStatus = data[9];
            response.WheelNormalFwVersion = data[10] | (data[11] << 8);
            response.WheelBootFwVersion = data[12] | (data[13] << 8);
            response.PedalConnectionStatus = data[14];
            response.PedalNormalFwVersion = data[15] | (data[16] << 8);
            response.PedalBootFwVersion = data[17] | (data[18] << 8);
        }

        // 基座蓝牙芯片信息（偏移 24-28）
        if (response.DeviceType == DeviceType.Base && data.Length >= 29)
        {
            response.BluetoothNormalFwVersion = data[24] | (data[25] << 8);
            response.BluetoothBootFwVersion = data[26] | (data[27] << 8);
            response.BluetoothMode = data[28];
        }

        // 基座温度（偏移 29，-128~127℃）；无论设备类型字节如何，只要帧足够长就解析，
        // 由上层按设备 VID/PID 判断是否为基座
        if (data.Length > 29)
            response.BaseTemperature = (sbyte)data[29];

        // 踏板个数（偏移 30，所有设备类型通用）
        if (data.Length > 30)
            response.PedalCount = data[30];

        Debug.WriteLine($"[Protocol] 解析设备信息: {response}");
        return response;
    }

    /// <summary>
    /// 构建模式切换命令帧。
    /// 协议格式：[切换命令低字节, 切换命令高字节, 子命令低字节, 子命令高字节, 0x00...]
    /// switchCommand：面盘 0xF3F3 / 踏板 0xF4F4 / 基座蓝牙 0xF2F2 / 基座主控 0xF0F0，子命令固定 0x2026。
    /// </summary>
    public static byte[] BuildSwitchModeCommand(int switchCommand, int subCommand = 0x2026)
    {
        var frame = new byte[FrameSize];
        frame[0] = (byte)(switchCommand & 0xFF);
        frame[1] = (byte)((switchCommand >> 8) & 0xFF);
        frame[2] = (byte)(subCommand & 0xFF);
        frame[3] = (byte)((subCommand >> 8) & 0xFF);
        return frame;
    }

    /// <summary>
    /// 构建固件更新开始命令帧。
    /// 协议格式：[0x80, 0x01, 设备命令低字节, 设备命令高字节, 0x00...]（0x0180 + 设备命令小端）
    /// </summary>
    public static byte[] BuildUpdateStartCommand(int deviceCommand)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x80;
        frame[1] = 0x01;          // 0x0180 小端
        frame[2] = (byte)(deviceCommand & 0xFF);
        frame[3] = (byte)((deviceCommand >> 8) & 0xFF);
        return frame;
    }

    /// <summary>
    /// 构建固件数据包命令帧。
    /// 协议格式：[0x80, 0x00, 设备命令低字节, 设备命令高字节, 数据索引(4B 小端), 数据长度(2B 小端), 数据...]
    /// </summary>
    public static byte[] BuildFirmwareDataCommand(int deviceCommand, int dataIndex, byte[] firmwareChunk)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x80;
        frame[1] = 0x00;          // 0x0080 小端
        frame[2] = (byte)(deviceCommand & 0xFF);
        frame[3] = (byte)((deviceCommand >> 8) & 0xFF);
        // 数据索引：偏移 4，4 字节小端
        frame[4] = (byte)(dataIndex & 0xFF);
        frame[5] = (byte)((dataIndex >> 8) & 0xFF);
        frame[6] = (byte)((dataIndex >> 16) & 0xFF);
        frame[7] = (byte)((dataIndex >> 24) & 0xFF);
        // 数据长度：偏移 8，2 字节小端
        var len = (ushort)firmwareChunk.Length;
        frame[8] = (byte)(len & 0xFF);
        frame[9] = (byte)((len >> 8) & 0xFF);
        // 固件数据从偏移 10 开始
        Array.Copy(firmwareChunk, 0, frame, 10, firmwareChunk.Length);
        return frame;
    }

    /// <summary>
    /// 构建固件更新完成命令帧。
    /// 协议格式：[0x80, 0x03, 设备命令低字节, 设备命令高字节, 0x00...]（0x0380 + 设备命令小端）
    /// </summary>
    public static byte[] BuildUpdateCompleteCommand(int deviceCommand)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x80;
        frame[1] = 0x03;          // 0x0380 小端
        frame[2] = (byte)(deviceCommand & 0xFF);
        frame[3] = (byte)((deviceCommand >> 8) & 0xFF);
        return frame;
    }

    /// <summary>
    /// 解析更新开始响应。
    /// 预期格式：[0xC0, 0x01, 设备命令低字节, 设备命令高字节, 状态, ...]
    /// 返回状态字节；帧无效时返回 -1。
    /// </summary>
    public static int ParseUpdateStartResponse(byte[] data, int expectedDeviceCommand)
    {
        if (data == null || data.Length < 5)
            return -1;

        if (data[0] != 0xC0 || data[1] != 0x01)
            return -1;

        var devCmd = data[2] | (data[3] << 8);
        if (devCmd != expectedDeviceCommand)
            return -1;

        return data[4];
    }

    /// <summary>
    /// 解析固件数据响应。
    /// 预期格式：[0xC0, 0x00, 设备命令低字节, 设备命令高字节, 已接收字节数(4B 小端), ...]
    /// 返回已接收字节数；帧无效时返回 -1。
    /// </summary>
    public static int ParseFirmwareDataResponse(byte[] data, int expectedDeviceCommand)
    {
        if (data == null || data.Length < 8)
            return -1;

        if (data[0] != 0xC0 || data[1] != 0x00)
            return -1;

        var devCmd = data[2] | (data[3] << 8);
        if (devCmd != expectedDeviceCommand)
            return -1;

        return data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24);
    }

    /// <summary>
    /// 解析更新完成响应。
    /// 预期格式：[0xC0, 0x03, 设备命令低字节, 设备命令高字节, 状态, ...]
    /// 返回状态字节；帧无效时返回 -1。
    /// </summary>
    public static int ParseUpdateCompleteResponse(byte[] data, int expectedDeviceCommand)
    {
        if (data == null || data.Length < 5)
            return -1;

        if (data[0] != 0xC0 || data[1] != 0x03)
            return -1;

        var devCmd = data[2] | (data[3] << 8);
        if (devCmd != expectedDeviceCommand)
            return -1;

        return data[4];
    }

    /// <summary>
    /// 发送命令并等待匹配的响应。
    /// 同一设备的命令串行执行；排队与响应共享 timeoutMs 时间预算。
    /// 返回原始响应字节；超时返回 null。
    /// </summary>
    public async Task<byte[]?> SendCommandAsync(string deviceKey, byte[] command, int timeoutMs = DefaultResponseTimeoutMs)
    {
        if (timeoutMs <= 0)
            timeoutMs = DefaultResponseTimeoutMs;

        var gate = _deviceCommandLocks.GetOrAdd(deviceKey, _ => new SemaphoreSlim(1, 1));
        var stopwatch = Stopwatch.StartNew();

        // 同设备前一条命令未完成时排队；排队时间计入总超时
        if (!await gate.WaitAsync(timeoutMs).ConfigureAwait(false))
        {
            Debug.WriteLine($"[Protocol] 等待设备命令队列超时 [{deviceKey}] ({timeoutMs}ms)");
            return null;
        }

        try
        {
            var remainingMs = timeoutMs - (int)stopwatch.ElapsedMilliseconds;
            if (remainingMs <= 0)
            {
                Debug.WriteLine($"[Protocol] 命令排队后剩余超时不足 [{deviceKey}]");
                return null;
            }

            var tcs = new TaskCompletionSource<byte[]?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = new PendingCommandState((byte[])command.Clone(), tcs);
            _pendingCommands[deviceKey] = pending;

            try
            {
                Debug.WriteLine($"[Protocol] 发送命令 [{deviceKey}]: {BitConverter.ToString(command.Take(16).ToArray())}...");

                var ok = _manager.SendToDevice(deviceKey, command);
                if (!ok)
                {
                    Debug.WriteLine($"[Protocol] 发送失败 [{deviceKey}]");
                    return null;
                }

                var timeoutTask = Task.Delay(remainingMs);
                var completedTask = await Task.WhenAny(tcs.Task, timeoutTask).ConfigureAwait(false);

                if (completedTask == timeoutTask)
                {
                    Debug.WriteLine($"[Protocol] 响应超时 [{deviceKey}] ({remainingMs}ms)");
                    return null;
                }

                return await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                // 只移除自己注册的挂起命令，避免误删后续命令
                if (_pendingCommands.TryGetValue(deviceKey, out var current) &&
                    ReferenceEquals(current, pending))
                {
                    _pendingCommands.TryRemove(deviceKey, out _);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 判断收到的帧是否对应当前挂起命令。
    /// 普通命令响应：[0xC1, 命令低字节, 命令高字节, ...]；
    /// 固件命令响应：[0xC0, 子命令, 设备命令低字节, 设备命令高字节, ...]。
    /// </summary>
    private static bool IsExpectedResponse(byte[] command, byte[] response)
    {
        if (command.Length < 4 || response.Length != FrameSize)
            return false;

        // 固件更新命令 0x80xx
        if (command[0] == 0x80)
        {
            return response[0] == 0xC0
                && response[1] == command[1]
                && response[2] == command[2]
                && response[3] == command[3];
        }

        // 普通获取命令 0x81xx
        if (command[0] == 0x81)
        {
            if (response[0] != 0xC1
                || response[1] != command[1]
                || response[2] != command[2])
                return false;

            // 0x8101 设备信息：第 4 字节为设备类型
            if (command[1] == 0x01 && command[2] == 0x81)
                return response[3] == command[3];

            // 0x2107 单按键灯：第 4 字节为按键索引
            if (command[1] == 0x07 && command[2] == 0x21)
                return response[3] == command[3];

            return true;
        }

        // 设置命令 0x21xx（当前 SendCommandAsync 未使用，预留）
        if (command[0] == 0x21)
        {
            return response[0] is 0xC0 or 0xC1
                && response[1] == command[1]
                && response[2] == command[2];
        }

        return false;
    }

    /// <summary>
    /// 构建设置踏板参数命令帧（64 字节）。
    /// 协议 0x2110：[0x21, 0x10, 0x21, 离合方向, 离合曲线4点(每点Y,X，共8B), 离合前/后死区,
    ///               刹车方向, 刹车曲线4点(8B), 刹车前/后死区,
    ///               油门方向, 油门曲线4点(8B), 油门前/后死区, 保留...]
    /// </summary>
    public static byte[] BuildSetPedalParametersCommand(
        byte clutchDir, byte[] clutchPoints, byte clutchDeadZoneFront, byte clutchDeadZoneRear,
        byte brakeDir, byte[] brakePoints, byte brakeDeadZoneFront, byte brakeDeadZoneRear,
        byte throttleDir, byte[] throttlePoints, byte throttleDeadZoneFront, byte throttleDeadZoneRear)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0x10;          // 0x2110 小端低字节
        frame[2] = 0x21;          // 0x2110 小端高字节
        frame[3] = clutchDir;
        // 离合曲线：4 个点，每点先 Y 后 X（偏移 4-11）
        for (int i = 0; i < 8 && i < clutchPoints.Length; i++)
            frame[4 + i] = clutchPoints[i];
        frame[12] = clutchDeadZoneFront;
        frame[13] = clutchDeadZoneRear;
        frame[14] = brakeDir;
        // 刹车曲线：4 个点，每点先 Y 后 X（偏移 15-22）
        for (int i = 0; i < 8 && i < brakePoints.Length; i++)
            frame[15 + i] = brakePoints[i];
        frame[23] = brakeDeadZoneFront;
        frame[24] = brakeDeadZoneRear;
        frame[25] = throttleDir;
        // 油门曲线：4 个点，每点先 Y 后 X（偏移 26-33）
        for (int i = 0; i < 8 && i < throttlePoints.Length; i++)
            frame[26 + i] = throttlePoints[i];
        frame[34] = throttleDeadZoneFront;
        frame[35] = throttleDeadZoneRear;
        return frame;
    }

    /// <summary>
    /// 构建设置基座参数命令帧（64 字节）。
    /// 协议 0x2101：[0x21, 0x01, 0x21, 最大转向角(2B 小端), 硬锁限位角(2B 小端), 限位力度,
    ///               机械阻尼, 机械摩擦, 机械惯量, 机械回中, 最大扭矩, 力反馈增益,
    ///               路感细节增益, 力反馈平滑度, 扭矩变化率, 回盘速度,
    ///               游戏阻尼, 游戏摩擦, 游戏惯量, 游戏回中, 换挡震动,
    ///               力反馈反向, 睡眠灯光时间, 待机灯效, 灯效速度,
    ///               基座蓝牙, 风扇转速, 扭矩模式, 保留...]
    /// </summary>
    public static byte[] BuildSetBaseParametersCommand(
        ushort maxSteeringAngle, ushort hardLockAngle, byte limitStrength,
        byte mechDamping, byte mechFriction, byte mechInertia, byte mechCentering,
        byte maxTorque, byte ffbGain, byte roadDetailGain,
        byte ffbSmoothing, byte torqueChangeRate, byte wheelReturnSpeed,
        byte gameDamping, byte gameFriction, byte gameInertia, byte gameCentering,
        byte gearShiftVibration, byte forceReverse,
        byte sleepLightTime, byte standbyLightEffect, byte lightEffectSpeed,
        byte baseBluetooth, byte fanSpeed, byte torqueMode)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0x01;          // 0x2101 小端低字节
        frame[2] = 0x21;          // 0x2101 小端高字节
        frame[3] = (byte)(maxSteeringAngle & 0xFF);
        frame[4] = (byte)((maxSteeringAngle >> 8) & 0xFF);
        frame[5] = (byte)(hardLockAngle & 0xFF);
        frame[6] = (byte)((hardLockAngle >> 8) & 0xFF);
        frame[7] = limitStrength;
        frame[8] = mechDamping;
        frame[9] = mechFriction;
        frame[10] = mechInertia;
        frame[11] = mechCentering;
        frame[12] = maxTorque;
        frame[13] = ffbGain;
        frame[14] = roadDetailGain;
        frame[15] = ffbSmoothing;
        frame[16] = torqueChangeRate;
        frame[17] = wheelReturnSpeed;
        frame[18] = gameDamping;
        frame[19] = gameFriction;
        frame[20] = gameInertia;
        frame[21] = gameCentering;
        frame[22] = gearShiftVibration;
        frame[23] = forceReverse;
        frame[24] = sleepLightTime;
        frame[25] = standbyLightEffect;
        frame[26] = lightEffectSpeed;
        frame[27] = baseBluetooth;
        frame[28] = fanSpeed;
        frame[29] = torqueMode;
        return frame;
    }

    /// <summary>
    /// 构建获取基座参数命令帧（64 字节）。
    /// 协议格式：[0x81, 0x01, 0x21, 0x00...]
    /// </summary>
    public static byte[] BuildGetBaseParametersCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;          // 获取命令
        frame[1] = 0x01;          // 0x2101 小端低字节
        frame[2] = 0x21;          // 0x2101 小端高字节
        return frame;
    }

    /// <summary>
    /// 解析基座参数响应（0x2101）。
    /// 预期格式：[0xC1, 0x01, 0x21, 最大转向角(2B), 硬锁限位角(2B), 限位力度,
    ///            机械阻尼, 机械摩擦, 机械惯量, 机械回中, 最大扭矩, 力反馈增益,
    ///            路感细节增益, 力反馈平滑度, 扭矩变化率, 回盘速度,
    ///            游戏阻尼, 游戏摩擦, 游戏惯量, 游戏回中, 换挡震动,
    ///            力反馈反向, 睡眠灯光时间, 待机灯效, 灯效速度,
    ///            基座蓝牙, 风扇转速, 扭矩模式, ...]
    /// </summary>
    public static BaseParametersResponse? ParseBaseParametersResponse(byte[] data)
    {
        if (data == null || data.Length < 30)
            return null;

        if (data[0] != 0xC1 || data[1] != 0x01 || data[2] != 0x21)
            return null;

        return new BaseParametersResponse
        {
            MaxSteeringAngle = (ushort)(data[3] | (data[4] << 8)),
            HardLockAngle = (ushort)(data[5] | (data[6] << 8)),
            LimitStrength = data[7],
            MechDamping = data[8],
            MechFriction = data[9],
            MechInertia = data[10],
            MechCentering = data[11],
            MaxTorque = data[12],
            FfbGain = data[13],
            RoadDetailGain = data[14],
            FfbSmoothing = data[15],
            TorqueChangeRate = data[16],
            WheelReturnSpeed = data[17],
            GameDamping = data[18],
            GameFriction = data[19],
            GameInertia = data[20],
            GameCentering = data[21],
            GearShiftVibration = data[22],
            ForceReverse = data[23],
            SleepLightTime = data[24],
            StandbyLightEffect = data[25],
            LightEffectSpeed = data[26],
            BaseBluetooth = data[27],
            FanSpeed = data[28],
            TorqueMode = data[29],
        };
    }

    /// <summary>
    /// 构建获取踏板参数命令帧（64 字节）。
    /// 协议格式：[0x81, 0x10, 0x21, 0x00...]
    /// </summary>
    public static byte[] BuildGetPedalParametersCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;          // 获取命令
        frame[1] = 0x10;          // 0x2110 小端低字节
        frame[2] = 0x21;          // 0x2110 小端高字节
        return frame;
    }

    public const byte CalibrationStart = 1;
    public const byte CalibrationComplete = 2;

    // 0x21E0 命令的拨片编号
    public const byte PaddleCalibrationLeftShift = 0;
    public const byte PaddleCalibrationRightShift = 1;
    public const byte PaddleCalibrationClutch = 2;

    /// <summary>
    /// 构建踏板校准命令帧（64 字节）。
    /// 协议 0x21E1：[0x21, 0xE1, 0x21, 离合, 刹车, 油门, 0...]
    /// 各轴字节：1=开始校准，2=完成校准，0=无操作。
    /// </summary>
    public static byte[] BuildPedalCalibrationCommand(byte clutch, byte brake, byte throttle)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0xE1;          // 0x21E1 小端低字节
        frame[2] = 0x21;          // 0x21E1 小端高字节
        frame[3] = clutch;
        frame[4] = brake;
        frame[5] = throttle;
        return frame;
    }

    /// <summary>
    /// 构建面盘拨片校准命令帧（64 字节）。
    /// 协议 0x21E0：[0x21, 0xE0, 0x21, 拨片, 动作, 0...]
    /// 拨片：0=左上拨片，1=右上拨片，2=离合拨片；动作：1=开始，2=完成。
    /// </summary>
    public static byte[] BuildWheelPaddleCalibrationCommand(byte paddle, byte action)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0xE0;          // 0x21E0 小端低字节
        frame[2] = 0x21;          // 0x21E0 小端高字节
        frame[3] = paddle;
        frame[4] = action;
        return frame;
    }

    /// <summary>
    /// 构建设置基座转向轴中点命令帧（64 字节）。
    /// 协议 0x21EE：[0x21, 0xEE, 0x21, 0x01, 0x00...]
    /// 第 4 字节 0x01 表示把当前转向轴位置设置为中点。
    /// </summary>
    public static byte[] BuildSetBaseCenterCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0xEE;          // 0x21EE 小端低字节
        frame[2] = 0x21;          // 0x21EE 小端高字节
        frame[3] = 0x01;          // 设置当前转向轴位置为中点
        return frame;
    }

    /// <summary>
    /// 构建设置基座力反馈线性参数命令帧（64 字节）。
    /// 协议 0x2111：[0x21, 0x11, 0x21, 第1点Y, 第1点X, ... 第5点Y, 第5点X, 0...]
    /// </summary>
    public static byte[] BuildSetBaseFfbCurveCommand(byte[] xs, byte[] ys)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0x11;          // 0x2111 小端低字节
        frame[2] = 0x21;          // 0x2111 小端高字节
        for (int i = 0; i < 5; i++)
        {
            frame[3 + i * 2] = i < ys.Length ? ys[i] : (byte)0;
            frame[4 + i * 2] = i < xs.Length ? xs[i] : (byte)0;
        }
        return frame;
    }

    /// <summary>
    /// 构建获取基座力反馈线性参数命令帧（64 字节）。
    /// 协议格式：[0x81, 0x11, 0x21, 0x00...]
    /// </summary>
    public static byte[] BuildGetBaseFfbCurveCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;          // 获取命令
        frame[1] = 0x11;          // 0x2111 小端低字节
        frame[2] = 0x21;          // 0x2111 小端高字节
        return frame;
    }

    /// <summary>
    /// 解析基座力反馈线性参数响应（0x2111）。
    /// 预期格式：[0xC1, 0x11, 0x21, 第1点Y, 第1点X, ... 第5点Y, 第5点X, ...]
    /// </summary>
    public static BaseFfbCurveResponse? ParseBaseFfbCurveResponse(byte[] data)
    {
        if (data == null || data.Length < 13)
            return null;

        if (data[0] != 0xC1 || data[1] != 0x11 || data[2] != 0x21)
            return null;

        var response = new BaseFfbCurveResponse();
        for (int i = 0; i < 5; i++)
        {
            response.Ys[i] = data[3 + i * 2];
            response.Xs[i] = data[4 + i * 2];
        }
        return response;
    }

    /// <summary>
    /// 解析踏板参数响应。
    /// 预期格式：[0xC1, 0x10, 0x21, 离合方向, 离合曲线4点(8B), 离合前/后死区,
    ///            刹车方向, 刹车曲线4点(8B), 刹车前/后死区,
    ///            油门方向, 油门曲线4点(8B), 油门前/后死区, ...]
    /// </summary>
    public static PedalParametersResponse? ParsePedalParametersResponse(byte[] data)
    {
        if (data == null || data.Length < 36)
            return null;

        if (data[0] != 0xC1 || data[1] != 0x10 || data[2] != 0x21)
            return null;

        return new PedalParametersResponse
        {
            ClutchDirection = data[3],
            ClutchPoint1Y = data[4], ClutchPoint1X = data[5],
            ClutchPoint2Y = data[6], ClutchPoint2X = data[7],
            ClutchPoint3Y = data[8], ClutchPoint3X = data[9],
            ClutchPoint4Y = data[10], ClutchPoint4X = data[11],
            ClutchDeadZoneFront = data[12],
            ClutchDeadZoneRear = data[13],
            BrakeDirection = data[14],
            BrakePoint1Y = data[15], BrakePoint1X = data[16],
            BrakePoint2Y = data[17], BrakePoint2X = data[18],
            BrakePoint3Y = data[19], BrakePoint3X = data[20],
            BrakePoint4Y = data[21], BrakePoint4X = data[22],
            BrakeDeadZoneFront = data[23],
            BrakeDeadZoneRear = data[24],
            ThrottleDirection = data[25],
            ThrottlePoint1Y = data[26], ThrottlePoint1X = data[27],
            ThrottlePoint2Y = data[28], ThrottlePoint2X = data[29],
            ThrottlePoint3Y = data[30], ThrottlePoint3X = data[31],
            ThrottlePoint4Y = data[32], ThrottlePoint4X = data[33],
            ThrottleDeadZoneFront = data[34],
            ThrottleDeadZoneRear = data[35],
        };
    }

    /// <summary>
    /// 清除指定设备键的挂起命令。
    /// </summary>
    public void ClearPendingCommand(string deviceKey)
    {
        if (_pendingCommands.TryRemove(deviceKey, out var pending))
        {
            pending.Completion.TrySetCanceled();
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘转速灯基础模式协议 (0x2103)
    // ════════════════════════════════════════════════════════════════

    /// <summary>预定义的UI颜色索引到RGB的映射表</summary>
    public static readonly byte[][] ColorIndexToRgb =
    {
        new byte[] { 0xC6, 0x0E, 0x0E }, // 0: 红
        new byte[] { 0xFF, 0x6A, 0x00 }, // 1: 橙
        new byte[] { 0xFF, 0xC8, 0x00 }, // 2: 黄
        new byte[] { 0x16, 0xC6, 0x42 }, // 3: 绿
        new byte[] { 0x28, 0xF9, 0xDD }, // 4: 青
        new byte[] { 0x28, 0x40, 0xF9 }, // 5: 蓝
        new byte[] { 0xC1, 0x28, 0xF9 }, // 6: 紫
        new byte[] { 0xEE, 0xEE, 0xEE }, // 7: 白
        new byte[] { 0x00, 0x00, 0x00 }, // 8: 无(灭)
    };

    /// <summary>将RGB字节反查为UI颜色索引，未匹配时返回0（红）</summary>
    public static int RgbToColorIndex(byte r, byte g, byte b)
    {
        for (int i = 0; i < ColorIndexToRgb.Length; i++)
        {
            if (ColorIndexToRgb[i][0] == r && ColorIndexToRgb[i][1] == g && ColorIndexToRgb[i][2] == b)
                return i;
        }
        // 非精确匹配时返回最接近的索引
        if (r == 0 && g == 0 && b == 0) return 8;
        return 0;
    }

    /// <summary>
    /// 构建设置面盘转速灯基础模式命令（0x2103）。
    /// 协议格式：[0x21, 0x03, 0x21, 基础模式, 显示速度, 第1个灯RGB(3B), ... 第12个灯RGB(3B), 保留...]
    /// </summary>
    public static byte[] BuildSetWheelRpmBaseModeCommand(byte baseMode, byte baseSpeed, byte[][] ledColors)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x03;
        frame[2] = 0x21;
        frame[3] = baseMode;
        frame[4] = baseSpeed;
        for (int i = 0; i < 12 && i < ledColors.Length; i++)
        {
            var color = ledColors[i];
            if (color != null && color.Length >= 3)
            {
                frame[5 + i * 3] = color[0];
                frame[6 + i * 3] = color[1];
                frame[7 + i * 3] = color[2];
            }
        }
        return frame;
    }

    /// <summary>构建获取面盘转速灯基础模式命令（0x2103）。</summary>
    public static byte[] BuildGetWheelRpmBaseModeCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x03;
        frame[2] = 0x21;
        return frame;
    }

    /// <summary>解析面盘转速灯基础模式响应（0x2103）。</summary>
    public static WheelRpmBaseModeResponse? ParseWheelRpmBaseModeResponse(byte[] data)
    {
        if (data == null || data.Length < 41)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x03 || data[2] != 0x21)
            return null;

        var response = new WheelRpmBaseModeResponse
        {
            BaseMode = data[3],
            BaseSpeed = data[4]
        };
        for (int i = 0; i < 12; i++)
        {
            response.LedColors[i][0] = data[5 + i * 3];
            response.LedColors[i][1] = data[6 + i * 3];
            response.LedColors[i][2] = data[7 + i * 3];
        }
        return response;
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘转速灯转速指示协议 (0x2104)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建设置面盘转速灯转速指示命令（0x2104）。
    /// 协议格式：[0x21, 0x04, 0x21, 触发模式, 第1个灯触发值(2B), 第1个灯RGB(3B), ... 第12个灯触发值(2B), 第12个灯RGB(3B)]
    /// </summary>
    public static byte[] BuildSetWheelRpmIndicatorCommand(byte triggerMode, ushort[] triggerValues, byte[][] ledColors)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x04;
        frame[2] = 0x21;
        frame[3] = triggerMode;
        for (int i = 0; i < 12; i++)
        {
            var offset = 4 + i * 5;
            var val = i < triggerValues.Length ? triggerValues[i] : (ushort)0;
            frame[offset] = (byte)(val & 0xFF);
            frame[offset + 1] = (byte)((val >> 8) & 0xFF);
            if (i < ledColors.Length && ledColors[i] != null && ledColors[i].Length >= 3)
            {
                frame[offset + 2] = ledColors[i][0];
                frame[offset + 3] = ledColors[i][1];
                frame[offset + 4] = ledColors[i][2];
            }
        }
        return frame;
    }

    /// <summary>构建获取面盘转速灯转速指示命令（0x2104）。</summary>
    public static byte[] BuildGetWheelRpmIndicatorCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x04;
        frame[2] = 0x21;
        return frame;
    }

    /// <summary>解析面盘转速灯转速指示响应（0x2104）。</summary>
    public static WheelRpmIndicatorResponse? ParseWheelRpmIndicatorResponse(byte[] data)
    {
        if (data == null || data.Length < 64)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x04 || data[2] != 0x21)
            return null;

        var response = new WheelRpmIndicatorResponse
        {
            TriggerMode = data[3]
        };
        for (int i = 0; i < 12; i++)
        {
            var offset = 4 + i * 5;
            response.TriggerValues[i] = (ushort)(data[offset] | (data[offset + 1] << 8));
            response.LedColors[i][0] = data[offset + 2];
            response.LedColors[i][1] = data[offset + 3];
            response.LedColors[i][2] = data[offset + 4];
        }
        return response;
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘转速灯模式等属性协议 (0x2105)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建设置面盘转速灯模式等属性命令（0x2105）。
    /// 协议格式：[0x21, 0x05, 0x21, 亮度, 遥测关闭, 灯光模式, 爆闪模式, 爆闪速度, 爆闪颜色RGB(3B), 爆闪触发值, 保留...]
    /// </summary>
    public static byte[] BuildSetWheelRpmModeCommand(byte brightness, byte telemetryOff, byte lightMode,
        byte strobeMode, byte strobeSpeed, byte strobeColorR, byte strobeColorG, byte strobeColorB, byte strobeTriggerValue)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x05;
        frame[2] = 0x21;
        frame[3] = brightness;
        frame[4] = telemetryOff;
        frame[5] = lightMode;
        frame[6] = strobeMode;
        frame[7] = strobeSpeed;
        frame[8] = strobeColorR;
        frame[9] = strobeColorG;
        frame[10] = strobeColorB;
        frame[11] = strobeTriggerValue;
        return frame;
    }

    /// <summary>构建获取面盘转速灯模式等属性命令（0x2105）。</summary>
    public static byte[] BuildGetWheelRpmModeCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x05;
        frame[2] = 0x21;
        return frame;
    }

    /// <summary>解析面盘转速灯模式等属性响应（0x2105）。</summary>
    public static WheelRpmModeResponse? ParseWheelRpmModeResponse(byte[] data)
    {
        if (data == null || data.Length < 12)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x05 || data[2] != 0x21)
            return null;

        return new WheelRpmModeResponse
        {
            Brightness = data[3],
            TelemetryOff = data[4],
            LightMode = data[5],
            StrobeMode = data[6],
            StrobeSpeed = data[7],
            StrobeColorR = data[8],
            StrobeColorG = data[9],
            StrobeColorB = data[10],
            StrobeTriggerValue = data[11]
        };
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘按键灯全局属性协议 (0x2106)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建设置面盘按键灯全局属性命令（0x2106）。
    /// 协议格式：[0x21, 0x06, 0x21, 按键灯模式, 亮度, 统一颜色RGB(3B), 保留...]
    /// </summary>
    public static byte[] BuildSetWheelButtonLightGlobalCommand(byte ledMode, byte brightness,
        byte colorR, byte colorG, byte colorB)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x06;
        frame[2] = 0x21;
        frame[3] = ledMode;
        frame[4] = brightness;
        frame[5] = colorR;
        frame[6] = colorG;
        frame[7] = colorB;
        return frame;
    }

    /// <summary>构建获取面盘按键灯全局属性命令（0x2106）。</summary>
    public static byte[] BuildGetWheelButtonLightGlobalCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x06;
        frame[2] = 0x21;
        return frame;
    }

    /// <summary>解析面盘按键灯全局属性响应（0x2106）。</summary>
    public static WheelButtonLightGlobalResponse? ParseWheelButtonLightGlobalResponse(byte[] data)
    {
        if (data == null || data.Length < 8)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x06 || data[2] != 0x21)
            return null;

        return new WheelButtonLightGlobalResponse
        {
            LedMode = data[3],
            Brightness = data[4],
            ColorR = data[5],
            ColorG = data[6],
            ColorB = data[7]
        };
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘按键灯单独效果协议 (0x2107)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建设置面盘按键灯单独效果命令（0x2107），每个按键灯可独立设置。
    /// 协议格式：[0x21, 0x07, 0x21, 按键索引, 颜色RGB(3B), 遥测功能, 闪烁速度, 遥测颜色RGB(3B), 保留...]
    /// </summary>
    public static byte[] BuildSetWheelButtonLightCommand(byte ledIndex,
        byte colorR, byte colorG, byte colorB, byte telemetryFunc, byte flashSpeed,
        byte telemetryColorR, byte telemetryColorG, byte telemetryColorB)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x07;
        frame[2] = 0x21;
        frame[3] = ledIndex;
        frame[4] = colorR;
        frame[5] = colorG;
        frame[6] = colorB;
        frame[7] = telemetryFunc;
        frame[8] = flashSpeed;
        frame[9] = telemetryColorR;
        frame[10] = telemetryColorG;
        frame[11] = telemetryColorB;
        return frame;
    }

    /// <summary>构建获取单个按键灯命令（0x2107），需指定按键索引。</summary>
    public static byte[] BuildGetWheelButtonLightCommand(byte ledIndex)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x07;
        frame[2] = 0x21;
        frame[3] = ledIndex;
        return frame;
    }

    /// <summary>解析面盘按键灯单独效果响应（0x2107）。</summary>
    public static WheelButtonLightResponse? ParseWheelButtonLightResponse(byte[] data)
    {
        if (data == null || data.Length < 12)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x07 || data[2] != 0x21)
            return null;

        return new WheelButtonLightResponse
        {
            LedIndex = data[3],
            ColorR = data[4],
            ColorG = data[5],
            ColorB = data[6],
            TelemetryFunc = data[7],
            FlashSpeed = data[8],
            TelemetryColorR = data[9],
            TelemetryColorG = data[10],
            TelemetryColorB = data[11]
        };
    }

    // ════════════════════════════════════════════════════════════════
    //  面盘睡眠和拨片协议 (0x2108)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建设置面盘睡眠和拨片命令（0x2108）。
    /// 协议格式：[0x21, 0x08, 0x21, 睡眠时间, 睡眠灯效, 睡眠灯效速度, 离合拨片模式, 双离合咬合点, 保留...]
    /// </summary>
    public static byte[] BuildSetWheelSleepAndPaddleCommand(byte sleepTime, byte sleepEffect, byte sleepEffectSpeed,
        byte clutchPaddleMode, byte clutchBitePoint)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;
        frame[1] = 0x08;
        frame[2] = 0x21;
        frame[3] = sleepTime;
        frame[4] = sleepEffect;
        frame[5] = sleepEffectSpeed;
        frame[6] = clutchPaddleMode;
        frame[7] = clutchBitePoint;
        return frame;
    }

    /// <summary>构建获取面盘睡眠和拨片命令（0x2108）。</summary>
    public static byte[] BuildGetWheelSleepAndPaddleCommand()
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;
        frame[1] = 0x08;
        frame[2] = 0x21;
        return frame;
    }

    /// <summary>解析面盘睡眠和拨片响应（0x2108）。</summary>
    public static WheelSleepAndPaddleResponse? ParseWheelSleepAndPaddleResponse(byte[] data)
    {
        if (data == null || data.Length < 8)
            return null;
        if (data[0] != 0xC1 || data[1] != 0x08 || data[2] != 0x21)
            return null;

        return new WheelSleepAndPaddleResponse
        {
            SleepTime = data[3],
            SleepEffect = data[4],
            SleepEffectSpeed = data[5],
            ClutchPaddleMode = data[6],
            ClutchBitePoint = data[7]
        };
    }

    // ════════════════════════════════════════════════════════════════
    //  预设名称协议 (0x21D0)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 构建获取预设名称命令帧（64 字节）。
    /// 协议格式：[0x81, 0xD0, 0x21, 设备类型, 保留...]
    /// </summary>
    public static byte[] BuildGetPresetNameCommand(DeviceType deviceType)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x81;          // 获取命令
        frame[1] = 0xD0;          // 0x21D0 小端低字节
        frame[2] = 0x21;          // 0x21D0 小端高字节
        frame[3] = (byte)deviceType;
        return frame;
    }

    /// <summary>
    /// 构建单包设置预设名称命令帧（64 字节）。
    /// 协议格式：[0x21, 0xD0, 0x21, 设备类型, 名称总长度(2B), 数据包索引, 名称数据(56B), 0x00]
    /// </summary>
    public static byte[] BuildSetPresetNameCommand(DeviceType deviceType, byte[] nameBytes, int totalLength, int packetIndex)
    {
        var frame = new byte[FrameSize];
        frame[0] = 0x21;          // 设置命令
        frame[1] = 0xD0;          // 0x21D0 小端低字节
        frame[2] = 0x21;          // 0x21D0 小端高字节
        frame[3] = (byte)deviceType;
        frame[4] = (byte)(totalLength & 0xFF);
        frame[5] = (byte)((totalLength >> 8) & 0xFF);
        frame[6] = (byte)packetIndex;

        var offset = packetIndex * PresetNameChunkSize;
        var chunkSize = Math.Min(PresetNameChunkSize, nameBytes.Length - offset);
        if (chunkSize > 0)
            Array.Copy(nameBytes, offset, frame, 7, chunkSize);

        return frame;
    }

    /// <summary>
    /// 解析单个预设名称响应包。
    /// 预期格式：[0xC1, 0xD0, 0x21, 设备类型, 名称总长度(2B), 数据包索引, 名称数据(最多56B)]
    /// </summary>
    public static PresetNameResponse? ParsePresetNameResponse(byte[] data)
    {
        if (data == null || data.Length < 7)
            return null;

        if (data[0] != 0xC1 || data[1] != 0xD0 || data[2] != 0x21)
            return null;

        var totalLength = data[4] | (data[5] << 8);
        var packetIndex = data[6];
        var dataLen = Math.Min(PresetNameChunkSize, Math.Max(0, data.Length - 8));
        var nameData = new byte[dataLen];
        if (dataLen > 0)
            Array.Copy(data, 7, nameData, 0, dataLen);

        return new PresetNameResponse
        {
            DeviceType = (DeviceType)data[3],
            TotalLength = totalLength,
            PacketIndex = packetIndex,
            NameData = nameData
        };
    }

    /// <summary>
    /// 发送获取预设名称命令并收集多包响应。
    /// 返回解码后的 UTF-8 名称字符串；超时或出错时返回 null。
    /// </summary>
    public async Task<string?> GetPresetNameAsync(string deviceKey, DeviceType deviceType, int timeoutMs = DefaultResponseTimeoutMs)
    {
        if (timeoutMs <= 0)
            timeoutMs = DefaultResponseTimeoutMs;

        var gate = _deviceCommandLocks.GetOrAdd(deviceKey, _ => new SemaphoreSlim(1, 1));
        var stopwatch = Stopwatch.StartNew();

        if (!await gate.WaitAsync(timeoutMs).ConfigureAwait(false))
        {
            Debug.WriteLine($"[Protocol] 等待预设名读取队列超时 [{deviceKey}] ({timeoutMs}ms)");
            DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, null);
            return null;
        }

        try
        {
            var remainingMs = timeoutMs - (int)stopwatch.ElapsedMilliseconds;
            if (remainingMs <= 0)
            {
                DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, null);
                return null;
            }

            _presetNameCollections.TryRemove(deviceKey, out _);

            var cts = new CancellationTokenSource();
            var tcs = new TaskCompletionSource<string?>();
            var packets = new List<PresetNameResponse>();
            var state = new PresetNameCollectionState(packets, tcs, cts);
            _presetNameCollections[deviceKey] = state;

            try
            {
                var cmd = BuildGetPresetNameCommand(deviceType);
                Debug.WriteLine($"[Protocol] 获取预设名称 [{deviceKey}] deviceType={deviceType}");
                var ok = _manager.SendToDevice(deviceKey, cmd);
                if (!ok)
                {
                    Debug.WriteLine($"[Protocol] 获取预设名称发送失败 [{deviceKey}]");
                    DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, null);
                    return null;
                }

                var timeoutTask = Task.Delay(remainingMs, cts.Token);
                var completedTask = await Task.WhenAny(tcs.Task, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    Debug.WriteLine($"[Protocol] 获取预设名称超时 [{deviceKey}]");
                    DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, null);
                    return null;
                }

                var name = await tcs.Task;
                DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, name);
                return name;
            }
            catch (TaskCanceledException)
            {
                DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, null);
                return null;
            }
            finally
            {
                _presetNameCollections.TryRemove(deviceKey, out _);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 发送设置预设名称命令（可能跨多包）。
    /// 所有数据包均发送成功时返回 true。
    /// </summary>
    public bool SetPresetName(string deviceKey, DeviceType deviceType, string name)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        if (nameBytes.Length > PresetNameMaxBytes)
        {
            Debug.WriteLine($"[Protocol] 预设名称过长 ({nameBytes.Length} > {PresetNameMaxBytes})");
            return false;
        }

        var totalPackets = (nameBytes.Length + PresetNameChunkSize - 1) / PresetNameChunkSize;
        if (totalPackets == 0) totalPackets = 1;

        Debug.WriteLine($"[Protocol] 设置预设名称 [{deviceKey}] deviceType={deviceType}, name=\"{name}\", packets={totalPackets}");

        for (int i = 0; i < totalPackets; i++)
        {
            var cmd = BuildSetPresetNameCommand(deviceType, nameBytes, nameBytes.Length, i);
            var ok = _manager.SendToDevice(deviceKey, cmd);
            if (!ok)
            {
                Debug.WriteLine($"[Protocol] 设置预设名称发送失败 (packet {i}/{totalPackets})");
                return false;
            }
        }

        DevicePresetStateService.UpdateFromDevice(deviceType, deviceKey, name);
        return true;
    }
}
