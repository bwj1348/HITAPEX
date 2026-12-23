namespace HITAPEX.Models;

/// <summary>当前正在运行的游戏快照（用于标题栏指示器）。</summary>
public sealed record RunningGameInfo(
    int GameId,
    string Name,
    string Abbreviation,
    DateTime StartedAt,
    DateTime DetectedAt);
