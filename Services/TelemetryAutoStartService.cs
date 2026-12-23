using System.Diagnostics;
using HITAPEX.Models;

namespace HITAPEX.Services;

/// <summary>
/// 遥测自动启动服务 —— 应用内启动与应用外进程监听共用。
/// 首次延迟 5 秒，失败每 5 秒重试，直到成功、游戏退出或取消。
/// </summary>
public static class TelemetryAutoStartService
{
    private static readonly object Sync = new();
    private static readonly Dictionary<int, Task> Tasks = new();
    private static readonly Dictionary<int, CancellationTokenSource> Sources = new();

    /// <summary>按游戏幂等启动遥测。</summary>
    public static Task EnsureStartedAsync(GameItem game, CancellationToken ct = default)
    {
        if (game == null)
            return Task.CompletedTask;

        var gameId = game.Id;
        if (gameId == 0 || !Enum.IsDefined(typeof(TelemetryAPI.GameId), gameId))
        {
            Debug.WriteLine($"[TelemetryAutoStart] GameId={gameId} 不在 TelemetrySDK 支持列表中");
            return Task.CompletedTask;
        }

        lock (Sync)
        {
            if (Tasks.TryGetValue(gameId, out var existing))
            {
                if (!existing.IsCompleted)
                    return existing;

                var telemetry = App.TelemetryService;
                if (telemetry is { IsRunning: true } && telemetry.CurrentGameId == gameId)
                    return existing;

                // 任务已完成但遥测已停止/已切到其他游戏：移除过期记录后重建
                RemoveRecord(gameId);
            }

            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Sources[gameId] = cts;

            var task = RunAsync(game, cts);
            Tasks[gameId] = task;
            return task;
        }
    }

    /// <summary>取消指定游戏尚未完成的启动重试。</summary>
    public static void Cancel(int gameId)
    {
        CancellationTokenSource? cts;
        lock (Sync)
        {
            Tasks.Remove(gameId);
            Sources.Remove(gameId, out cts);
        }

        try
        {
            cts?.Cancel();
            cts?.Dispose();
        }
        catch
        {
            // 忽略取消竞态
        }
    }

    /// <summary>应用退出时取消全部任务。</summary>
    public static void CancelAll()
    {
        int[] ids;
        lock (Sync)
        {
            ids = Tasks.Keys.ToArray();
        }

        foreach (var id in ids)
            Cancel(id);
    }

    private static async Task RunAsync(GameItem game, CancellationTokenSource cts)
    {
        var started = false;

        try
        {
            await Task.Delay(5000, cts.Token);

            while (!cts.IsCancellationRequested)
            {
                if (!IsGameProcessRunning(game))
                    return;

                var telemetry = App.TelemetryService;
                if (telemetry == null)
                    return;

                if (telemetry.Start(game.Id, game.LaunchPath))
                {
                    started = true;
                    Debug.WriteLine($"[TelemetryAutoStart] 遥测启动成功: {game.Name} (GameId={game.Id})");
                    return;
                }

                Debug.WriteLine(
                    $"[TelemetryAutoStart] 遥测启动失败，5 秒后重试: {game.Name} (GameId={game.Id}), " +
                    $"Err={telemetry.LastStartErrorCode}({(int)telemetry.LastStartErrorCode}), Msg={telemetry.LastStartErrorMessage}");

                await Task.Delay(5000, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // 预期退出路径
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryAutoStart] 遥测启动异常: {ex.Message}");
        }
        finally
        {
            if (!started)
            {
                lock (Sync)
                {
                    // 仅移除自己对应的记录，避免误删后来创建的新任务
                    if (Sources.TryGetValue(game.Id, out var current) && ReferenceEquals(current, cts))
                        RemoveRecord(game.Id);
                }
            }
        }
    }

    private static bool IsGameProcessRunning(GameItem game)
    {
        var telemetry = App.TelemetryService;
        if (telemetry == null)
            return true;

        return telemetry.IsGameProcessRunning(game.Id, game.LaunchPath);
    }

    /// <summary>调用方需持有 Sync 锁。</summary>
    private static void RemoveRecord(int gameId)
    {
        Tasks.Remove(gameId);
        if (Sources.Remove(gameId, out var cts))
        {
            // 不在这里 Cancel：可能是刚成功完成的任务，交给调用方/退出流程处理
            cts.Dispose();
        }
    }
}
