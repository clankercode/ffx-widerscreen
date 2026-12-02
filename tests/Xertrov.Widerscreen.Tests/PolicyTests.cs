using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class ConfigTests {
    [Fact]
    public void normalises_raw_values() {
        WsConfig c = WsConfig.From(7, 99999, 100, -3, 0, 500, 9, true, false);
        Assert.Equal(WiderscreenMode.Full, c.Mode);
        Assert.Equal(WsConfig.SIZE_MAX, c.RenderWidth);
        Assert.Equal(WsConfig.SIZE_MIN, c.RenderHeight);
        Assert.Equal(AspectSetting.Window, c.Aspect);
        Assert.Equal(1, c.AspectW);
        Assert.Equal(100, c.AspectH);
        Assert.Equal(UiAnchorMode.Edges, c.AnchorMode);
    }

    [Fact]
    public void zero_size_means_the_games() {
        WsConfig c = WsConfig.From(1, 0, -5, 0, 21, 9, 1, true, true);
        Assert.Equal(WiderscreenMode.DependencyOnly, c.Mode);
        Assert.Equal(0, c.RenderWidth);
        Assert.Equal(0, c.RenderHeight);
        Assert.Equal(AspectSetting.SixteenByNine, c.Aspect);
        Assert.Equal(UiAnchorMode.Centre16x9, c.AnchorMode);
    }
}

public class ResolutionPlanTests {
    private static readonly SizeI GAME = new(1280, 720);
    private static WsConfig cfg(int w, int h, int mode = 0, bool fix = true) => WsConfig.From(mode, w, h, 1, 21, 9, 0, fix, false);

    [Fact]
    public void applies_the_override() {
        ResolutionPlan p = ResolutionPlan.For(cfg(2560, 1080), GAME);
        Assert.True(p.Apply);
        Assert.Equal(new SizeI(2560, 1080), p.Size);
    }

    [Fact]
    public void odd_sizes_pass_through() {
        Assert.Equal(new SizeI(2000, 900), ResolutionPlan.For(cfg(2000, 900), GAME).Size);
    }

    [Fact]
    public void dependency_only_applies_nothing() {
        ResolutionPlan p = ResolutionPlan.For(cfg(2560, 1080, mode: 1), GAME);
        Assert.False(p.Apply);
        Assert.Equal(GAME, p.Size);
    }

    [Fact]
    public void fix_off_applies_nothing() {
        Assert.False(ResolutionPlan.For(cfg(2560, 1080, fix: false), GAME).Apply);
    }

    [Fact]
    public void zero_by_zero_keeps_the_games() {
        Assert.False(ResolutionPlan.For(cfg(0, 0), GAME).Apply);
    }

    [Fact]
    public void one_side_zero_keeps_that_side() {
        ResolutionPlan p = ResolutionPlan.For(cfg(1720, 0), GAME);
        Assert.True(p.Apply);
        Assert.Equal(new SizeI(1720, 720), p.Size);
    }
}

public class PolicyTests {
    private static readonly SizeI WIDE = new(2560, 1080);
    private static readonly PolicyInputs FIELD3D = new(SceneKind.Scene3D, false, false, false);

    private static WsConfig cfg(int mode = 0, int aspect = 1, int aw = 21, int ah = 9) =>
        WsConfig.From(mode, 0, 0, aspect, aw, ah, 0, true, false);

    [Fact]
    public void dependency_only_first() {
        Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.DependencyOnly),
                     PolicyDecision.Decide(cfg(mode: 1), WIDE, FIELD3D, true));
    }

    [Fact]
    public void aspect_16x9_pillarboxes() {
        Assert.Equal(PolicyReason.AspectSetting16x9, PolicyDecision.Decide(cfg(aspect: 0), WIDE, FIELD3D, true).Reason);
    }

    [Fact]
    public void a_16x9_window_has_nothing_to_widen() {
        Assert.Equal(PolicyReason.NotWiderThan16x9, PolicyDecision.Decide(cfg(), new SizeI(1920, 1080), FIELD3D, true).Reason);
    }

    [Fact]
    public void custom_4x3_in_a_wide_window_uses_full_height_without_stretching() {
        WsConfig custom = cfg(aspect: 2, aw: 4, ah: 3);
        PolicyDecision d = PolicyDecision.Decide(custom, WIDE, FIELD3D, true);
        Assert.Equal("tall", WsState.Name(d.Kind));
        Assert.Equal(new RectI(560, 0, 1440, 1080), WsState.OutputViewport(custom, WIDE, d.Kind));
        Assert.Equal(PolicyKind.Wide, PolicyDecision.Decide(cfg(aspect: 2, aw: 21, ah: 9), WIDE, FIELD3D, true).Kind);
    }

    [Fact]
    public void custom_aspect_on_a_16x9_window_has_nothing_to_widen() {
        // the custom aspect is wider than 16:9, but the window is not: the window check decides
        Assert.Equal(PolicyReason.NotWiderThan16x9,
                     PolicyDecision.Decide(cfg(aspect: 2, aw: 21, ah: 9), new SizeI(1920, 1080), FIELD3D, true).Reason);
    }

    [Theory]
    [InlineData(SceneKind.PreRendered, false, false, false, PolicyReason.PreRenderedRoom)]
    [InlineData(SceneKind.Unknown, false, false, false, PolicyReason.PreRenderedRoom)]
    [InlineData(SceneKind.Scene3D, true, false, false, PolicyReason.Movie)]
    [InlineData(SceneKind.Scene3D, false, true, false, PolicyReason.SphereGrid)]
    [InlineData(SceneKind.Scene3D, false, false, true, PolicyReason.LoadingScreen)]
    [InlineData(SceneKind.PreRendered, true, true, true, PolicyReason.LoadingScreen)]   // loading wins
    public void pillarbox_cases(SceneKind scene, bool movie, bool grid, bool loading, PolicyReason reason) {
        PolicyDecision d = PolicyDecision.Decide(cfg(), WIDE, new PolicyInputs(scene, movie, grid, loading), true);
        Assert.Equal(PolicyKind.Pillarbox16x9, d.Kind);
        Assert.Equal(reason, d.Reason);
    }

    [Fact]
    public void wide_3d_when_allowed() {
        Assert.Equal(new PolicyDecision(PolicyKind.Wide, PolicyReason.Wide3D), PolicyDecision.Decide(cfg(), WIDE, FIELD3D, true));
    }

    [Theory]
    [InlineData(1440, 1080, 1.3333333333333333, 1.259071)]
    [InlineData(1080, 1080, 1.7777777777777778, 1.541582)]
    [InlineData(1080, 1920, 3.1604938271604937, 2.091656)]
    public void tall_window_fills_the_output_and_retains_horizontal_framing(int w, int h, double k, double fovy) {
        SizeI size = new(w, h);
        PolicyDecision decision = PolicyDecision.Decide(cfg(), size, FIELD3D, true);
        Assert.Equal("tall", WsState.Name(decision.Kind));
        Assert.Equal(size, Wide3DMath.WideTarget(cfg(), size));
        Assert.Equal(new RectI(0, 0, w, h), WsState.OutputViewport(cfg(), size, decision.Kind));
        Assert.Equal(k, Wide3DMath.TallScale(size), 6);
        Assert.Equal(fovy, Wide3DMath.VerticalFov(1f, Wide3DMath.TallScale(size)), 6);
    }

    [Fact]
    public void hooks_missing_means_no_wide_3d() {
        Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.WideNotAvailable),
                     PolicyDecision.Decide(cfg(), WIDE, FIELD3D, false));
    }
}

public class StateTests {
    private static readonly WsConfig CFG = WsConfig.From(0, 2560, 1080, 1, 21, 9, 0, true, false);
    private static readonly PolicyInputs FIELD3D = new(SceneKind.Scene3D, false, false, false);

    [Fact]
    public void monitor_source_requires_a_matching_monitor_pick_without_an_override() {
        SizeI native = new(2560, 1440), other = new(1920, 1080);
        Assert.Equal(ResolutionSource.Monitor, WsState.Source(SizeI.Zero, native, native));
        Assert.Equal(ResolutionSource.Game, WsState.Source(SizeI.Zero, other, native));
        Assert.Equal(ResolutionSource.Override, WsState.Source(native, native, native));
        Assert.Equal(ResolutionSource.OverrideNotApplied, WsState.Source(other, native, native));
    }

    [Fact]
    public void a_frame_resize_and_the_next_game_update_publish_one_change() {
        var old = WiderscreenState.Initial;
        var resized = old with { Render = new SizeI(1920, 1080) };
        StateChange change = Assert.IsType<StateChange>(WsState.Change(old, resized));
        Assert.True(change.Resized);
        Assert.Equal(old.Sequence + 1, change.New.Sequence);
        Assert.Null(WsState.Change(change.New, resized));
    }

    [Fact]
    public void pillarboxed_state_has_the_box_as_ui_region() {
        WiderscreenState s = WsState.Build(1, CFG, new SizeI(2560, 1080), new SizeI(2560, 1080), new SizeI(1920, 1080),
                                           FIELD3D, false, ResolutionSource.Override);
        Assert.Equal(new RectI(320, 0, 1920, 1080), s.Box16x9);
        Assert.Equal(s.Box16x9, s.UiRegion);
        Assert.Equal(PolicyReason.WideNotAvailable, s.Reason);
    }

    [Fact]
    public void wide_state_has_the_whole_screen_or_the_custom_box() {
        var render = new SizeI(5120, 1440);
        WiderscreenState s = WsState.Build(1, CFG, render, render, render, FIELD3D, true, ResolutionSource.Override);
        Assert.Equal(new RectI(0, 0, 5120, 1440), s.UiRegion);
        WsConfig custom = CFG with { Aspect = AspectSetting.Custom };
        WiderscreenState c = WsState.Build(1, custom, render, render, render, FIELD3D, true, ResolutionSource.Override);
        Assert.Equal(new RectI(880, 0, 3360, 1440), c.UiRegion);
    }

    [Fact]
    public void state_carries_the_output_viewport_of_the_window() {
        var size = new SizeI(3440, 1440);
        WiderscreenState s = WsState.Build(1, CFG, size, size, new SizeI(2560, 1440), FIELD3D, false, ResolutionSource.Override);
        Assert.Equal(new RectI(440, 0, 2560, 1440), s.Box16x9);
        Assert.Equal(new RectI(440, 0, 2559, 1440), s.OutputViewport);
    }

    [Fact]
    public void source_is_override_only_while_the_window_is_that_size() {
        var want = new SizeI(2560, 1080);
        Assert.Equal(ResolutionSource.Game, WsState.Source(SizeI.Zero, new SizeI(1280, 720)));
        Assert.Equal(ResolutionSource.Override, WsState.Source(want, want));
        Assert.Equal(ResolutionSource.OverrideNotApplied, WsState.Source(want, new SizeI(1280, 720)));  // hook missing / resized
    }

    [Fact]
    public void readout_says_when_the_override_is_not_applied() {
        WiderscreenState s = WsState.Build(1, CFG, new SizeI(1280, 720), new SizeI(1280, 720), new SizeI(1280, 720), FIELD3D, false,
                                           ResolutionSource.OverrideNotApplied);
        Assert.Contains("render 1280x720 (override NOT applied)", WsState.Readout(s, CFG));
    }

    [Fact]
    public void same_content_ignores_the_sequence() {
        WiderscreenState a = WsState.Build(1, CFG, new SizeI(2560, 1080), new SizeI(2560, 1080), new SizeI(1920, 1080), FIELD3D, false, ResolutionSource.Override);
        WiderscreenState b = a with { Sequence = 9 };
        Assert.True(WsState.SameContent(a, b));
        Assert.False(WsState.SameContent(a, a with { Scene = SceneKind.PreRendered }));
    }

    [Fact]
    public void state_change_flags() {
        WiderscreenState a = WsState.Build(1, CFG, new SizeI(2560, 1080), new SizeI(2560, 1080), new SizeI(1920, 1080), FIELD3D, false, ResolutionSource.Override);
        WiderscreenState b = a with { Sequence = 2, Scene = SceneKind.PreRendered, Reason = PolicyReason.PreRenderedRoom };
        var ch = new StateChange { Old = a, New = b };
        Assert.False(ch.Resized);
        Assert.True(ch.PolicyChanged);
        Assert.True(ch.SceneChanged);
        Assert.True(new StateChange { Old = a, New = a with { Render = new SizeI(1, 1) } }.Resized);
    }

    [Fact]
    public void readout_names_size_policy_and_reason() {
        WiderscreenState s = WsState.Build(3, CFG, new SizeI(2560, 1080), new SizeI(2560, 1080), new SizeI(1920, 1080), FIELD3D, false, ResolutionSource.Override);
        string r = WsState.Readout(s, CFG);
        Assert.Contains("render 2560x1080 (override)", r);
        Assert.Contains("scene target 1920x1080", r);
        Assert.Contains("box 1920x1080+320+0", r);
        Assert.Contains("output 1920x1080+320+0", r);
        Assert.Contains("policy pillarbox16x9 (wide_not_available)", r);
        Assert.Contains("scene 3d", r);
    }
}

public class ApiTests {
    [Fact]
    public void thirty_six_unique_group_ids() {
        // 29 in API 1.0; battle.info, battle.simple_help, system.autosave_icon added in 1.2, at the end (indices are stable)
        Assert.Equal(36, UiGroups.All.Count);
        Assert.Equal(36, UiGroups.All.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(UiGroups.Other, UiGroups.All[28]);
        Assert.All(UiGroups.All, id => Assert.Matches("^[a-z0-9_]+(\\.[a-z0-9_]+)?$", id));
        Assert.True(UiGroups.IsKnown("battle.party_hp"));
        Assert.False(UiGroups.IsKnown("battle.PARTY_HP"));
    }

    [Fact]
    public void api_version_text_matches() {
        Assert.Equal(ApiVersion.Text, $"{ApiVersion.Major}.{ApiVersion.Minor}");
    }

    [Fact]
    public void initial_state_is_empty_pillarbox() {
        Assert.Equal(PolicyKind.Pillarbox16x9, WiderscreenState.Initial.Policy);
        Assert.Equal(PolicyReason.Unknown, WiderscreenState.Initial.Reason);
        Assert.True(WiderscreenState.Initial.Render.IsEmpty);
        Assert.Equal(ResolutionSource.Game, WiderscreenState.Initial.ResolutionSource);
        Assert.Equal(new WiderscreenState(), WiderscreenState.Initial);
    }

    [Fact]
    public void growable_public_records_have_no_positional_constructor_or_deconstruct() {
        // additive-only rule (M2): a field added in 1.x must not change a constructor or Deconstruct signature
        foreach (Type t in new[] { typeof(WiderscreenState), typeof(ScreenLayout), typeof(StateChange) }) {
            Assert.DoesNotContain(t.GetConstructors(), c => c.GetParameters().Length > 0 && c.GetParameters()[0].ParameterType != t);
            Assert.Null(t.GetMethod("Deconstruct"));
        }
    }
}
