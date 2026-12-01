using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class Wide3DMathTests {
    private static WsConfig cfg(int aspect = 1, int aw = 21, int ah = 9) => WsConfig.From(0, 0, 0, aspect, aw, ah, 0, true, false);

    [Fact]
    public void wide_target_is_the_window_or_the_custom_box() {
        Assert.Equal(new SizeI(2560, 1080), Wide3DMath.WideTarget(cfg(), new SizeI(2560, 1080)));
        Assert.Equal(new SizeI(3360, 1440), Wide3DMath.WideTarget(cfg(aspect: 2), new SizeI(5120, 1440)));
        Assert.Equal(SizeI.Zero, Wide3DMath.WideTarget(cfg(), SizeI.Zero));
    }

    [Fact]
    public void camera_aspect_is_the_stock_formula_with_the_target_aspect() {
        float a = 4f / 3f;
        // stock: a * 3/4 * 16/9 with the f64 16/9 widened from f32
        Assert.Equal((float)(a * 3.0 * 0.25 * Coordinates.GameSixteenByNine), Wide3DMath.CameraAspect(a, (float)Coordinates.GameSixteenByNine));
        Assert.Equal(2560f / 1080f, Wide3DMath.CameraAspect(a, 2560f / 1080f), 5);
        Assert.Equal(5120f / 1440f, Wide3DMath.CameraAspect(a, 5120f / 1440f), 5);
    }

    [Theory]
    // window, the stock pillarbox measured live in step 2 (research 2026-12-02-widerscreen-step2.md section 4):
    // picture x 320..2239 at 2560x1080, x 200..1798 at 2000x900 (the game's truncation loses a column), bars 1280 at 5120
    [InlineData(2560, 1080, 320, 1920)]
    [InlineData(2000, 900, 200, 1599)]
    [InlineData(5120, 1440, 1280, 2560)]
    public void stock_output_rect_matches_the_games_pillarbox(int w, int h, int x, int bw) {
        Assert.Equal(new RectI(x, 0, bw, h), Wide3DMath.StockOutputRect(new SizeI(w, h)));
    }

    [Fact]
    public void output_rect_fills_the_window_when_the_aspect_is_the_windows() {
        var win = new SizeI(2560, 1080);
        Assert.Equal(new RectI(0, 0, 2560, 1080), Wide3DMath.OutputRect(win, Wide3DMath.Ratio(win)));
        Assert.Equal(new RectI(0, 0, 1920, 1080), Wide3DMath.StockOutputRect(new SizeI(1920, 1080)));
    }

    [Fact]
    public void custom_box_output_is_centred() {
        var win = new SizeI(5120, 1440);
        RectI r = Wide3DMath.OutputRect(win, Wide3DMath.Ratio(new SizeI(3360, 1440)));
        Assert.Equal(880, r.X);
        Assert.InRange(r.W, 3359, 3360);
    }
}

public class PolicyDebouncerTests {
    private static readonly PolicyDecision WIDE = new(PolicyKind.Wide, PolicyReason.Wide3D);
    private static readonly PolicyDecision PRE = new(PolicyKind.Pillarbox16x9, PolicyReason.PreRenderedRoom);
    private static readonly PolicyDecision MOVIE = new(PolicyKind.Pillarbox16x9, PolicyReason.Movie);
    private static readonly PolicyInputs MAP = new(SceneKind.Scene3D, false, false, false, MapPresent: true);
    private static readonly PolicyInputs NO_MAP = new(SceneKind.PreRendered, false, false, false, MapPresent: false);
    private static readonly PolicyInputs ROOM_2D = new(SceneKind.PreRendered, false, false, false, MapPresent: true);

    [Fact]
    public void first_wide_applies_at_once() {
        var d = new PolicyDebouncer(10);
        Assert.True(d.Step(WIDE, MAP));
        Assert.Equal(WIDE, d.Applied);
    }

    [Fact]
    public void a_map_change_dip_never_refits() {
        var d = new PolicyDebouncer(10);
        d.Step(WIDE, MAP);
        for (int i = 0; i < 9; i++) { Assert.False(d.Step(PRE, NO_MAP)); }
        Assert.Equal(WIDE, d.Applied);
        Assert.False(d.Step(WIDE, MAP));                  // next 3D map: still wide, no re-fit
        Assert.Equal(0, d.HeldFrames);
    }

    [Fact]
    public void the_new_map_being_2d_ends_the_hold_at_once() {
        var d = new PolicyDebouncer(10);
        d.Step(WIDE, MAP);
        Assert.False(d.Step(PRE, NO_MAP));
        Assert.True(d.Step(PRE, ROOM_2D));
        Assert.Equal(PRE, d.Applied);
    }

    [Fact]
    public void the_hold_is_capped() {
        var d = new PolicyDebouncer(3);
        d.Step(WIDE, MAP);
        Assert.False(d.Step(PRE, NO_MAP));
        Assert.False(d.Step(PRE, NO_MAP));
        Assert.True(d.Step(PRE, NO_MAP));
    }

    [Fact]
    public void other_reasons_apply_at_once() {
        var d = new PolicyDebouncer(10);
        d.Step(WIDE, MAP);
        Assert.True(d.Step(MOVIE, MAP with { Movie = true }));
        Assert.True(d.Step(WIDE, MAP));
    }

    [Fact]
    public void reason_only_change_updates_without_refit() {
        var d = new PolicyDebouncer(10);
        Assert.False(d.Step(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.NotWiderThan16x9), MAP));
        Assert.False(d.Step(PRE, ROOM_2D));
        Assert.Equal(PRE, d.Applied);
    }

    [Fact]
    public void wide_to_pillarbox_from_a_loaded_2d_room_is_not_held() {
        var d = new PolicyDebouncer(10);
        d.Step(WIDE, MAP);
        Assert.True(d.Step(PRE, ROOM_2D));
    }
}

public class Wide3DPolicyTests {
    [Fact]
    public void fix_off_pillarboxes_with_its_own_reason() {
        WsConfig c = WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false, fix_wide3d: false);
        PolicyDecision d = PolicyDecision.Decide(c, new SizeI(2560, 1080), new PolicyInputs(SceneKind.Scene3D, false, false, false), true);
        Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.Wide3DFixOff), d);
        Assert.Equal("fix_wide3d_off", WsState.Name(d.Reason));
    }

    [Fact]
    public void dependency_only_wins_over_fix_off() {
        WsConfig c = WsConfig.From(1, 0, 0, 1, 21, 9, 0, true, false, fix_wide3d: false);
        Assert.Equal(PolicyReason.DependencyOnly,
                     PolicyDecision.Decide(c, new SizeI(2560, 1080), new PolicyInputs(SceneKind.Scene3D, false, false, false), true).Reason);
    }

    [Fact]
    public void wide3d_default_on() {
        Assert.True(WsConfig.Default.FixWide3D);
        Assert.True(WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false).FixWide3D);
    }

    [Fact]
    public void state_carries_the_applied_decision() {
        WsConfig c = WsConfig.From(0, 2560, 1080, 1, 21, 9, 0, true, false);
        var win = new SizeI(2560, 1080);
        WiderscreenState s = WsState.Build(1, c, win, win, win, new PolicyInputs(SceneKind.PreRendered, false, false, false, false),
                                           new PolicyDecision(PolicyKind.Wide, PolicyReason.Wide3D), ResolutionSource.Override);
        Assert.Equal(PolicyKind.Wide, s.Policy);
        Assert.Equal(new RectI(0, 0, 2560, 1080), s.UiRegion);
    }
}
