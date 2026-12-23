namespace HITAPEX.Services;

/// <summary>一帧 iRacing 的六个力反馈子样本。状态与数据读取均成功时才允许发送。</summary>
internal sealed class TorqueSnapshot(TimeProvider clock)
{
    // SDK 默认 5 秒的连接超时不适用于扭矩。最多容忍约六个 60 Hz 采集周期。
    internal const uint MaxAgeMs = 100;
    private readonly float[] _samples = new float[TorqueStream.SampleCount];
    private readonly object _gate = new();
    private long _observedAt;
    private uint _remainingMs;

    public void Invalidate()
    {
        lock (_gate) _remainingMs = 0;
    }

    public void Update(TelemetryAPI.TelemetryStatus status, float[]? samples, long observedAt)
    {
        lock (_gate)
        {
            _remainingMs = 0;
            var limit = Math.Min(MaxAgeMs, status.staleTimeoutMs);
            if (!TelemetryAPI.IsDataFresh(status) || status.dataAgeMs >= limit ||
                samples == null || samples.Length != _samples.Length)
                return;

            foreach (var sample in samples)
                if (!float.IsFinite(sample) || sample is < -100 or > 100) return;

            samples.CopyTo(_samples, 0);
            _observedAt = observedAt;
            _remainingMs = limit - status.dataAgeMs;
        }
    }

    public bool TryRead(int index, out float value)
    {
        lock (_gate)
        {
            value = 0;
            if (_remainingMs == 0 || clock.GetElapsedTime(_observedAt).TotalMilliseconds >= _remainingMs)
                return false;
            value = _samples[index];
            return true;
        }
    }
}
