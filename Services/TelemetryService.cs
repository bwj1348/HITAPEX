using System.Diagnostics;

namespace HITAPEX.Services;

/// <summary>
/// 遥测数据服务：管理 TelemetrySDK v2.0.0 生命周期，
/// 常规遥测约 60 Hz 广播到所有正常模式设备。iRacing 以 120 Hz 轮询 SDK，
/// 将每个 60 Hz 源帧的六个子样本交给独立线程，以 360 Hz 下发 0x6104。
/// 数据到达性以 GetTelemetryStatus 连接状态机为准 —— 每帧先取数，再按状态决定下发；WRC 8/9/10 允许 UnknownAge。
/// </summary>
public class TelemetryService : IDisposable
{
    private readonly object _lock = new();
    private readonly object _lifecycleLock = new();   // 串行化 Start/Stop/Dispose/Preview

    private Thread? _loopThread;
    private Thread? _torqueThread;
    private CancellationTokenSource? _cts;
    private bool _isRunning;
    private int _currentGameId = -1;
    private string? _currentLaunchPath;
    private bool _disposed;

    // 遥测效果预览：无游戏运行时向设备注入合成 0x6101 数据包
    private Thread? _previewThread;
    private CancellationTokenSource? _previewCts;
    private const int PreviewLoopIntervalMs = 16;   // ~60Hz，与真实遥测下发频率一致

    // SDK 调用串行化，避免轮询、诊断查询和会话切换交错。
    private readonly object _sdkLock = new();
    private readonly object _telemetrySendLock = new();

    // 时间戳：自遥测启动以来的累计模拟时间（毫秒）
    private long _telemetryStartTick;

    // 最近一次连接状态快照（由采集线程写入，UI 线程读取）
    private TelemetryAPI.TelemetryStatus _lastStatus;
    private TelemetryAPI.TelemetryConnState _lastReportedConnState = TelemetryAPI.TelemetryConnState.Idle;

    /// <summary>最近一次 StartTelemetry 失败的错误码（成功启动后为 None）</summary>
    public TelemetryAPI.TelemetryErrorCode LastStartErrorCode { get; private set; }

    /// <summary>最近一次 StartTelemetry 失败的中文错误消息（可直接弹窗）</summary>
    public string LastStartErrorMessage { get; private set; } = "";

    // 目标循环间隔 ~16ms (60Hz)
    private static readonly TimeSpan LoopInterval = TimeSpan.FromMilliseconds(16);

    // 进程存活检测间隔（每 300 帧 ≈ 5 秒检查一次）
    private const int ProcessCheckIntervalFrames = 300;

    // ════════════════════════════════════════════════════════════════
    //  事件
    // ════════════════════════════════════════════════════════════════

    /// <summary>遥测启动成功时触发</summary>
    public event Action<int>? OnStarted;          // (gameId)

    /// <summary>遥测启动失败时触发（失败原因见 LastStartErrorCode / LastStartErrorMessage）</summary>
    public event Action<int>? OnStartFailed;      // (gameId)

    /// <summary>遥测停止时触发</summary>
    public event Action? OnStopped;

    /// <summary>连接状态变化时触发（connState 变化才触发，避免 60Hz 刷屏；初值为 Idle）</summary>
    public event Action<TelemetryAPI.TelemetryStatus>? OnStatusChanged;

    /// <summary>数据包已构建并准备发送时触发（可用于调试/日志）</summary>
    public event Action<byte[][]>? OnPacketsBuilt;  // (three packets: 0x6101~0x6103)

    /// <summary>遥测数据已下发到基座时触发</summary>
    public event Action<uint>? OnPacketsDispatched; // (timestampMs)

    // ════════════════════════════════════════════════════════════════
    //  公开属性
    // ════════════════════════════════════════════════════════════════

    /// <summary>遥测是否正在运行</summary>
    public bool IsRunning
    {
        get { lock (_lock) return _isRunning; }
    }

    /// <summary>当前采集的游戏 ID，-1 表示未启动</summary>
    public int CurrentGameId
    {
        get { lock (_lock) return _currentGameId; }
    }

    /// <summary>当前 SDK 版本号（SDK 不可用时返回 0）</summary>
    public int SdkVersion
    {
        get
        {
            try
            {
                lock (_sdkLock) return TelemetryAPI.GetSDKVersion();
            }
            catch (Exception ex) when (IsNativeSdkException(ex))
            {
                Debug.WriteLine($"[Telemetry] GetSDKVersion 失败: {ex.Message}");
                return 0;
            }
        }
    }

    /// <summary>启动时的低 64 位支持快照（启动后有效；未启动或 SDK 不可用时返回 0）</summary>
    public ulong SupportedFlags
    {
        get
        {
            lock (_lock)
            {
                if (!_isRunning) return 0;
            }

            try
            {
                lock (_sdkLock) return TelemetryAPI.GetSupportedFlags();
            }
            catch (Exception ex) when (IsNativeSdkException(ex))
            {
                Debug.WriteLine($"[Telemetry] GetSupportedFlags 失败: {ex.Message}");
                return 0;
            }
        }
    }

    /// <summary>最新连接状态快照（未启动时为全默认字段）</summary>
    public TelemetryAPI.TelemetryStatus CurrentStatus
    {
        get { lock (_lock) return _lastStatus; }
    }

    /// <summary>最新连接状态枚举</summary>
    public TelemetryAPI.TelemetryConnState ConnectionState
    {
        get { lock (_lock) return (TelemetryAPI.TelemetryConnState)_lastStatus.connState; }
    }

    // ════════════════════════════════════════════════════════════════
    //  生命周期管理
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 启动遥测数据采集。如果已有游戏在采集中，先停止（SDK 内部也会自动停旧会话，等价且安全）。
    /// UDP 游戏会先应用该游戏的 UDP 监听/转发设置（SetUDPSettings 须在 StartTelemetry 之前调用）。
    /// </summary>
    /// <param name="gameId">TelemetrySDK 的游戏 ID（Steam App ID 或自定义 ID）</param>
    /// <param name="launchPath">自定义启动路径，用于进程存活判断的兜底名</param>
    /// <returns>是否成功启动</returns>
    public bool Start(int gameId, string? launchPath = null)
    {
        lock (_lifecycleLock)
        {
            lock (_lock)
            {
                if (_disposed) return false;

                // 如果已在运行同一游戏，直接返回
                if (_isRunning && _currentGameId == gameId)
                {
                    _currentLaunchPath = launchPath ?? _currentLaunchPath;
                    return true;
                }
            }

            // 停止现有采集与预览（Join / 原生调用不在 _lock 内执行）
            StopPreviewCore();
            StopCore();

            Debug.WriteLine($"[Telemetry] 正在启动遥测采集，GameId={gameId}");

            bool started;
            try
            {
                lock (_sdkLock)
                {
                    TelemetryAPI.ValidateLayout(TelemetryAPI.GetSDKVersion());
                    if (TelemetryUdpSettingsService.GetDefaultListenPort(gameId) != 0 &&
                        !TelemetryUdpSettingsService.Apply(gameId))
                        throw new InvalidOperationException("UDP 配置无效，请检查转发目标的 IPv4 地址、端口和数量。");

                    started = TelemetryAPI.StartTelemetry(gameId);
                    if (!started)
                    {
                        LastStartErrorCode = (TelemetryAPI.TelemetryErrorCode)TelemetryAPI.GetLastTelemetryError();
                        LastStartErrorMessage = TelemetryAPI.GetLastErrorMessage();
                    }
                }
            }
            catch (Exception ex)
            {
                LastStartErrorCode = TelemetryAPI.TelemetryErrorCode.InitFailed;
                LastStartErrorMessage = $"TelemetrySDK 启动失败: {ex.Message}";
                Debug.WriteLine($"[Telemetry] StartTelemetry 异常，GameId={gameId}: {ex}");
                OnStartFailed?.Invoke(gameId);
                return false;
            }

            if (!started)
            {
                Debug.WriteLine($"[Telemetry] StartTelemetry 失败，GameId={gameId}, Err={LastStartErrorCode}({(int)LastStartErrorCode}), Msg={LastStartErrorMessage}");
                OnStartFailed?.Invoke(gameId);
                return false;
            }

            LastStartErrorCode = TelemetryAPI.TelemetryErrorCode.None;
            LastStartErrorMessage = "";

            var cts = new CancellationTokenSource();
            var token = cts.Token;
            var game = (TelemetryAPI.GameId)gameId;
            var torque = game == TelemetryAPI.GameId.IRacing ? new TorqueStream(TimeProvider.System) : null;
            var loopThread = new Thread(() => LoopProc(token, game, torque))
            {
                Name = "TelemetryLoop",
                IsBackground = true
            };

            var torqueThread = torque == null ? null : new Thread(() => TorqueLoopProc(token, torque))
            {
                Name = "TelemetryTorqueLoop",
                IsBackground = true
            };

            // 先发布状态与线程引用，再启动线程，避免 Stop/属性读取看到半初始化状态
            lock (_lock)
            {
                _currentGameId = gameId;
                _currentLaunchPath = launchPath;
                _telemetryStartTick = Stopwatch.GetTimestamp();
                _isRunning = true;
                _lastStatus = default;
                _lastReportedConnState = TelemetryAPI.TelemetryConnState.Idle;
                _cts = cts;
                _loopThread = loopThread;
                _torqueThread = torqueThread;
            }

            try
            {
                loopThread.Start();
                torqueThread?.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Telemetry] 启动采集线程失败: {ex}");
                StopCore();
                LastStartErrorCode = TelemetryAPI.TelemetryErrorCode.InitFailed;
                LastStartErrorMessage = $"启动采集线程失败: {ex.Message}";
                OnStartFailed?.Invoke(gameId);
                return false;
            }

            Debug.WriteLine($"[Telemetry] 遥测采集已启动，GameId={gameId}, 支持字段=0x{SupportedFlags:X16}");
            OnStarted?.Invoke(gameId);
            return true;
        }
    }

    /// <summary>停止遥测数据采集</summary>
    public void Stop()
    {
        lock (_lifecycleLock)
        {
            lock (_lock)
            {
                if (_disposed) return;
            }

            StopCore();
        }
    }

    /// <summary>
    /// 万能兜底重连：StopTelemetry() → StartTelemetry(gameId)，等价于重建会话。
    /// </summary>
    public bool Reconnect(int gameId)
    {
        lock (_lifecycleLock)
        {
            var path = _currentGameId == gameId ? _currentLaunchPath : null;
            StopCore();
            return Start(gameId, path);
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  遥测效果预览（无游戏时向设备注入合成遥测包）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 启动遥测效果预览：以 ~60Hz 向已连接设备下发合成的 0x6101 数据包，
    /// 仅置位指定遥测功能对应的标志，让面盘按键灯按 0x2107 中配置的触发颜色/闪烁速度点亮。
    /// 真实遥测运行中或无可用设备时返回 false。
    /// </summary>
    /// <param name="telemetryFuncIndex">UI 遥测功能索引：0=ABS介入 ... 6=车轮打滑</param>
    public bool StartPreview(int telemetryFuncIndex)
    {
        lock (_lifecycleLock)
        {
            lock (_lock)
            {
                if (_disposed || _isRunning) return false;
            }

            if (GetTargetDevices(App.UsbManager, log: false) == null) return false;

            StopPreviewCore();

            var cts = new CancellationTokenSource();
            var thread = new Thread(() => PreviewLoopProc(cts.Token, telemetryFuncIndex))
            {
                Name = "TelemetryPreviewLoop",
                IsBackground = true
            };

            lock (_lock)
            {
                _previewCts = cts;
                _previewThread = thread;
            }

            try
            {
                thread.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Telemetry] 启动预览线程失败: {ex}");

                lock (_lock)
                {
                    if (ReferenceEquals(_previewCts, cts))
                    {
                        _previewCts = null;
                        _previewThread = null;
                    }
                }

                cts.Dispose();
                return false;
            }

            Debug.WriteLine($"[Telemetry] 遥测效果预览已启动，功能索引={telemetryFuncIndex}");
            return true;
        }
    }

    /// <summary>停止遥测效果预览，并下发一帧全零遥测包清除设备端按键灯预览状态</summary>
    public void StopPreview()
    {
        lock (_lifecycleLock)
        {
            StopPreviewCore();
        }
    }

    /// <summary>停止预览线程并清除设备端状态（调用方需持有 _lifecycleLock）</summary>
    private void StopPreviewCore()
    {
        CancellationTokenSource? cts;
        Thread? thread;

        lock (_lock)
        {
            cts = _previewCts;
            thread = _previewThread;
            _previewCts = null;
            _previewThread = null;
        }

        if (cts == null) return;

        cts.Cancel();

        if (thread != null && thread.IsAlive && thread != Thread.CurrentThread)
        {
            try
            {
                if (!thread.Join(500))
                    Debug.WriteLine("[Telemetry] 预览线程未能及时退出");
            }
            catch (ThreadStateException)
            {
                // 线程已退出，忽略
            }
        }

        cts.Dispose();

        // 清除设备端预览状态（全零遥测包）
        try
        {
            DispatchSinglePacket(TelemetryPacketBuilder.BuildTelemetryPreviewPacket(-1, 0));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] 清除预览状态异常: {ex.Message}");
        }

        Debug.WriteLine("[Telemetry] 遥测效果预览已停止");
    }

    /// <summary>预览下发循环：保持 ~60Hz 节拍，模拟时间戳递增</summary>
    private void PreviewLoopProc(CancellationToken token, int telemetryFuncIndex)
    {
        var startTick = Stopwatch.GetTimestamp();

        try
        {
            while (!token.IsCancellationRequested)
            {
                var timestampMs = (uint)Stopwatch.GetElapsedTime(startTick).TotalMilliseconds;
                var packet = TelemetryPacketBuilder.BuildTelemetryPreviewPacket(telemetryFuncIndex, timestampMs);
                DispatchSinglePacket(packet);

                if (token.WaitHandle.WaitOne(PreviewLoopIntervalMs)) break;
            }
        }
        catch (OperationCanceledException)
        {
            // 预期退出路径
        }
        catch (ObjectDisposedException)
        {
            // 停止预览时 CTS 已释放
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] 预览循环异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 停止真实遥测采集（调用方需持有 _lifecycleLock）。
    /// 只在 _lock 内摘取线程/CTS 并重置状态，Join、原生 StopTelemetry、事件通知全部在 _lock 外执行。
    /// </summary>
    private void StopCore()
    {
        CancellationTokenSource? cts;
        Thread? loopThread;
        Thread? torqueThread;
        bool wasRunning;

        lock (_lock)
        {
            cts = _cts;
            _cts = null;
            loopThread = _loopThread;
            _loopThread = null;
            torqueThread = _torqueThread;
            _torqueThread = null;

            wasRunning = _isRunning;
            _isRunning = false;
            _currentGameId = -1;
            _currentLaunchPath = null;
            _lastStatus = default;
            _lastReportedConnState = TelemetryAPI.TelemetryConnState.Idle;
        }

        cts?.Cancel();
        foreach (var thread in new[] { loopThread, torqueThread })
        {
            if (thread == null || !thread.IsAlive || thread == Thread.CurrentThread) continue;
            try
            {
                if (!thread.Join(500))
                    Debug.WriteLine($"[Telemetry] {thread.Name} 未能及时退出");
            }
            catch (ThreadStateException)
            {
                // 线程已退出，忽略
            }
        }

        cts?.Dispose();

        if (!wasRunning)
            return;

        try
        {
            lock (_sdkLock) TelemetryAPI.StopTelemetry();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] StopTelemetry 异常: {ex.Message}");
        }

        Debug.WriteLine("[Telemetry] 遥测采集已停止");

        try
        {
            OnStopped?.Invoke();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] OnStopped 订阅者异常: {ex.Message}");
        }
    }

    /// <summary>判断异常是否来自 TelemetrySDK 原生库加载/入口缺失。</summary>
    private static bool IsNativeSdkException(Exception ex) =>
        ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException;

    // ════════════════════════════════════════════════════════════════
    //  后台采集循环
    // ════════════════════════════════════════════════════════════════

    private void LoopProc(CancellationToken token, TelemetryAPI.GameId game, TorqueStream? torque)
    {
        var frameCount = 0;

        try
        {
            var data = TelemetryAPI.CreateNormalizedData();
            var rpmTracker = new TelemetryRpmTracker(game);
            // 加倍轮询以降低与游戏帧边界错位时漏采的概率。普通三包仍维持 60 Hz。
            using var pollTimer = torque == null ? null : new TelemetryPacer(2 * TorqueStream.FrameRate, token);
            bool regularTick = false;
            while (!token.IsCancellationRequested)
            {
                var tickStart = Stopwatch.GetTimestamp();

                // 无论是否已收到首帧，持续拉取；状态只决定本帧是否可消费。
                var status = new TelemetryAPI.TelemetryStatus();
                bool usable;
                lock (_sdkLock)
                {
                    if (token.IsCancellationRequested) break;
                    var hasData = TelemetryAPI.GetTelemetryData(ref data);
                    if (!TelemetryAPI.GetTelemetryStatus(ref status)) status = default;
                    usable = hasData && TelemetryAPI.CanUseFrame(game, status);
                    lock (_lock)
                    {
                        if (token.IsCancellationRequested || _cts?.Token != token) break;
                        _lastStatus = status;
                    }
                }

                if (torque != null)
                {
                    if (usable) torque.Publish(status, data.steeringWheelTorqueST, tickStart);
                    else torque.Invalidate();
                }
                ReportStatus(status);
                regularTick = torque == null || !regularTick;
                if (regularTick && usable && !token.IsCancellationRequested)
                {
                    // 自适应转速仅写入设备包副本，保留 SDK 原始支持位。
                    var deviceData = data;
                    rpmTracker.Apply(ref deviceData);
                    ProcessFrame(deviceData, token);
                }

                // 每 ProcessCheckIntervalFrames 帧（~5 秒）检查一次目标游戏进程是否仍在运行
                if (regularTick && ++frameCount % ProcessCheckIntervalFrames == 0)
                {
                    if (!IsTargetProcessAlive())
                    {
                        Debug.WriteLine("[Telemetry] 目标游戏进程已退出，自动停止遥测");
                        RequestStop(token);
                        break;
                    }
                }

                if (pollTimer != null)
                {
                    if (!pollTimer.WaitNext()) break;
                    continue;
                }

                // 计算剩余睡眠时间，保持 ~60Hz 频率
                var elapsed = Stopwatch.GetElapsedTime(tickStart);
                var sleepMs = (int)(LoopInterval - elapsed).TotalMilliseconds;
                if (sleepMs > 0)
                {
                    token.WaitHandle.WaitOne(Math.Max(1, sleepMs));
                }
                else if (sleepMs < -10)
                {
                    // 如果单次处理耗时超过 10ms，记录警告
                    Debug.WriteLine($"[Telemetry] 帧处理超时: {elapsed.TotalMilliseconds:F1}ms");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 预期退出路径
        }
        catch (ObjectDisposedException)
        {
            // Stop 过程中 CTS/Token 已释放
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] 采集循环异常: {ex}");
            // 线程异常退出时主动清理，避免 _isRunning 永久为 true
            RequestStop(token);
        }
        finally
        {
            torque?.Invalidate();
        }
    }

    private void TorqueLoopProc(CancellationToken token, TorqueStream torque)
    {
        try
        {
            using var timer = new TelemetryPacer(TorqueStream.SampleRate, token);
            while (timer.WaitNext() && !token.IsCancellationRequested)
            {
                if (!torque.TryTakeNext(out var frame, out var index)) continue;
                lock (_telemetrySendLock)
                {
                    var manager = App.UsbManager;
                    var devices = GetTargetDevices(manager, log: false);
                    if (manager == null || devices == null) continue;

                    foreach (var device in devices)
                    {
                        // 等待发包锁或上一台设备写入期间，样本可能已过期或会话已取消。
                        if (token.IsCancellationRequested || !frame.TryRead(index, out var value)) break;
                        var timestampMs = (uint)Stopwatch.GetElapsedTime(_telemetryStartTick).TotalMilliseconds;
                        var packet = TelemetryPacketBuilder.BuildVehicleInfo4Packet(value, timestampMs);
                        if (!manager.SendToDevice(device.DeviceKey, packet))
                            Debug.WriteLine($"[Telemetry] 扭矩下发失败 → {device.DeviceKey}");
                    }
                }
            }
        }
        catch (ObjectDisposedException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] 扭矩循环异常: {ex}");
            RequestStop(token);
        }
    }

    private void RequestStop(CancellationToken session)
    {
        _ = Task.Run(() =>
        {
            lock (_lifecycleLock)
            {
                // 旧线程退出时，新会话可能已经接管 SDK。
                if (_cts?.Token == session) StopCore();
            }
        });
    }

    private void ReportStatus(TelemetryAPI.TelemetryStatus status)
    {
        var connState = (TelemetryAPI.TelemetryConnState)status.connState;
        bool changed;

        lock (_lock)
        {
            changed = connState != _lastReportedConnState;
            if (changed)
                _lastReportedConnState = connState;
        }

        // connState 变化（含回 Idle）才通知，避免 60Hz 刷屏
        if (!changed) return;

        try
        {
            OnStatusChanged?.Invoke(status);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] OnStatusChanged 订阅者异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 检测当前遥测目标游戏的进程是否仍在运行。
    /// </summary>
    private bool IsTargetProcessAlive()
    {
        int gameId;
        string? launchPath;
        lock (_lock)
        {
            gameId = _currentGameId;
            launchPath = _currentLaunchPath;
        }

        if (gameId < 0) return false;

        return IsGameProcessRunning(gameId, launchPath);
    }

    /// <summary>
    /// 指定游戏是否有进程在运行；进程名未知时保守返回 true（避免误停止/误停重试）。
    /// </summary>
    public bool IsGameProcessRunning(int gameId, string? launchPath = null)
    {
        var processNames = GameProcessRegistry.GetProcessNames(gameId, launchPath);
        if (processNames.Length == 0)
        {
            // 进程名未知，保守返回 true 避免误停止
            Debug.WriteLine($"[Telemetry] 未找到 GameId={gameId} 的进程名映射，跳过进程检测");
            return true;
        }

        foreach (var name in processNames)
        {
            try
            {
                var procs = Process.GetProcessesByName(name);
                if (procs.Length > 0)
                {
                    foreach (var p in procs) p.Dispose();
                    return true;
                }
            }
            catch
            {
                // 权限问题或进程已退出，继续检查下一个名称
            }
        }

        return false;
    }

    private void ProcessFrame(TelemetryAPI.NormalizedData data, CancellationToken token)
    {
        try
        {
            // 计算模拟时间戳（自启动以来的毫秒数）
            var timestampMs = (uint)Stopwatch.GetElapsedTime(_telemetryStartTick).TotalMilliseconds;

            // 构建三个数据包 (0x6101~0x6103)
            var packets = TelemetryPacketBuilder.BuildAllPackets(data, timestampMs);

            OnPacketsBuilt?.Invoke(packets);

            // 下发到基座设备
            DispatchPackets(packets, token);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Telemetry] 帧处理异常: {ex.Message}");
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  USB 广播下发
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 向所有已连接的设备广播遥测数据包（共 3 包：0x6101~0x6103）。
    /// 基座、面盘、踏板可能各自独立直连到电脑，不是只能通过基座中转。
    /// </summary>
    private void DispatchPackets(byte[][] packets, CancellationToken token)
    {
        lock (_telemetrySendLock)
        {
            var manager = App.UsbManager;
            var targetDevices = GetTargetDevices(manager);
            if (manager == null || targetDevices == null) return;

            foreach (var device in targetDevices)
            {
                foreach (var packet in packets)
                {
                    if (token.IsCancellationRequested) return;
                    if (!manager.SendToDevice(device.DeviceKey, packet))
                    {
                        Debug.WriteLine($"[Telemetry] 下发失败 → {device.DeviceKey}");
                        break; // 该设备发送失败，跳过剩余包，继续下一个设备
                    }
                }
            }

            var timestampMs = packets.Length > 0
                ? BitConverter.ToUInt32(packets[0].AsSpan(3, 4))
                : 0;
            OnPacketsDispatched?.Invoke(timestampMs);
        }
    }

    /// <summary>向所有正常模式设备下发单帧数据包（预览用，与遥测三包共用发送锁）</summary>
    private void DispatchSinglePacket(byte[] packet)
    {
        lock (_telemetrySendLock)
        {
            var manager = App.UsbManager;
            var targetDevices = GetTargetDevices(manager, log: false);
            if (manager == null || targetDevices == null) return;

            foreach (var device in targetDevices)
            {
                if (!manager.SendToDevice(device.DeviceKey, packet))
                    break; // 该设备发送失败，跳过剩余设备
            }
        }
    }

    /// <summary>
    /// 获取已连接且处于正常模式的设备列表（USB Manager 未运行 / 无设备 / 无正常模式设备时返回 null）。
    /// </summary>
    private static List<Models.Usb.UsbDeviceInfo>? GetTargetDevices(Usb.IUsbSerialManager? manager, bool log = true)
    {
        if (manager is not { IsRunning: true })
        {
            if (log) Debug.WriteLine("[Telemetry] USB Manager 未运行，跳过数据下发");
            return null;
        }

        var devices = manager.ConnectedDevices;
        if (devices is not { Count: > 0 })
        {
            if (log) Debug.WriteLine("[Telemetry] 无已连接设备，跳过数据下发");
            return null;
        }

        // 只向处于正常模式的设备广播（跳过更新模式）
        var targetDevices = devices.Where(d =>
        {
            var descriptor = Models.Usb.DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
            return descriptor != null && descriptor.IsNormalMode(d.Vid, d.Pid);
        }).ToList();

        if (targetDevices.Count == 0)
        {
            if (log) Debug.WriteLine("[Telemetry] 无正常模式设备，跳过数据下发");
            return null;
        }

        return targetDevices;
    }

    // ════════════════════════════════════════════════════════════════
    //  IDisposable
    // ════════════════════════════════════════════════════════════════

    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
            }

            try
            {
                // 先停止预览和真实采集，再结束 Dispose；
                // StopCore 不再受 _disposed 拦截，Join/原生调用均在 _lock 外执行。
                StopPreviewCore();
                StopCore();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Telemetry] Dispose 异常: {ex}");
            }
        }

        Debug.WriteLine("[Telemetry] TelemetryService 已释放");
    }
}
