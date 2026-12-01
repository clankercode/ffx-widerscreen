using Xunit;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

public sealed class WindowResizeTests {
    [Theory]
    [InlineData(true, true, false, 0x16ca0000u, true)]
    [InlineData(true, true, false, 0x16cf0000u, true)]
    [InlineData(true, true, false, 0x96000000u, false)]
    [InlineData(true, true, false, 0x56ca0000u, false)]
    [InlineData(true, true, true, 0x16ca0000u, false)]
    [InlineData(false, true, false, 0x16ca0000u, false)]
    [InlineData(true, false, false, 0x16ca0000u, false)]
    public void Only_owned_windowed_mode_gets_resize_controls(bool full, bool fix, bool hosted, uint style, bool enabled) =>
        Assert.Equal(enabled, WindowResizePolicy.Enabled(full, fix, hosted, style));

    [Fact]
    public void Tracking_limits_include_nonclient_pixels() {
        var chrome = new SizeI(16, 39);
        Assert.Equal(new SizeI(656, 399), WindowResizePolicy.TrackSize(WindowResizePolicy.MinClient, chrome));
        Assert.Equal(new SizeI(8208, 8231), WindowResizePolicy.TrackSize(WindowResizePolicy.MaxClient, chrome));
    }

    [Fact]
    public void Take_uses_only_the_latest_size_and_consumes_it() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(1600, 900));
        pending.Offer(new SizeI(2560, 1080));
        Assert.True(pending.TryTake(new SizeI(1280, 720), out SizeI size));
        Assert.Equal(new SizeI(2560, 1080), size);
        Assert.False(pending.TryTake(new SizeI(1280, 720), out _));
    }

    [Fact]
    public void Invalid_messages_never_reach_the_renderer() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(1600, 1200));
        pending.Offer(SizeI.Zero);
        pending.Offer(new SizeI(8193, 1000));
        Assert.True(pending.TryTake(new SizeI(1280, 720), out SizeI size));
        Assert.Equal(new SizeI(1600, 1200), size);
    }

    [Fact]
    public void Drag_back_before_next_frame_needs_no_resize() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(2560, 1080));
        pending.Offer(new SizeI(1280, 720));
        Assert.False(pending.TryTake(new SizeI(1280, 720), out _));
    }

    [Fact]
    public void Policy_uses_next_size_when_crossing_aspect_threshold() {
        var scene = new PolicyInputs(SceneKind.Scene3D, false, false, false);
        var old = new SizeI(2560, 1080);
        var next = new SizeI(1600, 1200);
        Assert.Equal(PolicyKind.Pillarbox16x9, PolicyDecision.Decide(WsConfig.Default,
            WindowResizePolicy.PolicySize(old, next), scene, true).Kind);
        Assert.Equal(PolicyKind.Wide, PolicyDecision.Decide(WsConfig.Default,
            WindowResizePolicy.PolicySize(old, SizeI.Zero), scene, true).Kind);
    }
}
