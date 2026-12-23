using System.Collections.Concurrent;
using System.Diagnostics;
using HITAPEX.Models;
using HITAPEX.Models.Usb;

namespace HITAPEX.Services;

/// <summary>
/// 游戏进程监听器 —— 轮询实际游戏进程，驱动遥测联动、预设下发和标题栏运行游戏指示器。
/// 只认真实游戏/模拟器进程，启动器、反作弊、UI 进程不参与。
/// </summary>
public sealed class GameProcessMonitor : IDisposable
{
    private const int PollIntervalMs = 3000;
    private const int ApplyDelayAfterStartMs = 2000;
    private const int DeviceRetryWindowMs = 30000;
    private const int DeviceRetryIntervalMs = 2000;
    private const int AppLaunchMarkerTtlMs = 5 * 60 * 1000;

    private static readonly DeviceType[] AllDeviceTypes =
    [
        DeviceType.Base,
        DeviceType.Wheel,
        DeviceType.Pedal,
        DeviceType.Shifter
    ];

    private sealed class GameRuntimeState
    {
        public bool WasRunning;
        public DateTime? StartedAt;
    }

    private sealed record AppLaunchMarker(
        DateTime CreatedUtc,
        IReadOnlySet<DeviceType> PendingTypes);

    private readonly CancellationTokenSource _cts = new();
    private readonly object _sync = new();
    private readonly Dictionary<int, GameRuntimeState> _states = new();
    private readonly Dictionary<int, RunningGameInfo> _running = new();
    private readonly ConcurrentDictionary<int, AppLaunchMarker> _appLaunchMarkers = new();

    private Task? _loopTask;
    private RunningGameInfo? _currentRunningGame;
    private bool _disposed;

    /// <summary>当前运行游戏变化时触发；无游戏时为 null。后台线程触发。</summary>
    public event Action<RunningGameInfo?>? CurrentRunningGameChanged;

    /// <summary>当前显示的运行游戏（最近启动的一款）。</summary>
    public RunningGameInfo? CurrentRunningGame => _currentRunningGame;

    /// <summary>启动后台轮询；重复调用幂等。</summary>
    public void Start()
    {
        lock (_sync)
        {
            if (_disposed || _loopTask != null)
                return;

            _loopTask = Task.Run(() => PollLoopAsync(_cts.Token));
        }
    }

    /// <summary>登记应用内启动已处理；监听器检测到进程启动时按 pendingTypes 决定跳过或补发。</summary>
    public void MarkLaunchHandledByApp(int gameId, IReadOnlySet<DeviceType> pendingDeviceTypes)
    {
        _appLaunchMarkers[gameId] = new AppLaunchMarker(
            DateTime.UtcNow,
            pendingDeviceTypes?.ToHashSet() ?? new HashSet<DeviceType>());
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        _cts.Cancel();

        try
        {
            _loopTask?.Wait(2000);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GameProcessMonitor] 等待轮询任务退出异常: {ex.Message}");
        }

        _cts.Dispose();
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        try
        {
            // 启动基线：已在运行的游戏只加入运行列表，不补发预设/不补启动遥测
            var games = GetWatchableGames();
            Dictionary<string, DateTime?> snapshot;
            try
            {
                snapshot = CaptureProcesses(games);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GameProcessMonitor] 启动进程快照失败: {ex.Message}");
                snapshot = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
            }

            lock (_sync)
            {
                foreach (var game in games)
                {
                    var running = IsRunning(game, snapshot);
                    var state = new GameRuntimeState
                    {
                        WasRunning = running,
                        StartedAt = running ? GetGameStartedAt(game, snapshot) : null
                    };
                    _states[game.Id] = state;

                    if (running)
                        AddRunningGameLocked(game, state.StartedAt ?? DateTime.Now);
                }
            }

            PublishCurrentRunningGame(baseline: true, ct);

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(PollIntervalMs));
            while (await timer.WaitForNextTickAsync(ct))
            {
                games = GetWatchableGames();

                try
                {
                    snapshot = CaptureProcesses(games);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[GameProcessMonitor] 进程快照失败，跳过本轮: {ex.Message}");
                    continue;
                }

                lock (_sync)
                {
                    foreach (var game in games)
                    {
                        if (!_states.TryGetValue(game.Id, out var state))
                        {
                            state = new GameRuntimeState();
                            _states[game.Id] = state;
                        }

                        var running = IsRunning(game, snapshot);

                        if (running && !state.WasRunning)
                        {
                            state.WasRunning = true;
                            state.StartedAt = GetGameStartedAt(game, snapshot) ?? DateTime.Now;
                            AddRunningGameLocked(game, state.StartedAt.Value);

                            // D7：所有可识别游戏都联动启动遥测，与预设开关无关
                            _ = TelemetryAutoStartService.EnsureStartedAsync(game, ct);

                            // 预设只对开关打开的游戏下发
                            if (!game.AutoApplyPreset)
                                continue;

                            var pending = ConsumeAppLaunchMarker(game.Id);
                            if (pending == null)
                                _ = ApplyWithRetryAsync(game.Id, null, ct);
                            else if (pending.Count > 0)
                                _ = ApplyWithRetryAsync(
                                    game.Id,
                                    AllDeviceTypes.Except(pending).ToHashSet(),
                                    ct);
                        }
                        else if (!running && state.WasRunning)
                        {
                            state.WasRunning = false;
                            state.StartedAt = null;
                            _running.Remove(game.Id);
                            TelemetryAutoStartService.Cancel(game.Id);
                        }
                    }
                }

                PublishCurrentRunningGame(baseline: false, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // 预期退出路径
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GameProcessMonitor] 轮询异常: {ex}");
        }
    }

    private List<GameItem> GetWatchableGames()
    {
        var games = App.GameDataService?.GetCachedGames();
        if (games == null)
            return [];

        return games
            .Where(g => GameProcessRegistry.GetProcessNames(g.Id, g.LaunchPath).Length > 0)
            .ToList();
    }

    /// <summary>进程名 → 最早可获取的启动时间；null 表示启动时间不可读。</summary>
    private static Dictionary<string, DateTime?> CaptureProcesses(IReadOnlyCollection<GameItem> games)
    {
        var relevantNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            foreach (var name in GameProcessRegistry.GetProcessNames(game.Id, game.LaunchPath))
                relevantNames.Add(name);
        }

        var processes = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                string name;
                try { name = p.ProcessName; }
                catch { continue; }

                if (!relevantNames.Contains(name))
                    continue;

                DateTime? startedAt;
                try { startedAt = p.StartTime; }
                catch { startedAt = null; }

                if (!processes.TryGetValue(name, out var existing))
                    processes[name] = startedAt;
                else if (startedAt.HasValue && (!existing.HasValue || startedAt < existing))
                    processes[name] = startedAt;
            }
            catch
            {
                // 进程已退出/无权限，忽略
            }
            finally
            {
                p.Dispose();
            }
        }

        return processes;
    }

    private static bool IsRunning(GameItem game, IReadOnlyDictionary<string, DateTime?> snapshot)
    {
        var names = GameProcessRegistry.GetProcessNames(game.Id, game.LaunchPath);
        return names.Any(snapshot.ContainsKey);
    }

    private static DateTime? GetGameStartedAt(GameItem game, IReadOnlyDictionary<string, DateTime?> snapshot)
    {
        DateTime? earliest = null;
        foreach (var name in GameProcessRegistry.GetProcessNames(game.Id, game.LaunchPath))
        {
            if (!snapshot.TryGetValue(name, out var startedAt) || !startedAt.HasValue)
                continue;

            if (!earliest.HasValue || startedAt.Value < earliest.Value)
                earliest = startedAt;
        }

        return earliest;
    }

    /// <summary>调用方需持有 _sync。</summary>
    private void AddRunningGameLocked(GameItem game, DateTime startedAt)
    {
        var info = new RunningGameInfo(
            game.Id,
            game.Name,
            game.Abbreviation,
            startedAt,
            DateTime.Now);
        _running[game.Id] = info;
    }

    private void PublishCurrentRunningGame(bool baseline, CancellationToken ct)
    {
        RunningGameInfo? current;
        bool changed;

        lock (_sync)
        {
            current = _running.Values
                .OrderByDescending(g => g.StartedAt)
                .ThenByDescending(g => g.DetectedAt)
                .ThenBy(g => g.GameId)
                .FirstOrDefault();

            changed = current?.GameId != _currentRunningGame?.GameId;
            if (changed)
                _currentRunningGame = current;
        }

        if (!changed)
            return;

        try
        {
            CurrentRunningGameChanged?.Invoke(current);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GameProcessMonitor] 运行游戏变更通知异常: {ex.Message}");
        }

        // 当前游戏切换时确保新当前游戏遥测（启动基线不触发，遵循 D6）
        if (!baseline && current != null)
        {
            var game = GetWatchableGames().FirstOrDefault(g => g.Id == current.GameId);
            if (game != null)
                _ = TelemetryAutoStartService.EnsureStartedAsync(game, ct);
        }
    }

    private IReadOnlySet<DeviceType>? ConsumeAppLaunchMarker(int gameId)
    {
        if (!_appLaunchMarkers.TryRemove(gameId, out var marker))
            return null;

        if (DateTime.UtcNow - marker.CreatedUtc > TimeSpan.FromMilliseconds(AppLaunchMarkerTtlMs))
            return null;

        return marker.PendingTypes;
    }

    private bool IsGameStillRunning(int gameId)
    {
        lock (_sync)
        {
            return _states.TryGetValue(gameId, out var state) && state.WasRunning;
        }
    }

    private async Task ApplyWithRetryAsync(
        int gameId,
        IReadOnlySet<DeviceType>? skipDeviceTypes,
        CancellationToken ct)
    {
        try
        {
            await Task.Delay(ApplyDelayAfterStartMs, ct);

            var skipped = skipDeviceTypes != null
                ? new HashSet<DeviceType>(skipDeviceTypes)
                : new HashSet<DeviceType>();
            var deadline = DateTime.UtcNow.AddMilliseconds(DeviceRetryWindowMs);

            while (!ct.IsCancellationRequested)
            {
                if (!IsGameStillRunning(gameId))
                    return;

                var result = PresetApplyService.ApplyForGame(gameId, skipped);
                var pending = result.PendingDeviceTypes;
                if (pending.Count == 0)
                    return;

                foreach (var type in AllDeviceTypes)
                {
                    if (!pending.Contains(type))
                        skipped.Add(type);
                }

                if (DateTime.UtcNow >= deadline)
                {
                    Debug.WriteLine($"[GameProcessMonitor] 预设重试超时: game={gameId}, pending={string.Join(',', pending)}");
                    return;
                }

                await Task.Delay(DeviceRetryIntervalMs, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // 预期退出路径
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GameProcessMonitor] 应用预设重试异常: game={gameId}, error={ex.Message}");
        }
    }
}
