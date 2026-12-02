using Xunit;
using Xertrov.Widerscreen;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

public class SpreadMathTests {
    [Theory]
    [InlineData(0, 2560, 0.75f)]
    [InlineData(1, 2560, 0.75f)]
    [InlineData(2, 2560, 0.74242424f)]
    [InlineData(1, 2880, 0.6875f)]
    [InlineData(2, 2880, 0.68181818f)]
    [InlineData(1, 3840, 0.5f)]
    [InlineData(2, 3840, 0.5f)]
    public void dev_curve_changes_only_wide_auto_spread(int curve, int width, float spread) {
        var cfg = WsConfig.Default with { UiSpreadCurve = curve };
        Assert.Equal(spread, SpreadMath.Effective(cfg, new SizeI(width, 1080)), 6);
        var tall = new SizeI(1440, 1080);
        Assert.Equal(SpreadMath.Effective(WsConfig.Default, tall), SpreadMath.Effective(cfg, tall));
        Assert.Equal(0.3f, SpreadMath.Effective(cfg with { UiSpreadAuto = false, UiSpread = 0.3f }, tall));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(8, 0, 2560)]
    [InlineData(8, 2, 3200)]
    [InlineData(8, 4, 3840)]
    [InlineData(8, 6, 3200)]
    [InlineData(8, 8, 2560)]
    public void aspect_sweep_eases_client_width_at_fixed_height(float period, double elapsed, int width) =>
        Assert.Equal(width, AspectSweep.Width(1080, period, elapsed));

    [Fact]
    public void centre_anchoring_disables_the_dev_sweep() => Assert.Equal(0f,
        SpreadMath.Effective(WsConfig.Default with { AnchorMode = UiAnchorMode.Centre16x9, UiSpreadSweepSeconds = 6 }, W21, 3));

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(1.5, 0.5f)]
    [InlineData(3, 1f)]
    [InlineData(4.5, 0.5f)]
    [InlineData(6, 0f)]
    [InlineData(9, 1f)]
    [InlineData(0.75, 0.14644661f)]
    [InlineData(5.25, 0.14644661f)]
    public void dev_sweep_repeats_an_eased_round_trip(double elapsed, float expected) {
        var config = WsConfig.Default with { UiSpreadSweepSeconds = 6f };
        Assert.Equal(expected, SpreadMath.Effective(config, W21, elapsed), 6);
        Assert.Equal(expected, SpreadMath.Effective(config with { UiSpreadAuto = false, UiSpread = 0.2f }, W21, elapsed), 6);
    }

    private static WsConfig cfg(float spread = 1f, int anchor = 0, bool auto = false, float a21 = 0.75f, float a32 = 0.5f) =>
        WsConfig.From(0, 0, 0, 1, 21, 9, anchor, true, false, ui_spread: spread, ui_spread_auto: auto,
                      ui_spread_21x9: a21, ui_spread_32x9: a32);
    private static readonly SizeI W21 = new(2560, 1080);

    [Theory]
    [InlineData(1440, 1080, 0.75f, 0.742424f)]
    [InlineData(1080, 1080, 0.5625f, 0.581f)]
    [InlineData(1080, 1920, 0.5625f, 0.5f)]
    public void tall_targets_use_band_pixels_and_reciprocal_spread(int width, int height, float ppu, float spread) {
        SizeI size = new(width, height);
        Assert.Equal(ppu, SpreadMath.PixelsPerUnit(size));
        Assert.InRange(SpreadMath.Effective(WsConfig.Default, size), spread - 0.005f, spread + 0.005f);
    }

    [Fact]
    public void spread_defaults_to_one_and_clamps() {
        Assert.Equal(1f, WsConfig.Default.UiSpread);
        Assert.Equal(1f, cfg().UiSpread);
        Assert.Equal(0f, cfg(-3f).UiSpread);
        Assert.Equal(1f, cfg(7f).UiSpread);
        Assert.Equal(1f, cfg(float.NaN).UiSpread);
        Assert.Equal(0.5f, cfg(0.5f).UiSpread);
    }

    [Fact]
    public void centre16x9_means_t_zero() {
        Assert.Equal(1f, SpreadMath.Effective(cfg(1f, 0), W21));
        Assert.Equal(0f, SpreadMath.Effective(cfg(1f, 1), W21));
        Assert.Equal(0.25f, SpreadMath.Effective(cfg(0.25f, 0), W21));
        Assert.Equal(0f, SpreadMath.Effective(cfg(1f, 1, auto: true), W21));
    }

    [Fact]
    public void auto_is_the_default_with_max_s_ends() {
        Assert.True(WsConfig.Default.UiSpreadAuto);
        Assert.Equal(0.75f, WsConfig.Default.UiSpread21x9);
        Assert.Equal(0.5f, WsConfig.Default.UiSpread32x9);
        WsConfig d = WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false);
        Assert.True(d.UiSpreadAuto);
        Assert.Equal(0.75f, d.UiSpread21x9);
        Assert.Equal(0.5f, d.UiSpread32x9);
    }

    [Theory]
    [InlineData(2520, 1080, 0.75)]            // exactly 21:9
    [InlineData(2560, 1080, 0.75)]            // 64:27
    [InlineData(3440, 1440, 0.75)]            // 43:18, the other common 21:9 mode
    [InlineData(5120, 1440, 0.5)]             // exactly 32:9
    [InlineData(2000, 1080, 0.75)]            // narrower than 21:9: held
    [InlineData(7680, 1440, 0.5)]             // wider than 32:9: held
    [InlineData(1920, 1080, 0.75)]            // 16:9 (the shift is 0 there anyway: no extent)
    public void auto_eases_from_21x9_to_32x9_and_holds_outside(int w, int h, double want) =>
        Assert.Equal(want, SpreadMath.Effective(cfg(1f, auto: true), new SizeI(w, h)), 5);

    [Fact]
    public void auto_eases_in_aspect_and_uses_the_settings() {
        double start = 43.0 / 18;
        double mid = (start + SpreadMath.ASPECT_32X9) / 2;
        Assert.Equal(0.7109375f, SpreadMath.Auto((start + mid) / 2, 0.75f, 0.5f));
        Assert.Equal(0.625, SpreadMath.Auto(mid, 0.75f, 0.5f), 5);
        Assert.Equal(0.66f, SpreadMath.Effective(cfg(auto: true, a21: 0.66f, a32: 0.66f), new SizeI(3440, 1440)), 5);
        Assert.Equal(0.3f, SpreadMath.Effective(cfg(0.3f, auto: false), new SizeI(5120, 1440)), 5);
        Assert.Equal(0.75f, SpreadMath.Effective(cfg(auto: true), SizeI.Zero), 5);
        Assert.Equal(0.75f, SpreadMath.Auto(double.NaN, 0.75f, 0.5f));
    }

    [Fact]
    public void auto_ends_clamp_and_nan_reads_as_default() {
        WsConfig c = cfg(auto: true, a21: float.NaN, a32: 9f);
        Assert.Equal(0.75f, c.UiSpread21x9);
        Assert.Equal(1f, c.UiSpread32x9);
        Assert.Equal(0f, cfg(auto: true, a21: -1f).UiSpread21x9);
    }

    [Theory]
    [InlineData(2560, 1080, 320.0, 0.0)]      // 21:9 (64:27): (2560 - 1920) / 2
    [InlineData(5120, 1440, 960.0, 0.0)]      // 32:9: (1080 * 32/9 - 1920) / 2 = 960
    [InlineData(1920, 1080, 0.0, 0.0)]
    [InlineData(1440, 1080, 0.0, 180.0)]      // 4:3: (1920 / (4/3) - 1080) / 2 = 180
    [InlineData(1080, 1080, 0.0, 420.0)]      // 1:1: (1920 - 1080) / 2 = 420
    public void extent_in_ui_units(int w, int h, double ex, double ey) {
        (float x, float y) = SpreadMath.Extent(new SizeI(w, h));
        Assert.Equal(ex, x, 3);
        Assert.Equal(ey, y, 3);
    }

    [Fact]
    public void extent_of_an_empty_target_is_zero() => Assert.Equal((0f, 0f), SpreadMath.Extent(SizeI.Zero));
}

public class UiAnchorsTests {
    [Fact]
    public void battle_layout_matches_the_browser_build() {
        Assert.Equal(Anchor.Left, UiGroups.NaturalAnchor(UiGroups.BattleCommand).X);
        Assert.Equal(Anchor.Left, UiGroups.NaturalAnchor(UiGroups.BattleCommandRight).X);
        Assert.Equal(Anchor.Left, UiGroups.NaturalAnchor(UiGroups.BattleHelp).X);
        Assert.Equal(Anchor.Right, UiGroups.NaturalAnchor(UiGroups.BattlePartyHp).X);
        Assert.Equal(Anchor.Right, UiGroups.NaturalAnchor(UiGroups.BattleTurnOrder).X);
        foreach (string id in new[] { UiGroups.BattleInfo, UiGroups.BattleSimpleHelp, UiGroups.BattleLimit,
                                      UiGroups.BattleScan, UiGroups.MsgWindow, UiGroups.MsgChoice, UiGroups.MenuMain,
                                      UiGroups.MenuBackdrop, UiGroups.Other }) {
            Assert.Equal(Anchor.Centre, UiGroups.NaturalAnchor(id).X);
        }
    }

    [Theory]
    [InlineData(1, Anchor.Left)]
    [InlineData(2, Anchor.Left)]
    [InlineData(3, Anchor.Right)]
    [InlineData(4, Anchor.Right)]
    [InlineData(0, Anchor.Centre)]
    [InlineData(7, Anchor.Centre)]
    public void minimap_anchor_follows_its_type(int type, Anchor want) => Assert.Equal(want, UiAnchors.Minimap(type));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(0)]
    public void blitz_minimap_is_right_whatever_its_stale_type(int type) =>
        // the type can still say 1 (left) from the field when a match starts; anchoring by it would keep the panel left
        Assert.Equal(Anchor.Right, UiAnchors.Minimap(type, blitz: true));


    [Fact]
    public void every_group_id_is_known_and_indexed() {
        Assert.Equal(36, UiGroups.All.Count);
        for (int i = 0; i < UiGroups.All.Count; i++) { Assert.Equal(i, UiGroups.IndexOf(UiGroups.All[i])); }
        Assert.Equal(-1, UiGroups.IndexOf("nope"));
        Assert.True(UiGroups.IsKnown(UiGroups.BattleInfo));
        Assert.Equal(UiGroups.All.Count, UiGroups.All.Distinct().Count());
    }
}

public class GroupShiftTests {
    private const float PPU_1080 = 1f;        // 1080 px high: one UI unit per pixel
    private const float PPU_1440 = 1440f / 1080f;

    [Fact]
    public void identity_at_t_zero_and_for_centre() {
        Assert.True(GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Left, Spread = 0f }, 320f, 0f, PPU_1080).IsIdentity);
        Assert.True(GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Centre, Spread = 1f }, 320f, 0f, PPU_1080).IsIdentity);
        Assert.True(GroupShift.Resolve(UiPlacement.Identity, 960f, 0f, PPU_1440).IsIdentity);
        // dx exactly 0.0f, not -0.0f (no write path depends on the sign, but identity must compare equal)
        GroupShift s = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Left, Spread = 0f }, 320f, 0f, PPU_1080);
        Assert.Equal(0f, s.Dx);
        Assert.False(float.IsNegative(s.Dx));
    }

    [Fact]
    public void full_spread_moves_to_the_edges() {
        GroupShift l = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Left, Spread = 1f }, 320f, 0f, PPU_1080);
        GroupShift r = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Right, Spread = 1f }, 320f, 0f, PPU_1080);
        Assert.Equal(-320f, l.Dx);
        Assert.Equal(320f, r.Dx);
        Assert.Equal(0f, l.Dy);
        Assert.Equal((-960f + -320f, 10f), l.Apply(-960f, 10f));   // the box's left edge lands on the window's
    }

    [Fact]
    public void shifts_are_whole_screen_pixels() {
        // 32:9 at 1440 high: e = 960 units = 1280 px; half of it 640 px exactly
        GroupShift h = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Right, Spread = 0.5f }, 960f, 0f, PPU_1440);
        Assert.Equal(640.0, h.Dx * PPU_1440, 3);
        // an odd spread still lands on a whole pixel
        GroupShift o = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Right, Spread = 0.333f }, 960f, 0f, PPU_1440);
        double px = o.Dx * PPU_1440;
        Assert.Equal(Math.Round(px), px, 3);
    }

    [Fact]
    public void vertical_shift_adds_dy_downward() {
        GroupShift b = GroupShift.Resolve(new UiPlacement { VerticalAnchor = VerticalAnchor.Bottom, Spread = 1f }, 0f, 180f, PPU_1080);
        GroupShift t = GroupShift.Resolve(new UiPlacement { VerticalAnchor = VerticalAnchor.Top, Spread = 1f }, 0f, 180f, PPU_1080);
        Assert.Equal(180f, b.Dy);                           // Tk y grows downward: bottom groups ADD
        Assert.Equal(-180f, t.Dy);
        Assert.Equal((0f, 540f + 180f), b.Apply(0f, 540f));
    }

    [Fact]
    public void offsets_add_and_scale_is_uniform_about_the_anchored_edge() {
        var p = new UiPlacement { Anchor = Anchor.Left, Spread = 1f, OffsetX = 10f, OffsetY = -5f, Scale = 0.5f };
        GroupShift s = GroupShift.Resolve(p, 320f, 0f, PPU_1080);
        Assert.Equal(-310f, s.Dx);
        Assert.Equal(-5f, s.Dy);
        (float x0, float y0) = s.Apply(-960f, 0f);          // the left edge stays on the edge (+ shift)
        Assert.Equal(-960f - 310f, x0);
        Assert.Equal(-5f, y0);
        (float x1, float y1) = s.Apply(-860f, 100f);        // 100 units in becomes 50, both axes
        Assert.Equal(-960f + 50f - 310f, x1);
        Assert.Equal(50f - 5f, y1);
    }

    [Fact]
    public void bad_values_fall_back() {
        GroupShift s = GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Left, Spread = float.NaN, Scale = -2f, OffsetX = float.PositiveInfinity },
                                          320f, 0f, PPU_1080);
        Assert.True(s.IsIdentity);
        Assert.True(GroupShift.Resolve(new UiPlacement { Hidden = true }, 0f, 0f, 1f).Hidden);
    }

    [Fact]
    public void the_spread_lerps_linearly() {
        float at(float t) => GroupShift.Resolve(new UiPlacement { Anchor = Anchor.Right, Spread = t }, 320f, 0f, PPU_1080).Dx;
        Assert.Equal(0f, at(0f));
        Assert.Equal(160f, at(0.5f));
        Assert.Equal(320f, at(1f));
    }
}

public class LayoutPipelineTests {
    private static readonly UiLayoutContext CTX = new() {
        GroupId = UiGroups.BattlePartyHp,
        Layout = new ScreenLayout { Render = new SizeI(2560, 1080), Box16x9 = new RectI(320, 0, 1920, 1080), UiRegion = new RectI(0, 0, 2560, 1080) },
        ExtentX = 320f, Spread = 1f,
    };

    [Fact]
    public void runs_in_priority_then_registration_order() {
        var p = new LayoutPipeline();
        var order = new List<string>();
        p.Add((c, cur) => { order.Add("b0"); return cur with { OffsetX = cur.OffsetX + 1 }; }, 0);
        p.Add((c, cur) => { order.Add("a-5"); return cur with { OffsetX = cur.OffsetX * 10 + 2 }; }, -5);
        p.Add((c, cur) => { order.Add("c0"); return cur with { OffsetX = cur.OffsetX + 100 }; }, 0);
        UiPlacement r = p.Run(CTX, new UiPlacement { OffsetX = 3 });
        Assert.Equal(new[] { "a-5", "b0", "c0" }, order);
        Assert.Equal(3 * 10 + 2 + 1 + 100, r.OffsetX);
    }

    [Fact]
    public void dispose_unregisters_and_errors_are_skipped() {
        var p = new LayoutPipeline();
        IDisposable d = p.Add((c, cur) => cur with { Anchor = Anchor.Left }, 0);
        var errors = new List<(long Seq, string Group, Exception E)>();
        p.Add((c, cur) => throw new InvalidOperationException("boom"), 1);
        p.Add((c, cur) => null!, 2);
        UiPlacement r = p.Run(CTX, new UiPlacement { Anchor = Anchor.Right }, (seq, group, e) => errors.Add((seq, group, e)));
        Assert.Equal(Anchor.Left, r.Anchor);
        Assert.Single(errors);
        Assert.Equal(CTX.GroupId, errors[0].Group);                // reported with the group it was placing
        // review L1: each registration's errors are logged once; another registration's first error still is
        Assert.True(p.FirstError(errors[0].Seq));
        Assert.False(p.FirstError(errors[0].Seq));
        Assert.True(p.FirstError(errors[0].Seq + 1));
        d.Dispose();
        d.Dispose();                                         // twice is fine
        Assert.Equal(2, p.Count);
        Assert.Equal(Anchor.Right, p.Run(CTX, new UiPlacement { Anchor = Anchor.Right }).Anchor);
    }

    [Fact]
    public void a_callback_can_pin_hide_and_rescale() {
        var p = new LayoutPipeline();
        p.Add((c, cur) => c.GroupId == UiGroups.BattlePartyHp ? cur with { Anchor = Anchor.Left, Scale = 0.8f } : cur, 0);
        UiPlacement r = p.Run(CTX, new UiPlacement { Anchor = Anchor.Right, Spread = 1f });
        GroupShift s = GroupShift.Resolve(r, CTX.ExtentX, 0f, 1f);
        Assert.Equal(-320f, s.Dx);
        Assert.Equal(0.8f, s.Scale);
        p.Add((c, cur) => cur with { Hidden = true }, 1);
        Assert.True(GroupShift.Resolve(p.Run(CTX, UiPlacement.Identity), 320f, 0f, 1f).Hidden);
    }

    [Fact]
    public void placement_defaults_are_the_identity() {
        var p = new UiPlacement();
        Assert.Equal(Anchor.Centre, p.Anchor);
        Assert.Equal(VerticalAnchor.Centre, p.VerticalAnchor);
        Assert.Equal(0f, p.Spread);
        Assert.Equal(1f, p.Scale);
        Assert.False(p.Hidden);
        Assert.Equal(UiPlacement.Identity, p);
    }
}

public class MinimapAnchorTests {
    [Fact]
    public void guide_units_are_four_thirds_ps2_per_box_unit() {
        Assert.Equal(0f, MinimapAnchor.GuideDx(0f));
        Assert.Equal(-320f * 512f / 1920f * 4f / 3f, MinimapAnchor.GuideDx(-320f), 4);
    }

    [Fact]
    public void scissor_moves_by_the_same_pixels() {
        Assert.Equal(0, MinimapAnchor.ScissorPx(0f, new SizeI(2560, 1080)));
        Assert.Equal(-320, MinimapAnchor.ScissorPx(-320f, new SizeI(2560, 1080)));
        Assert.Equal(1280, MinimapAnchor.ScissorPx(960f, new SizeI(5120, 1440)));
    }

    [Theory]
    [InlineData(1, 2560, 1080)]
    [InlineData(3, 2560, 1080)]
    [InlineData(1, 5120, 1440)]
    [InlineData(4, 5120, 1440)]
    public void zero_shift_is_step4s_value_bit_for_bit(int type, int w, int h) {
        double k = (double)Wide3DMath.Ratio(new SizeI(w, h)) / Coordinates.GameSixteenByNine;
        Assert.Equal(BitConverter.SingleToInt32Bits(MinimapContent.ProjM20(type, false, k)),
                     BitConverter.SingleToInt32Bits(MinimapAnchor.ProjM20(type, false, k, 0f)));
    }

    [Fact]
    public void content_follows_the_panel_to_the_edge() {
        // left type at 21:9, full spread: the panel's centre goes to o + dx/960 (box NDC) = (o + dx/960)/k (wide NDC)
        double k = 4.0 / 3.0;
        double o = MinimapContent.PanelNdc(1, false);
        float m = MinimapAnchor.ProjM20(1, false, k, -320f);
        // the content sits at o (wide NDC) plus the clip translation -m
        Assert.Equal((o - 320.0 / 960.0) / k, o - m, 5);
        // at the full left spread the panel's left edge (39/512 of the box) lands 39/512 of the box from the window edge
        double panel_left_box = 39.0 / 256.0 - 1.0 - 320.0 / 960.0;      // box NDC
        Assert.Equal(-1.0 + 39.0 / 256.0 / k, panel_left_box / k, 5);
    }
}

public class AutosaveAndVerticalTests {
    [Fact]
    public void autosave_icon_anchors_bottom_right() {
        Assert.Equal((Anchor.Right, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.SystemAutosaveIcon));
        Assert.Equal(320, MinimapAnchor.UiPx(320f, new SizeI(2560, 1080)));
        Assert.Equal(0, MinimapAnchor.UiPx(0f, new SizeI(2560, 1080)));
    }

    [Fact]
    public void minimap_vertical_term_is_zero_without_dy_and_linear() {
        Assert.Equal(0f, MinimapAnchor.ProjM21(0f));
        Assert.Equal(180f / 540f, MinimapAnchor.ProjM21(180f), 6);
        Assert.Equal(180f / 540f / 1.5f, MinimapAnchor.ProjM21(180f, 1.5), 6);
    }
}

public class GroupSupportTests {
    [Fact]
    public void placed_groups_are_the_marked_ones() {
        string[] placed = [
            UiGroups.BattleCommand, UiGroups.BattleCommandRight, UiGroups.BattlePartyHp, UiGroups.BattleTurnOrder,
            UiGroups.BattleHelp, UiGroups.BattleInfo, UiGroups.BattleSimpleHelp, UiGroups.BattleLimit, UiGroups.BattleScan,
            UiGroups.MsgWindow, UiGroups.MsgChoice, UiGroups.MenuMain, UiGroups.MsgMovieText,
            UiGroups.FieldMinimap, UiGroups.SystemAutosaveIcon,
            UiGroups.BlitzPlates, UiGroups.BlitzScore, UiGroups.BlitzNarration, UiGroups.BlitzChoices,
        ];
        foreach (string id in UiGroups.All) { Assert.Equal(placed.Contains(id), UiGroupSupport.IsPlaced(id)); }
        Assert.False(UiGroupSupport.IsPlaced(UiGroups.MenuBackdrop));   // L8: fills are never a group's
        Assert.False(UiGroupSupport.IsPlaced("no.such.group"));
    }

    [Fact]
    public void the_movie_subtitle_takes_everything_a_placed_group_can() {
        // step 6c fix 1: the FMV subtitle moved live (lane 6d), so msg.movie_text is placed like the other Tk groups
        Assert.Equal(UiGroupCaps.All, UiGroups.Capabilities(UiGroups.MsgMovieText));
        Assert.True(UiGroupSupport.IsPlaced(UiGroups.MsgMovieText));
        var ask = new UiPlacement { OffsetY = -100f, Scale = 2f, Hidden = true };
        Assert.Equal(ask with { IsApplied = true }, UiGroupSupport.Applied(UiGroups.MsgMovieText, ask, drawable: true));
        Assert.Equal(UiGroupCaps.None, UiGroups.Capabilities("no.such.group"));
    }

    [Fact]
    public void an_unplaced_group_reports_the_identity_not_applied() {
        var want = new UiPlacement { Anchor = Anchor.Right, Spread = 1f, Hidden = true };
        UiPlacement got = UiGroupSupport.Applied(UiGroups.BattleSummon, want, drawable: true);
        Assert.Equal(UiPlacement.Identity, got);
        Assert.False(got.IsApplied);
    }

    [Fact]
    public void a_tk_group_takes_everything() {
        var want = new UiPlacement { Anchor = Anchor.Left, Spread = 0.5f, OffsetX = 7f, Scale = 0.8f, Hidden = true };
        UiPlacement got = UiGroupSupport.Applied(UiGroups.MsgWindow, want, drawable: true);
        Assert.True(got.IsApplied);
        Assert.Equal(want with { IsApplied = true }, got);
    }

    [Theory]
    [InlineData(UiGroups.FieldMinimap)]
    [InlineData(UiGroups.SystemAutosaveIcon)]
    [InlineData(UiGroups.BlitzPlates)]
    [InlineData(UiGroups.BlitzScore)]
    public void offset_only_groups_drop_scale_and_hide(string id) {
        var want = new UiPlacement { Anchor = Anchor.Right, Spread = 1f, OffsetX = 12f, Scale = 2f, Hidden = true };
        UiPlacement got = UiGroupSupport.Applied(id, want, drawable: true);
        Assert.False(got.IsApplied);
        Assert.Equal(1f, got.Scale);
        Assert.False(got.Hidden);
        Assert.Equal(12f, got.OffsetX);
        Assert.Equal(Anchor.Right, got.Anchor);
        Assert.True(UiGroupSupport.Applied(id, want with { Scale = 1f, Hidden = false }, drawable: true).IsApplied);
    }

    [Fact]
    public void subtitles_anchor_centre_bottom() =>
        Assert.Equal((Anchor.Centre, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.MsgMovieText));

    // ---- step 7 item 2 (L2): IsApplied is false when the writer hooks are not installed ----

    [Fact]
    public void the_field_minimap_is_the_one_group_that_needs_the_ui_fix() {
        // design 2.7: its 3D content follows the panel only through the widened minimap camera (step 4), so in a
        // pillarboxed picture or in dependency-only mode an offset there is reported as not applied
        Assert.True(LayoutScope.CanDraw(UiGroups.FieldMinimap, hooks_installed: true, ui_active: true));
        Assert.False(LayoutScope.CanDraw(UiGroups.FieldMinimap, hooks_installed: true, ui_active: false));
        Assert.False(LayoutScope.CanDraw(UiGroups.BattlePartyHp, hooks_installed: false, ui_active: true));
        foreach (string id in new[] { UiGroups.BattlePartyHp, UiGroups.SystemAutosaveIcon, UiGroups.MsgMovieText, UiGroups.MenuMain }) {
            Assert.True(LayoutScope.CanDraw(id, hooks_installed: true, ui_active: false), id);
        }
        var want = new UiPlacement { OffsetX = 40f };
        Assert.Equal(UiPlacement.Identity, UiGroupSupport.Applied(UiGroups.FieldMinimap, want,
            drawable: LayoutScope.CanDraw(UiGroups.FieldMinimap, hooks_installed: true, ui_active: false)));
    }

    [Fact]
    public void without_writer_hooks_nothing_is_applied() {
        // the API must not report a change that is not drawn: the placement is the identity and says so
        var want = new UiPlacement { Anchor = Anchor.Right, Spread = 1f, OffsetY = -60f };
        foreach (string id in new[] { UiGroups.BattlePartyHp, UiGroups.MsgWindow, UiGroups.FieldMinimap, UiGroups.BattleSummon }) {
            UiPlacement got = UiGroupSupport.Applied(id, want, drawable: false);
            Assert.Equal(UiPlacement.Identity, got);
            Assert.False(got.IsApplied);
        }
    }

    [Fact]
    public void with_writer_hooks_the_applied_placement_is_unchanged() {
        // the default (hooks installed) keeps every 1.2-1.3 answer bit for bit
        var want = new UiPlacement { Anchor = Anchor.Right, Spread = 0.75f, OffsetY = -60f };
        UiPlacement p = UiGroupSupport.Applied(UiGroups.BattlePartyHp, want, drawable: true);
        Assert.Equal(want with { IsApplied = true }, p);
        Assert.Equal(p, UiGroupSupport.Applied(UiGroups.BattlePartyHp, want, drawable: true));
        var too_much = want with { Scale = 2f };
        UiPlacement dropped = UiGroupSupport.Applied(UiGroups.FieldMinimap, too_much, drawable: true);
        Assert.False(dropped.IsApplied);                              // still: what the group cannot do is left out
        Assert.Equal(1f, dropped.Scale);
        Assert.Equal(-60f, dropped.OffsetY);
    }

    [Fact]
    public void an_identity_placement_resolves_to_an_identity_shift() {
        // with no hooks the published placement is the identity, and the writers' shift must be too
        GroupShift s = GroupShift.Resolve(UiGroupSupport.Applied(UiGroups.BattlePartyHp,
            new UiPlacement { Anchor = Anchor.Right, Spread = 1f }, drawable: false), 320f, 180f, 1f);
        Assert.True(s.IsIdentity);
    }
}

public class LayoutScopeTests {
    // step 7 item 3 (L1, design 2.1 / 2.7): the placement matrix. "Active" is the UI fix (mode full, fix.ui on, a
    // wide or tall 3D scene); "callbacks" is a registered layout callback. A consumer's move must not vanish in a
    // pre-rendered room or in dependency-only mode; without a callback nothing changes from 1.3.
    private static readonly SizeI W21 = new(2560, 1080);
    private static readonly ScreenLayout WIDE_LAYOUT = new() {
        Render = W21, Box16x9 = new RectI(320, 0, 1920, 1080), UiRegion = new RectI(0, 0, 2560, 1080),
    };
    private static readonly ScreenLayout PILLAR_LAYOUT = new() {
        Render = W21, Box16x9 = new RectI(320, 0, 1920, 1080), UiRegion = new RectI(320, 0, 1920, 1080),
    };

    // One update as update_anchor runs it: the spread and the extents are live while active, 0 otherwise.
    private static AnchorPlacer.Result Run(ScreenLayout layout, SizeI target, bool active, bool callbacks, bool hooks = true,
                                           UiLayoutCallback? callback = null, int mm_type = 3) {
        var pipeline = new LayoutPipeline();
        if (callback != null) { pipeline.Add(callback, 0); }
        (float ex, float ey) = active ? SpreadMath.Extent(target) : (0f, 0f);
        float spread = active ? SpreadMath.Effective(WsConfig.Default, target) : 0f;
        return AnchorPlacer.Compute(layout, pipeline, callbacks, active, hooks, spread, ex, ey, SpreadMath.PixelsPerUnit(target), mm_type, false);
    }

    private static UiLayoutCallback MovePartyHpUp(float dy) =>
        (ctx, cur) => ctx.GroupId == UiGroups.BattlePartyHp ? cur with { OffsetY = cur.OffsetY - dy } : cur;

    [Fact]
    public void wide_and_active_without_callbacks_is_the_1_3_default() {
        AnchorPlacer.Result r = Run(WIDE_LAYOUT, W21, active: true, callbacks: false);
        Assert.True(r.Any);
        // party_hp: natural anchor right, auto spread 0.75 at 21:9 over the 320-unit extent = 240 UI units = 240 px
        Assert.Equal(240f, r.Shift(UiGroups.BattlePartyHp).Dx);
        Assert.Equal(0f, r.Shift(UiGroups.BattlePartyHp).Dy);
        Assert.Equal(-240f, r.Shift(UiGroups.BattleCommand).Dx);
        Assert.True(r.Placement(UiGroups.BattlePartyHp).IsApplied);
        Assert.True(r.Shift(UiGroups.BattleScan).IsIdentity);      // centred groups stay centred
        Assert.True(r.Shift(UiGroups.BattleSummon).IsIdentity);    // reserved: never placed
        Assert.False(r.Placement(UiGroups.BattleSummon).IsApplied);
    }

    [Fact]
    public void a_callback_runs_in_every_picture_and_its_offset_is_drawn() {
        // full mode, a pillarboxed picture (a pre-rendered room): the extents and the spread are 0, an offset still moves
        AnchorPlacer.Result pillar = Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: MovePartyHpUp(60f));
        Assert.Equal(-60f, pillar.Shift(UiGroups.BattlePartyHp).Dy);
        Assert.Equal(0f, pillar.Shift(UiGroups.BattlePartyHp).Dx);
        Assert.True(pillar.Any);
        Assert.True(pillar.Placement(UiGroups.BattlePartyHp).IsApplied);
        Assert.True(pillar.Shift(UiGroups.BattleCommand).IsIdentity);      // other groups are not moved by that callback
        // the same callback while active: widerscreen's anchored placement plus the consumer's offset
        AnchorPlacer.Result wide = Run(WIDE_LAYOUT, W21, active: true, callbacks: true, callback: MovePartyHpUp(60f));
        Assert.Equal(240f, wide.Shift(UiGroups.BattlePartyHp).Dx);
        Assert.Equal(-60f, wide.Shift(UiGroups.BattlePartyHp).Dy);
    }

    [Fact]
    public void without_the_ui_fix_the_spread_and_extents_are_zero_so_only_an_offset_scale_or_hide_does_anything() {
        bool extent_seen = false, spread_seen = false;
        UiLayoutCallback full_spread = (ctx, cur) => {
            if (ctx.GroupId == UiGroups.BattlePartyHp) { extent_seen = ctx.ExtentX != 0f; spread_seen = ctx.Spread != 0f; }
            return cur with { Spread = 1f, Anchor = Anchor.Right, VerticalAnchor = VerticalAnchor.Bottom };   // ask for the edges
        };
        AnchorPlacer.Result r = Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: full_spread);
        Assert.False(extent_seen);                                   // the context says the extents are 0 ...
        Assert.False(spread_seen);                                   // ... and the spread is 0
        foreach (string id in UiGroups.All) { Assert.True(r.Shift(id).IsIdentity, id); }      // so nothing moves
        // a hide and a scale are drawn there
        UiLayoutCallback hide = (ctx, cur) => ctx.GroupId == UiGroups.BattleHelp ? cur with { Hidden = true } : cur;
        Assert.True(Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: hide).Shift(UiGroups.BattleHelp).Hidden);
        UiLayoutCallback scale = (ctx, cur) => ctx.GroupId == UiGroups.BattleHelp ? cur with { Scale = 0.9f } : cur;
        Assert.Equal(0.9f, Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: scale).Shift(UiGroups.BattleHelp).Scale);
    }

    [Fact]
    public void without_a_callback_a_pillarboxed_picture_and_dependency_only_are_the_identity() {
        // mode dependency-only is never active for the layout: the same as full mode in a pillarboxed picture
        AnchorPlacer.Result r = Run(PILLAR_LAYOUT, W21, active: false, callbacks: false);
        Assert.False(r.Any);
        foreach (string id in UiGroups.All) { Assert.True(r.Shift(id).IsIdentity, id); }
        // the reported placements are widerscreen's default with spread 0 (applied: the group is drawn with them)
        UiPlacement p = r.Placement(UiGroups.BattlePartyHp);
        Assert.Equal(Anchor.Right, p.Anchor);
        Assert.Equal(0f, p.Spread);
        Assert.True(p.IsApplied);
    }

    [Fact]
    public void the_field_minimap_is_not_drawn_outside_the_ui_fix_and_reports_it() {
        // 2.7: the panel, the guide and the 3D map move together only through step 4's widened camera
        UiLayoutCallback move = (ctx, cur) => ctx.GroupId == UiGroups.FieldMinimap ? cur with { OffsetX = 40f } : cur;
        AnchorPlacer.Result pillar = Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: move);
        Assert.Equal(UiPlacement.Identity, pillar.Placement(UiGroups.FieldMinimap));
        Assert.False(pillar.Placement(UiGroups.FieldMinimap).IsApplied);
        Assert.True(pillar.Shift(UiGroups.FieldMinimap).IsIdentity);
        Assert.False(pillar.Any);
        // while active the same ask is drawn: type 3 anchors right, auto 0.75 at 21:9 = 240, plus the offset
        AnchorPlacer.Result wide = Run(WIDE_LAYOUT, W21, active: true, callbacks: true, callback: move);
        Assert.True(wide.Placement(UiGroups.FieldMinimap).IsApplied);
        Assert.Equal(240f + 40f, wide.Shift(UiGroups.FieldMinimap).Dx);
    }

    [Fact]
    public void the_autosave_icon_and_the_blitz_groups_take_an_offset_in_every_picture() {
        // their paths do not need the UI fix: the Iggy rect and the event sprites take the shift as is
        UiLayoutCallback move = (ctx, cur) => cur with { OffsetX = 12f };
        AnchorPlacer.Result r = Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, callback: move);
        Assert.Equal(12f, r.Shift(UiGroups.SystemAutosaveIcon).Dx);
        Assert.True(r.Placement(UiGroups.SystemAutosaveIcon).IsApplied);
        Assert.Equal(12f, r.Shift(UiGroups.BlitzPlates).Dx);
        Assert.Equal(12f, r.Shift(UiGroups.BlitzScore).Dx);
    }

    [Fact]
    public void a_tall_picture_moves_groups_toward_the_top_and_bottom_only_while_active() {
        SizeI tall = new(1440, 1080);
        var layout = new ScreenLayout { Render = tall, Box16x9 = new RectI(0, 0, 1440, 810), UiRegion = new RectI(0, 0, 1440, 1080) };
        AnchorPlacer.Result active = Run(layout, tall, active: true, callbacks: false);
        Assert.True(active.Shift(UiGroups.BattlePartyHp).Dy > 0f);                   // bottom groups go down
        Assert.True(active.Shift(UiGroups.BattleTurnOrder).Dy < 0f);                 // top groups go up
        // pillarboxed in the same window (a pre-rendered room): nothing widerscreen moves; a consumer still can
        var box = new ScreenLayout { Render = tall, Box16x9 = new RectI(0, 135, 1440, 810), UiRegion = new RectI(0, 135, 1440, 810) };
        AnchorPlacer.Result pillar = Run(box, tall, active: false, callbacks: true, callback: MovePartyHpUp(60f));
        Assert.Equal(-60f, pillar.Shift(UiGroups.BattlePartyHp).Dy);
    }

    [Fact]
    public void without_writer_hooks_a_callback_is_seen_but_nothing_is_applied() {
        int asked = 0;
        UiLayoutCallback count = (ctx, cur) => { asked++; return cur with { OffsetX = 5f }; };
        AnchorPlacer.Result r = Run(PILLAR_LAYOUT, W21, active: false, callbacks: true, hooks: false, callback: count);
        Assert.Equal(UiGroups.All.Count, asked);                      // the callback still runs for every group ...
        Assert.False(r.Any);                                          // ... but nothing is drawn, and it says so
        Assert.Equal(UiPlacement.Identity, r.Placement(UiGroups.BattlePartyHp));
        Assert.False(r.Placement(UiGroups.BattlePartyHp).IsApplied);
    }

    [Fact]
    public void a_throwing_callback_is_reported_with_its_group_and_skipped() {
        var pipeline = new LayoutPipeline();
        pipeline.Add((ctx, cur) => ctx.GroupId == UiGroups.BattleCommand ? throw new InvalidOperationException("boom") : cur, 0);
        var errors = new List<(long Seq, string Group, Exception E)>();
        AnchorPlacer.Result r = AnchorPlacer.Compute(PILLAR_LAYOUT, pipeline, true, false, true, 0f, 0f, 0f, 1f, 3, false,
                                                     (seq, group, e) => errors.Add((seq, group, e)));
        Assert.Single(errors);
        Assert.Equal(UiGroups.BattleCommand, errors[0].Group);
        Assert.True(r.Shift(UiGroups.BattleCommand).IsIdentity);    // the default carries on: no offset was asked
        Assert.True(r.Shift(UiGroups.BattleHelp).IsIdentity);       // untouched groups: no error, no move
        Assert.True(pipeline.FirstError(errors[0].Seq));            // logged once per registration ...
        Assert.False(pipeline.FirstError(errors[0].Seq));           // ... not once per group or update
    }
}

public class BlitzHudTests {
    [Fact]
    public void anchors_follow_the_re_note() {
        Assert.Equal((Anchor.Right, VerticalAnchor.Top), UiGroups.NaturalAnchor(UiGroups.BlitzPlates));
        Assert.Equal((Anchor.Right, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.BlitzScore));
        Assert.Equal((Anchor.Left, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.BlitzNarration));
        Assert.Equal((Anchor.Left, VerticalAnchor.Top), UiGroups.NaturalAnchor(UiGroups.BlitzChoices));
        Assert.Equal(Anchor.Right, UiAnchors.Minimap(3));             // the blitz minimap (type 3) follows the box right
    }

    [Theory]
    [InlineData(8, UiGroups.BlitzScore)]                // team logo
    [InlineData(115, UiGroups.BlitzScore)]              // TIME
    [InlineData(123, UiGroups.BlitzScore)]              // clock digit
    [InlineData(0, UiGroups.BlitzPlates)]               // row 0 bar
    [InlineData(6, UiGroups.BlitzPlates)]               // row 6 bar
    [InlineData(9, UiGroups.BlitzPlates)]               // short bar, row 0
    [InlineData(114, UiGroups.BlitzPlates)]             // digit column 4, row 6
    [InlineData(7, null)]
    [InlineData(124, null)]
    [InlineData(127, null)]
    public void sprite_slots_map_to_groups(int slot, string? want) => Assert.Equal(want, BlitzHud.SpriteGroup(slot));

    [Theory]
    [InlineData(5120, 1440)]   // 32:9 at 1440 high: auto 0.5 of the 960-unit extent = 480 UI units = 640 px
    [InlineData(3440, 1440)]   // 21:9 at 1440 high
    [InlineData(2560, 1080)]   // 1080 high: units and pixels agree
    public void blitz_sprite_shift_is_in_ui_units_at_any_height(int w, int h) {
        // render data +0x30 is in 1920 x 1080 UI units (graphicFontGetScreenWH's constants), like the Tk plate names'
        // shift: bars and names move the same number of units, whatever the window's pixels per unit
        var target = new SizeI(w, h);
        float spread = SpreadMath.Effective(WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false, ui_spread_auto: true), target);
        (float ex, _) = SpreadMath.Extent(target);
        var p = new UiPlacement { Anchor = Anchor.Right, VerticalAnchor = VerticalAnchor.Top, Spread = spread };
        GroupShift s = GroupShift.Resolve(p, ex, 0f, SpreadMath.PixelsPerUnit(target));
        Assert.Equal(s.Dx, BlitzHud.SpriteDx(s));
        if (w == 5120) {
            Assert.Equal(480f, BlitzHud.SpriteDx(s), 3);                                 // not 640 (x 1440/1080)
        }
        Assert.True(BlitzHud.SpriteDx(s) <= ex);                                          // inside the target's extent
    }

    [Fact]
    public void blitz_sprite_shift_is_zero_when_hidden() =>
        Assert.Equal(0f, BlitzHud.SpriteDx(new GroupShift(300f, 0f, 1f, 0f, 0f, true)));

    [Theory]
    [InlineData(4, 300f, UiGroups.BlitzPlates)]
    [InlineData(5, 300f, UiGroups.BlitzPlates)]
    [InlineData(6, 38.4f, UiGroups.BlitzNarration)]
    [InlineData(0, 38.4f, UiGroups.BlitzChoices)]       // the Breakthrough / Action lists at (35, 30), clamped
    [InlineData(0, 180f, UiGroups.BlitzChoices)]        // Formation
    [InlineData(0, 230f, null)]                         // a centred prompt (Movement, Forfeit, halftime)
    [InlineData(1, 38.4f, null)]
    public void windows_map_to_groups(int window, float x0, string? want) => Assert.Equal(want, BlitzHud.WindowGroup(window, x0));
}

public class GroupStackTests {
    private static int G(string id) => UiGroups.IndexOf(id);
    private const int NONE = GroupStack.NO_GROUP;

    [Fact]
    public void a_stack_entry_is_its_group_id_and_nothing_else() {
        // step 7 item 8 (design 2.5): IWiderscreenHooks.CurrentUiGroup over the same table the layout uses
        for (int i = 0; i < UiGroups.All.Count; i++) {
            Assert.Same(UiGroups.All[i], GroupStack.Id(i));                          // the table's own string, no copy
            Assert.Equal(i, G(UiGroups.All[i]));
        }
        Assert.Null(GroupStack.Id(NONE));
        Assert.Null(GroupStack.Id(UiGroups.All.Count));
        Assert.Null(GroupStack.Id(int.MaxValue));
        Assert.Null(GroupStack.Id(int.MinValue));
        Assert.Null(GroupStack.Id(-2));
        // the ids a group is reached by at run time are indexes into the same table
        foreach (string id in new[] { UiGroups.BattlePartyHp, UiGroups.BattleCommand, UiGroups.FieldMinimap, UiGroups.MsgMovieText, UiGroups.BlitzScore }) {
            Assert.Equal(id, GroupStack.Id(G(id)));
        }
    }

    [Fact]
    public void the_module_reads_the_top_of_the_group_stack() {
        string anchor = File.ReadAllText(Path.Combine(Repo(), "src", "Xertrov.Widerscreen", "WiderscreenModule.Anchor.cs"));
        Assert.Contains("partial class WiderscreenModule : IWiderscreenLayout, IWiderscreenHooks", anchor);
        Assert.Matches(@"public string\? CurrentUiGroup => GroupStack\.Id\(current_group\(\)\);", anchor);   // one array read, no lock, no allocation
    }

    private static string Repo() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return dir;
    }

    [Fact]
    public void a_window_inside_the_movie_subtitle_keeps_movie_text() {
        int movie = G(UiGroups.MsgMovieText), window = G(UiGroups.MsgWindow);
        Assert.Equal(movie, GroupStack.Window(movie, window, window, movie, false));
        Assert.Equal(movie, GroupStack.Window(movie, G(UiGroups.MsgChoice), window, movie, true));
    }

    [Fact]
    public void a_movie_paused_under_a_tk_menu_does_not_tag_the_subtitle() {
        // re-review L1: the Tk menu loop pauses the video without clearing the playing byte and draws its own message
        // windows at top level; with the menu flag set no window is the subtitle (they stay msg.window)
        Assert.True(GroupStack.Subtitle(fmv_playing: true, tk_menu_open: false));
        Assert.False(GroupStack.Subtitle(fmv_playing: true, tk_menu_open: true));
        Assert.False(GroupStack.Subtitle(fmv_playing: false, tk_menu_open: false));
        Assert.False(GroupStack.Subtitle(fmv_playing: false, tk_menu_open: true));
        int movie = G(UiGroups.MsgMovieText), window = G(UiGroups.MsgWindow);
        Assert.Equal(movie, GroupStack.Window(NONE, window, window, movie, GroupStack.Subtitle(true, false)));
        Assert.Equal(window, GroupStack.Window(NONE, window, window, movie, GroupStack.Subtitle(true, true)));
    }

    [Fact]
    public void a_window_elsewhere_keeps_its_own_group() {
        int movie = G(UiGroups.MsgMovieText), window = G(UiGroups.MsgWindow);
        Assert.Equal(window, GroupStack.Window(NONE, window, window, movie, false));
        Assert.Equal(G(UiGroups.BlitzPlates), GroupStack.Window(window, G(UiGroups.BlitzPlates), window, movie, true));
        Assert.Equal(window, GroupStack.Window(G(UiGroups.BattleHelp), window, window, movie, true));
    }

    [Fact]
    public void a_top_level_message_window_while_a_movie_plays_is_the_subtitle() {
        // step 6c: TODrawMessageWindow 0x008abd30 calls TODrawWindow(i) / TODrawMessage(i) with nothing pushed
        int movie = G(UiGroups.MsgMovieText), window = G(UiGroups.MsgWindow);
        Assert.Equal(movie, GroupStack.Window(NONE, window, window, movie, true));
        // not a blitz window, a choice list, or a window inside another group
        Assert.Equal(G(UiGroups.BlitzNarration), GroupStack.Window(NONE, G(UiGroups.BlitzNarration), window, movie, true));
        Assert.Equal(G(UiGroups.MsgChoice), GroupStack.Window(NONE, G(UiGroups.MsgChoice), window, movie, true));
        Assert.Equal(window, GroupStack.Window(G(UiGroups.MenuMain), window, window, movie, true));
        // no movie playing: the ordinary message window
        Assert.Equal(window, GroupStack.Window(NONE, window, window, movie, false));
    }
}
