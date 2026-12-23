namespace HITAPEX.Services;

/// <summary>仅为无转速上限的四款游戏估算设备灯带上限。每次会话独立跟踪。</summary>
internal sealed class TelemetryRpmTracker(TelemetryAPI.GameId game)
{
    private const float DefaultMaxRpm = 6000f;
    private float _peak = DefaultMaxRpm;
    private int _zeroFrames;

    public void Apply(ref TelemetryAPI.NormalizedData data)
    {
        if (game is not (TelemetryAPI.GameId.LFS or TelemetryAPI.GameId.RBR or
            TelemetryAPI.GameId.BeamNG or TelemetryAPI.GameId.ACRally) ||
            TelemetryAPI.HasFlag(data, TelemetryAPI.ValidFlags.MaxRpm) ||
            !TelemetryAPI.HasFlag(data, TelemetryAPI.ValidFlags.Rpm) ||
            !float.IsFinite(data.rpm)) return;

        if (data.rpm > 0)
        {
            _zeroFrames = 0;
            _peak = Math.Max(_peak, data.rpm);
        }
        else if (++_zeroFrames >= 300)
        {
            _zeroFrames = 0;
            _peak = DefaultMaxRpm;
        }

        data.maxRpm = _peak;
        data.validFlags |= TelemetryAPI.ValidFlags.MaxRpm;
    }
}
