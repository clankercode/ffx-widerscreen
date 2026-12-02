using Xunit;
using Xertrov.Widerscreen;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

public class FrameStatsTests {
    private const double F60 = 1000.0 / 60.0;

    private static FrameSummary Run(double window_s, params double[] ms) {
        var stats = new FrameStats(window_s);
        foreach (double m in ms) {
            bool done = stats.Add(m);
            if (done) { break; }
        }
        return stats.Summary();
    }

    [Fact]
    public void a_steady_window() {
        // a 1 s window of 16 ms frames closes on the 63rd frame (63 x 16 ms = 1.008 s)
        var stats = new FrameStats(1.0);
        int frames = 0;
        while (!stats.Add(16.0)) { frames++; Assert.True(frames < 200, "the window never closed"); }
        frames++;
        FrameSummary s = stats.Summary();
        Assert.Equal(63, frames);
        Assert.Equal(63, s.Frames);
        Assert.True(s.HasFrames);
        Assert.Equal(1.008, s.Seconds, 9);
        Assert.Equal(62.5, s.Fps, 3);
        Assert.Equal(16.0, s.MeanMs, 6);
        Assert.Equal(16.0, s.MedianMs, 6);
        Assert.Equal(16.0, s.P95Ms, 6);
        Assert.Equal(16.0, s.P99Ms, 6);
        Assert.Equal(16.0, s.MaxMs, 6);
        Assert.Equal(0, s.Over20Ms);
        Assert.Equal(0, s.Over33Ms);
        Assert.Equal("63 frames in 1.01 s (62.5 fps); ms mean 16.00, median 16.00, p95 16.00, p99 16.00, max 16.0; " +
                     "over 20 ms 0, over 33 ms 0", s.Text);
    }

    [Fact]
    public void one_stutter_shows_in_max_and_the_counts_not_in_p99() {
        double[] ms = Enumerable.Repeat(F60, 299).Append(50.0).ToArray();
        FrameSummary s = Run(5.0, ms);
        Assert.Equal(300, s.Frames);
        Assert.Equal(F60, s.P99Ms, 4);                               // one slow frame of 300 is inside the last 1 %
        Assert.Equal(50.0, s.MaxMs, 6);
        Assert.Equal(1, s.Over20Ms);
        Assert.Equal(1, s.Over33Ms);
        Assert.True(s.MeanMs > F60 && s.MeanMs < F60 + 0.12);        // (299 x 16.67 + 50) / 300
    }

    [Fact]
    public void percentiles_are_nearest_rank_over_the_window() {
        // 100 frames, the last six slow (rank 95..100): p95 is the first slow one, p99 and max the slow value. With
        // only five slow frames p95 would still read the fast value: 5 % of the window is inside p95
        double[] fast = Enumerable.Repeat(1000.0 / 120.0, 94).ToArray(), slow = Enumerable.Repeat(33.4, 6).ToArray();
        FrameSummary s = Run(5.0, fast.Concat(slow).ToArray());
        Assert.Equal(100, s.Frames);
        Assert.Equal(33.4, s.P95Ms, 6);
        Assert.Equal(33.4, s.P99Ms, 6);
        Assert.Equal(33.4, s.MaxMs, 6);
        Assert.Equal(8.3333, s.MedianMs, 3);
        Assert.Equal(6, s.Over20Ms);
        Assert.Equal(6, s.Over33Ms);
        FrameSummary five = Run(5.0, fast.Append(1000.0 / 120.0).Concat(Enumerable.Repeat(33.4, 5)).ToArray());
        Assert.Equal(8.3333, five.P95Ms, 3);
        Assert.Equal(33.4, five.P99Ms, 6);
    }

    [Fact]
    public void the_window_is_long_enough_seconds_or_full() {
        Assert.False(new FrameStats(1.0).Add(16.0));                  // 16 ms into a 1 s window
        Assert.Equal(63, Run(1.0, Enumerable.Repeat(16.0, 100).ToArray()).Frames);
        var full = new FrameStats(100.0, max_samples: 4);
        int n = 0;
        while (!full.Add(1.0)) { n++; Assert.True(n < 10); }
        Assert.Equal(4, n);                                           // the fifth call finds it full
        Assert.Equal(4, full.Summary().Frames);                       // and is not counted
        Assert.False(new FrameStats(0.0).Add(1.0));                   // a silly window reads as 0.1 s
    }

    [Fact]
    public void reset_starts_a_new_window() {
        var stats = new FrameStats(5.0);
        stats.Add(10.0); stats.Add(20.0);
        Assert.Equal(0.03, stats.Seconds, 9);
        stats.Reset();
        Assert.Equal(0, stats.Frames);
        Assert.False(stats.Summary().HasFrames);
        Assert.Equal("no frames", stats.Summary().Text);
        stats.Add(5.0);
        Assert.Equal(5.0, stats.Summary().MaxMs, 6);
    }

    [Fact]
    public void the_context_names_the_steady_state() {
        var wide = new FtContext(PolicyKind.Wide, true, new SizeI(2560, 1080), new SizeI(2560, 1080));
        Assert.Equal("wide 3d 2560x1080", wide.ToString());             // WsState.Name(PolicyKind.Wide)
        var boxed = new FtContext(PolicyKind.Pillarbox16x9, false, new SizeI(1080, 1080), new SizeI(1080, 607));
        Assert.Contains("pillarbox16x9 2d 1080x1080 (window 1080x607)", boxed.ToString());
        Assert.NotEqual(wide, wide with { Scene3D = false });
        Assert.NotEqual(wide, wide with { Window = new SizeI(2560, 1440) });
        Assert.Equal(wide, wide with { Window = new SizeI(2560, 1080) });
    }
}
