using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HITAPEX.Services;

/// <summary>按单调时钟的目标时刻等待，避免逐包累加串口写入时间和整数毫秒舍入误差。</summary>
internal sealed class TelemetryPacer : WaitHandle
{
    private const uint HighResolution = 0x2;
    private const uint TimerAccess = 0x00100002; // SYNCHRONIZE | TIMER_MODIFY_STATE
    private readonly WaitHandle[] _waits;
    private readonly double _period;
    private double _deadline;

    public TelemetryPacer(int frequency, CancellationToken token)
    {
        var timer = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, TimerAccess);
        if (timer.IsInvalid)
        {
            timer.Dispose();
            // 旧版 Windows 不支持高精度标志。
            timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0, TimerAccess);
        }
        if (timer.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        SafeWaitHandle = timer;
        _waits = [token.WaitHandle, this];
        _period = (double)Stopwatch.Frequency / frequency;
        _deadline = Stopwatch.GetTimestamp();
    }

    public bool WaitNext()
    {
        _deadline += _period;
        var now = Stopwatch.GetTimestamp();
        // 错过一个或多个周期时跳过已过期的时隙，不突发补包。
        if (_deadline <= now)
            _deadline += (Math.Floor((now - _deadline) / _period) + 1) * _period;

        long due = -Math.Max(1L, (long)((_deadline - now) * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
        if (!SetWaitableTimer(SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return WaitAny(_waits) == 1;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long dueTime, int period,
        IntPtr callback, IntPtr argument, bool resume);
}
