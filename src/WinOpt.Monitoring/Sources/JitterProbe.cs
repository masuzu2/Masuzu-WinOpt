using System.Diagnostics;

namespace WinOpt.Monitoring.Sources;

/// <summary>
/// Per-tick scheduler-latency probe: one <c>Thread.Sleep(1)</c> sample, returns the overshoot above 1 ms in
/// microseconds. This is a coarse but useful proxy for what power-plan tuning changes (timer resolution,
/// scheduler quantum, C-state wake delay).
/// </summary>
internal sealed class JitterProbe
{
    public double SampleMicros()
    {
        var t0 = Stopwatch.GetTimestamp();
        Thread.Sleep(1);
        var t1 = Stopwatch.GetTimestamp();
        var us = (t1 - t0) * 1_000_000.0 / Stopwatch.Frequency;
        return Math.Max(0, us - 1000.0);
    }
}
