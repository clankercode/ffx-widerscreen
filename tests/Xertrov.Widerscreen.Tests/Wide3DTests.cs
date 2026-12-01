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
    public void a_custom_aspect_wider_than_the_window_gives_the_window() {
        // 32:9 in 2560x1080: a 2560x720 target would hit the copy's letterbox branch (k = r * 0.5625 = 1.333):
        // drawn 1440 high at y -180. The window instead: the copy fills it.
        var win = new SizeI(2560, 1080);
        WsConfig c = cfg(2, 32, 9);
        Assert.Equal(win, Wide3DMath.WideTarget(c, win));
        Assert.Equal(new RectI(0, 0, 2560, 1080), Coordinates.OutputViewport(win, Wide3DMath.SlotAspect(c, win, PolicyKind.Wide)));
        // what the unclamped target would have given
        Assert.Equal(new RectI(0, -180, 2560, 1440), Coordinates.OutputViewport(win, Wide3DMath.Ratio(new SizeI(2560, 720))));
    }

    [Fact]
    public void camera_aspect_is_the_stock_formula_with_the_target_aspect() {
        float a = 4f / 3f;
        // stock: a * 3/4 * 16/9 with the f64 16/9 widened from f32
        Assert.Equal((float)(a * 3.0 * 0.25 * Coordinates.GameSixteenByNine), Wide3DMath.CameraAspect(a, (float)Coordinates.GameSixteenByNine));
        Assert.Equal(2560f / 1080f, Wide3DMath.CameraAspect(a, 2560f / 1080f), 5);
        Assert.Equal(5120f / 1440f, Wide3DMath.CameraAspect(a, 5120f / 1440f), 5);
    }

    [Fact]
    public void camera_aspect_keeps_the_frustum_aspect() {
        // review M3: a != 4/3 must scale the result (the stock formula's a * 3/4); every other test passes a = 4/3
        Assert.Equal(0.75f * 2560f / 1080f, Wide3DMath.CameraAspect(1f, 2560f / 1080f), 5);
        Assert.Equal(2f * 0.75f * 5120f / 1440f, Wide3DMath.CameraAspect(2f, 5120f / 1440f), 5);
        // stock at a = 1 against f64 0x00b43d68: f32(1 * 3.0 * 0.25 * 1.7777777910232544)
        Assert.Equal((float)(3.0 * 0.25 * Coordinates.GameSixteenByNine), Wide3DMath.CameraAspect(1f, (float)Coordinates.GameSixteenByNine));
        Assert.Equal(1.3333334f, Wide3DMath.CameraAspect(1f, (float)Coordinates.GameSixteenByNine));
    }

    [Fact]
    public void ratio_is_the_f32_quotient_the_copy_compares() {
        // f32(W) / f32(H) in single precision, not a double quotient rounded: the copy's fucomp needs bit equality
        Assert.Equal(2560f / 1080f, Wide3DMath.Ratio(new SizeI(2560, 1080)));
        Assert.Equal(5120f / 1440f, Wide3DMath.Ratio(new SizeI(5120, 1440)));
        Assert.Equal(0f, Wide3DMath.Ratio(SizeI.Zero));
    }

    [Fact]
    public void the_stock_16x9_rect_is_the_output_viewport() {
        // the Iggy hook passes Coordinates.OutputViewport (step 2 fix round; 2000x900 -> 1599 wide, measured)
        Assert.Equal(new RectI(320, 0, 1920, 1080), Coordinates.OutputViewport(new SizeI(2560, 1080)));
        Assert.Equal(new RectI(1280, 0, 2560, 1440), Coordinates.OutputViewport(new SizeI(5120, 1440)));
    }

    [Fact]
    public void the_slot_aware_viewport_follows_the_slot_the_hook_writes() {
        var win = new SizeI(2560, 1080);
        // the slot is the window's own f32 ratio: the copy fills the window
        Assert.Equal(new RectI(0, 0, 2560, 1080), Coordinates.OutputViewport(win, Wide3DMath.Ratio(win)));
        // stock slot: the 1-argument form
        Assert.Equal(Coordinates.OutputViewport(win), Coordinates.OutputViewport(win, Wide3DMath.SIXTEEN_BY_NINE_F32));
        // custom 2:1 at 2560x1080: target 2160x1080, k = f32(2 / r), x = trunc((1 - k) * 2560 * 0.5)
        float slot = Wide3DMath.Ratio(new SizeI(2160, 1080));
        float k = (float)((double)slot * (1.0 / (2560f / 1080f)));
        var want = new RectI((int)((1.0 - k) * 2560f * 0.5), 0, (int)((double)k * 2560f), 1080);
        Assert.Equal(want, Coordinates.OutputViewport(win, slot));
        Assert.Equal(2160, want.W);
        Assert.Equal(200, want.X);
    }

    [Fact]
    public void the_narrower_branch_ignores_the_slot() {
        // window narrower than the slot: k = f32(r * 0.5625) whatever the slot holds (f64 0x00b47c90)
        var win = new SizeI(1600, 1200);
        Assert.Equal(Coordinates.OutputViewport(win), Coordinates.OutputViewport(win, 3f));
        Assert.Equal(new RectI(0, 150, 1600, 900), Coordinates.OutputViewport(win, 3f));
    }

    [Fact]
    public void slot_aspect_is_the_wide_target_ratio_only_while_wide() {
        var win = new SizeI(2560, 1080);
        Assert.Equal(Wide3DMath.Ratio(win), Wide3DMath.SlotAspect(cfg(), win, PolicyKind.Wide));
        Assert.Equal(Wide3DMath.Ratio(new SizeI(2160, 1080)), Wide3DMath.SlotAspect(cfg(2, 2, 1), win, PolicyKind.Wide));
        Assert.Equal(Wide3DMath.SIXTEEN_BY_NINE_F32, Wide3DMath.SlotAspect(cfg(), win, PolicyKind.Pillarbox16x9));
        Assert.Equal(Wide3DMath.SIXTEEN_BY_NINE_F32, Wide3DMath.SlotAspect(cfg(), SizeI.Zero, PolicyKind.Wide));
    }
}

public class WideRefitTests {
    private static readonly SizeI WIN = new(2560, 1080);
    private static readonly SizeI CUSTOM_2x1 = new(2160, 1080);

    [Fact]
    public void an_aspect_change_while_wide_refits() {
        // render.aspect window -> custom 2:1 at 2560x1080: the scene target is still the window
        SizeI want = Wide3DMath.WideTarget(WsConfig.From(0, 0, 0, 2, 2, 1, 0, true, false), WIN);
        Assert.Equal(CUSTOM_2x1, want);
        Assert.True(WideRefit.Needed(PolicyKind.Wide, want, WIN, WIN));
        // and back to window
        Assert.True(WideRefit.Needed(PolicyKind.Wide, WIN, CUSTOM_2x1, CUSTOM_2x1));
    }

    [Fact]
    public void no_refit_when_the_target_already_matches() {
        Assert.False(WideRefit.Needed(PolicyKind.Wide, WIN, WIN, SizeI.Zero));
    }

    [Fact]
    public void no_refit_while_pillarboxed() {
        // the aspect setting matters only for the wide target; pillarboxed scenes keep the 16:9 fit
        Assert.False(WideRefit.Needed(PolicyKind.Pillarbox16x9, CUSTOM_2x1, new SizeI(1920, 1080), SizeI.Zero));
    }

    [Fact]
    public void a_refit_that_did_not_take_is_not_retried_every_update() {
        // re-fitted for 2160x1080 but the scene still holds the window size (no scene yet, hook bypassed)
        Assert.False(WideRefit.Needed(PolicyKind.Wide, CUSTOM_2x1, WIN, CUSTOM_2x1));
        Assert.False(WideRefit.Needed(PolicyKind.Wide, SizeI.Zero, WIN, SizeI.Zero));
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
    public void other_reasons_apply_at_once_while_no_map_is_present() {
        // review M3: the hold covers only the pre-rendered dip; a movie or a loading screen that starts during a
        // 3D -> 3D change applies at once even though no map is present
        PolicyDecision loading = new(PolicyKind.Pillarbox16x9, PolicyReason.LoadingScreen);
        var d = new PolicyDebouncer(10);
        d.Step(WIDE, MAP);
        Assert.True(d.Step(MOVIE, NO_MAP with { Movie = true }));
        Assert.Equal(MOVIE, d.Applied);
        var e = new PolicyDebouncer(10);
        e.Step(WIDE, MAP);
        Assert.True(e.Step(loading, NO_MAP with { Loading = true }));
        Assert.False(PolicyDebouncer.IsTransit(loading, NO_MAP));
        Assert.True(PolicyDebouncer.IsTransit(PRE, NO_MAP));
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

    [Fact]
    public void wide_state_reports_the_copy_filling_the_window() {
        // review M1: while wide the slot holds the target's aspect, so the copy is the whole window, not (320,0,1920,1080)
        WsConfig c = WsConfig.From(0, 2560, 1080, 1, 21, 9, 0, true, false);
        var win = new SizeI(2560, 1080);
        var inp = new PolicyInputs(SceneKind.Scene3D, false, false, false);
        WiderscreenState wide = WsState.Build(1, c, win, win, win, inp, new PolicyDecision(PolicyKind.Wide, PolicyReason.Wide3D), ResolutionSource.Override);
        Assert.Equal(new RectI(0, 0, 2560, 1080), wide.OutputViewport);
        WiderscreenState pillar = WsState.Build(1, c, win, win, new SizeI(1920, 1080), inp,
                                                new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.Movie), ResolutionSource.Override);
        Assert.Equal(new RectI(320, 0, 1920, 1080), pillar.OutputViewport);
    }

    [Fact]
    public void custom_wide_ui_region_is_the_copy_rect() {
        // custom 2:1 at 2560x1080: the UI region is where the copy puts the 2160x1080 target, by the game's maths
        WsConfig c = WsConfig.From(0, 2560, 1080, 2, 2, 1, 0, true, false);
        var win = new SizeI(2560, 1080);
        WiderscreenState s = WsState.Build(1, c, win, win, new SizeI(2160, 1080), new PolicyInputs(SceneKind.Scene3D, false, false, false),
                                           new PolicyDecision(PolicyKind.Wide, PolicyReason.Wide3D), ResolutionSource.Override);
        Assert.Equal(new RectI(200, 0, 2160, 1080), s.UiRegion);
        Assert.Equal(s.OutputViewport, s.UiRegion);
    }
}
