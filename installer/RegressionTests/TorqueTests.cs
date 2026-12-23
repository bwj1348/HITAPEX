using System.Runtime.InteropServices;
using HITAPEX.Services;
using Xunit;

public class TorqueTests
{
    private sealed class Clock : TimeProvider
    {
        public long Milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }

    private readonly Clock _clock = new();
    private readonly float[] _data = [-100, -1, 0, 1, 10, 100];
    private TelemetryAPI.TelemetryStatus _status = new()
    {
        connState = (int)TelemetryAPI.TelemetryConnState.Connected,
        staleTimeoutMs = 5000
    };

    [Fact]
    public void SnapshotCopiesAllSixSamplesAndKeepsPacketLayout()
    {
        var snapshot = new TorqueSnapshot(_clock);
        Assert.False(snapshot.TryRead(0, out _));
        snapshot.Update(_status, _data, 0);
        for (int i = 0; i < 6; i++)
        {
            float original = _data[i];
            _data[i] = 99;
            Assert.True(snapshot.TryRead(i, out float value));
            var packet = TelemetryPacketBuilder.BuildVehicleInfo4Packet(value, 123);
            Assert.Equal(64, packet.Length);
            Assert.Equal(0x6104, BitConverter.ToUInt16(packet, 1));
            Assert.Equal(123u, BitConverter.ToUInt32(packet, 3));
            Assert.Equal(original, BitConverter.ToSingle(packet, 7));
        }
    }

    [Theory]
    [InlineData(5000, 0, 100)]
    [InlineData(5000, 81, 19)]
    [InlineData(50, 40, 10)]
    public void SourceAgeAndElapsedTimeShareOneDeadline(int limit, int age, int remaining)
    {
        var snapshot = new TorqueSnapshot(_clock);
        _status.staleTimeoutMs = (uint)limit;
        _status.dataAgeMs = (uint)age;
        snapshot.Update(_status, _data, 0);
        _clock.Milliseconds = remaining - 1;
        Assert.True(snapshot.TryRead(1, out _));
        _clock.Milliseconds++;
        Assert.False(snapshot.TryRead(1, out _));
        snapshot.Update(_status, _data, _clock.GetTimestamp());
        Assert.True(snapshot.TryRead(1, out _));
    }

    [Fact]
    public void InvalidReadDisconnectAndSessionChangeCannotReplay()
    {
        var snapshot = new TorqueSnapshot(_clock);
        snapshot.Update(_status, _data, 0);
        snapshot.Invalidate();
        Assert.False(snapshot.TryRead(0, out _));
        snapshot.Update(_status, _data, 0);
        var disconnected = _status;
        disconnected.connState = 0;
        snapshot.Update(disconnected, _data, 0);
        Assert.False(snapshot.TryRead(0, out _));
        snapshot.Update(_status, _data, 0);
        Assert.False(new TorqueSnapshot(_clock).TryRead(0, out _));
        _status.dataAgeMs = uint.MaxValue;
        snapshot.Update(_status, _data, 0);
        Assert.False(snapshot.TryRead(0, out _));
    }

    [Fact]
    public void IncompleteOrInvalidFrameInvalidatesPreviousSamples()
    {
        var snapshot = new TorqueSnapshot(_clock);
        foreach (var invalid in new float[]?[] { null, [1], [0,0,0,0,0,float.NaN], [0,0,0,0,0,101] })
        {
            snapshot.Update(_status, _data, 0);
            snapshot.Update(_status, invalid, 0);
            Assert.False(snapshot.TryRead(5, out _));
        }
    }

    [Fact]
    public void PackedSdkFramePreservesHighMaskAndHandbrakeAroundSixSamples()
    {
        byte[] bytes = new byte[512];
        BitConverter.TryWriteBytes(bytes.AsSpan(263), 0xABCD1234UL);
        for (int i = 0; i < 6; i++) BitConverter.TryWriteBytes(bytes.AsSpan(271 + i * 4), _data[i]);
        BitConverter.TryWriteBytes(bytes.AsSpan(295), 0.75f);
        var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var data = Marshal.PtrToStructure<TelemetryAPI.NormalizedData>(pinned.AddrOfPinnedObject());
            Assert.Equal(0xABCD1234UL, data.validFlagsHigh);
            Assert.Equal(_data, data.steeringWheelTorqueST);
            Assert.Equal(0.75f, data.handbrake);
        }
        finally { pinned.Free(); }
    }

    [Fact]
    public void NewFrameDoesNotReplaceInFlightSamplesAndDuplicatesDoNotRepeat()
    {
        var stream = new TorqueStream(_clock);
        Assert.False(stream.TryTakeNext(out _, out _));
        stream.Publish(_status, _data, 0);
        float[] second = [6, 5, 4, 3, 2, 1];
        for (int i = 0; i < 12; i++)
        {
            _clock.Milliseconds = i * 3;
            if (i == 3)
            {
                _status.dataAgeMs = 9;
                stream.Publish(_status, _data, 9);
            }
            if (i == 5)
            {
                _status.dataAgeMs = 0;
                stream.Publish(_status, second, 15);
            }
            if (i == 8)
            {
                _status.dataAgeMs = 9;
                stream.Publish(_status, second, 24);
            }

            Assert.True(stream.TryTakeNext(out var frame, out var index));
            Assert.Equal(i % 6, index);
            Assert.True(frame.TryRead(index, out var value));
            Assert.Equal(i < 6 ? _data[i] : second[i - 6], value);
        }
        Assert.False(stream.TryTakeNext(out _, out _));
    }

    [Fact]
    public void DisconnectOrBadFrameCancelsInFlightAndQueuedSamples()
    {
        var stream = new TorqueStream(_clock);
        stream.Publish(_status, _data, 0);
        Assert.True(stream.TryTakeNext(out var frame, out var index));
        _clock.Milliseconds = 17;
        stream.Publish(_status, _data, 17);
        stream.Invalidate();
        Assert.False(frame.TryRead(index, out _));
        Assert.False(stream.TryTakeNext(out _, out _));

        stream.Publish(_status, _data, 17);
        Assert.True(stream.TryTakeNext(out frame, out index));
        Assert.Equal(0, index);
        stream.Publish(_status, [1, 2, 3, 4, 5, float.PositiveInfinity], 17);
        Assert.False(frame.TryRead(index, out _));
        Assert.False(stream.TryTakeNext(out _, out _));
    }

    [Fact]
    public void IdenticalValuesInNewFramesStillProduce360PacketsPerSecond()
    {
        var stream = new TorqueStream(_clock);
        int count = 0;
        for (int tick = 0; tick < 360; tick++)
        {
            _clock.Milliseconds = tick * 1000 / 360;
            if (tick % 3 == 0)
            {
                _status.dataAgeMs = (uint)(_clock.Milliseconds - tick / 6 * 1000 / 60);
                stream.Publish(_status, _data, _clock.Milliseconds);
            }
            Assert.True(stream.TryTakeNext(out var frame, out var index));
            Assert.True(frame.TryRead(index, out var value));
            var packet = TelemetryPacketBuilder.BuildVehicleInfo4Packet(value, (uint)_clock.Milliseconds);
            Assert.Equal(_data[tick % 6], BitConverter.ToSingle(packet, 7));
            count++;
        }
        Assert.Equal(TorqueStream.SampleRate, count);
        Assert.False(stream.TryTakeNext(out _, out _));
    }

    [Fact]
    public void BlockedWriterDiscardsExpiredAndSupersededBatches()
    {
        var stream = new TorqueStream(_clock);
        stream.Publish(_status, _data, 0);
        Assert.True(stream.TryTakeNext(out var blocked, out int index));
        _clock.Milliseconds = 85;
        stream.Publish(_status, [1, 2, 3, 4, 5, 6], 85);
        _clock.Milliseconds = 102;
        stream.Publish(_status, [7, 8, 9, 10, 11, 12], 102);
        Assert.False(blocked.TryRead(index, out _));
        Assert.True(stream.TryTakeNext(out var latest, out index));
        Assert.Equal(0, index);
        Assert.True(latest.TryRead(index, out var sample));
        Assert.Equal(7f, sample);
    }

    [Fact]
    public void PacerWakesAndCancellationStopsFurtherTicks()
    {
        using var cts = new CancellationTokenSource();
        using var timer = new TelemetryPacer(TorqueStream.SampleRate, cts.Token);
        Assert.True(timer.WaitNext());
        cts.Cancel();
        Assert.False(timer.WaitNext());
    }
}
