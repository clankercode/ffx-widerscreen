// Frame-time measurement for dev.hook_timing (step 6c; replaces step 5's chain-lookup microbenchmark, which timed
// the lookup alone and not a frame). Pure: the module feeds one frame interval per game update (on_update to
// on_update, game thread) and logs a summary per window. No Fahrenheit or game types.

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>What a frame-time window is measured in: the applied policy, the scene kind and the sizes. A change
///     restarts the window, so every log line describes one steady state.</summary>
internal readonly record struct FtContext(PolicyKind Policy, bool Scene3D, SizeI Render, SizeI Window) {
    public override string ToString() =>
        $"{WsState.Name(Policy)} {(Scene3D ? "3d" : "2d")} {Render.W}x{Render.H}" + (Render != Window ? $" (window {Window.W}x{Window.H})" : "");
}

/// <summary>One window's frame intervals.</summary>
internal readonly record struct FrameSummary(int Frames, double Seconds, double Fps, double MeanMs, double MedianMs, double P95Ms,
                                              double P99Ms, double MaxMs, int Over20Ms, int Over33Ms) {
    /// <summary>False when the window held no frame.</summary>
    public bool HasFrames => Frames > 0;

    /// <summary>The log line's frame part.</summary>
    public string Text => Frames == 0 ? "no frames" :
        $"{Frames} frames in {Seconds:0.00} s ({Fps:0.0} fps); ms mean {MeanMs:0.00}, median {MedianMs:0.00}, p95 {P95Ms:0.00}, " +
        $"p99 {P99Ms:0.00}, max {MaxMs:0.0}; over 20 ms {Over20Ms}, over 33 ms {Over33Ms}";
}

/// <summary>Collects frame intervals (ms) until the window is <see cref="_window_s"/> seconds long (or full), then
///     summarises them. Percentiles are nearest-rank over the window's frames, so one slow frame moves the max and the
///     slow-frame counts but not p99 unless slow frames are more than 1 % of the window.</summary>
internal sealed class FrameStats {
    private readonly double _window_s;
    private readonly double[] _ms;
    private int _count;
    private double _sum_ms;

    public FrameStats(double window_seconds, int max_samples = 8192) {
        _window_s = Math.Max(0.1, window_seconds);
        _ms = new double[Math.Max(1, max_samples)];
    }

    public int Frames => _count;

    /// <summary>The time the window covers: the sum of its intervals.</summary>
    public double Seconds => _sum_ms / 1000.0;

    /// <summary>Adds one frame interval. True when the window is complete (long enough, or full): read
    ///     <see cref="Summary"/> and <see cref="Reset"/>.</summary>
    public bool Add(double ms) {
        if (_count >= _ms.Length) { return true; }
        _ms[_count++] = ms;
        _sum_ms += ms;
        return Seconds >= _window_s;
    }

    public void Reset() {
        _count = 0;
        _sum_ms = 0;
    }

    /// <summary>Percentiles use nearest rank: the smallest value whose rank is at least q x n.</summary>
    public FrameSummary Summary() {
        if (_count == 0) { return default; }
        var sorted = new double[_count];
        Array.Copy(_ms, sorted, _count);
        Array.Sort(sorted);
        double At(double q) => sorted[Math.Clamp((int)Math.Ceiling(q * _count) - 1, 0, _count - 1)];
        double max = sorted[_count - 1];
        int over20 = 0, over33 = 0;
        for (int i = 0; i < _count; i++) {
            if (_ms[i] > 20.0) { over20++; }
            if (_ms[i] > 33.0) { over33++; }
        }
        double sec = Seconds;
        return new(_count, sec, sec > 0 ? _count / sec : 0, _sum_ms / _count, At(0.5), At(0.95), At(0.99), max, over20, over33);
    }
}
