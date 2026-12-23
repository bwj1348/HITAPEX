namespace HITAPEX.Services;

/// <summary>
/// 单次 iRacing 会话。采集线程只更新待发帧，发送线程每六次换帧。
/// 发送受阻时只保留最新待发帧，避免积压旧扭矩。
/// </summary>
internal sealed class TorqueStream(TimeProvider clock)
{
    public const int FrameRate = 60;
    public const int SampleCount = 6;
    public const int SampleRate = FrameRate * SampleCount;

    private readonly object _gate = new();
    private TorqueSnapshot _playing = new(clock);
    private TorqueSnapshot _pending = new(clock);
    private int _nextIndex = SampleCount;
    private bool _ready;
    private long? _lastObservedAt;
    private uint _lastAgeMs;

    public void Publish(TelemetryAPI.TelemetryStatus status, float[]? samples, long observedAt)
    {
        lock (_gate)
        {
            _pending.Update(status, samples, observedAt);
            if (!_pending.TryRead(0, out _))
            {
                Reset();
                return;
            }

            // SDK 只提供最新帧，没有帧号。用观测时间减数据年龄估算源帧时间，
            // 半个帧周期的阈值容忍毫秒取整误差，避免重复播放缓存帧。
            if (_lastObservedAt is long previous &&
                clock.GetElapsedTime(previous, observedAt).TotalMilliseconds + _lastAgeMs - status.dataAgeMs
                    < 500d / FrameRate)
                return;

            _lastObservedAt = observedAt;
            _lastAgeMs = status.dataAgeMs;
            _ready = true;
        }
    }

    public void Invalidate()
    {
        lock (_gate) Reset();
    }

    private void Reset()
    {
        _playing.Invalidate();
        _pending.Invalidate();
        _lastObservedAt = null;
        _nextIndex = SampleCount;
        _ready = false;
    }

    // 仅发送线程调用。返回的帧在下一次调用前不会被覆盖，但仍可能失效。
    public bool TryTakeNext(out TorqueSnapshot frame, out int index)
    {
        lock (_gate)
        {
            if (_ready && (_nextIndex == SampleCount || !_playing.TryRead(_nextIndex, out _)))
            {
                (_playing, _pending) = (_pending, _playing);
                _nextIndex = 0;
                _ready = false;
            }

            frame = _playing;
            index = _nextIndex;
            if (index >= SampleCount || !frame.TryRead(index, out _)) return false;
            _nextIndex++;
            return true;
        }
    }
}
