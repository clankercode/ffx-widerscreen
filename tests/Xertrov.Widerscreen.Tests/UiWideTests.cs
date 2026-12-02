using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class UiMathTests {
    private static WsConfig cfg(int mode = 0, bool fix_ui = true) =>
        WsConfig.From(mode, 0, 0, 1, 21, 9, 0, true, false, true, fix_ui, true);

    private static readonly SizeI W21 = new(2560, 1080), W32 = new(5120, 1440), S169 = new(1920, 1080);

    [Theory]
    [InlineData(-100, 162, true)]
    [InlineData(450, 162, true)]
    [InlineData(680, 162, false)]
    [InlineData(312, 162, false)]
    public void tall_limit_bars_proxy_only_newly_visible_rows(int y, int extent, bool proxy) =>
        Assert.Equal(proxy, LimitBarCull.NeedsTallProxy(y, extent));

    [Fact]
    public void tall_popup_keeps_its_base_in_the_new_strip() {
        Assert.Equal(-65, NumberCull.ClampY(-65, 162));
        Assert.Equal(740, NumberCull.PopupYImm(162));
        Assert.Equal(757, NumberCull.CounterYImm(162));
    }

    [Theory]
    [InlineData(1440, 1080, 720f, 810, 70)]
    [InlineData(1080, 1080, 960f, 607, 162)]
    [InlineData(1080, 1920, 1706.6667f, 607, 450)]
    public void tall_ui_preserves_size_and_projects_ndc_edge_to_full_target(int w, int h, float hh, int band, int bias) {
        SizeI target = new(w, h);
        double k = Wide3DMath.TallScale(target);
        Assert.Equal(band, Coordinates.Box16x9(target).H);
        Assert.Equal(hh, UiMath.HalfHeight(k), 3);
        Assert.Equal(bias, UiMath.VerticalExtentPs2Ceil(k));
        Assert.Equal((int)Math.Round(hh), UiMath.ProjectY(540, k));
        Assert.True(UiMath.Active(WsConfig.Default, true, target));
    }

    [Fact]
    public void active_only_when_full_fix_on_wide_and_wider_than_16x9() {
        Assert.True(UiMath.Active(cfg(), true, W21));
        Assert.False(UiMath.Active(cfg(), false, W21));                // policy pillarbox
        Assert.False(UiMath.Active(cfg(fix_ui: false), true, W21));    // fix.ui off
        Assert.False(UiMath.Active(cfg(mode: 1), true, W21));          // dependency-only
        Assert.False(UiMath.Active(cfg(), true, S169));                // 16:9 target
        Assert.False(UiMath.Active(cfg(), true, SizeI.Zero));
    }

    [Fact]
    public void camera_aspect_is_the_targets_or_the_games_16x9() {
        Assert.Equal(2560f / 1080f, UiMath.CameraAspect(true, W21));
        Assert.Equal(5120f / 1440f, UiMath.CameraAspect(true, W32));
        // bit-exact stock value (f32 0x00b41cf0 = 0x3fe38e39)
        Assert.Equal(0x3fe38e39, BitConverter.SingleToInt32Bits(UiMath.CameraAspect(false, W21)));
    }

    [Fact]
    public void ortho_box_keeps_1920_ui_units_centred() {
        // ortho width = 2 * 540 * aspect: at the target aspect the 1920-wide UI box covers 1920 / (1080 * a) of the
        // target, i.e. exactly the 16:9 box's pixels: 1920 px of 2560 at 21:9, 2560 of 5120 at 32:9
        foreach (SizeI t in new[] { W21, W32, new SizeI(3440, 1440), new SizeI(2000, 900) }) {
            double a = UiMath.CameraAspect(true, t);
            double box_px = 1920.0 / (2 * 540 * a) * t.W;
            Assert.Equal(Coordinates.Fit16x9(t).W, box_px, 0);
        }
    }

    [Fact]
    public void widen_and_side_extent() {
        Assert.Equal(1.0, UiMath.Widen(false, W21));
        Assert.Equal(4.0 / 3.0, UiMath.Widen(true, W21), 4);
        Assert.Equal(2.0, UiMath.Widen(true, W32), 4);
        Assert.Equal(85.33, UiMath.SideExtentPs2(4.0 / 3.0), 1);       // 256 / 3 at 2560x1080 (21.33:9)
        Assert.Equal(256f, UiMath.SideExtentPs2(2.0), 2);
        Assert.Equal(0f, UiMath.SideExtentPs2(1.0));
        Assert.Equal(86, UiMath.SideExtentPs2Ceil(4.0 / 3.0));
        Assert.Equal(256, UiMath.SideExtentPs2Ceil(2.0000001));        // float noise does not add a unit
        Assert.Equal(0, UiMath.SideExtentPs2Ceil(1.0));
    }

    [Fact]
    public void projected_x_scales_about_the_centre() {
        Assert.Equal(480, UiMath.ProjectX(480, 1.0));
        Assert.Equal(640, UiMath.ProjectX(480, 4.0 / 3.0));
        Assert.Equal(-1920, UiMath.ProjectX(-960, 2.0));
        Assert.Equal(0, UiMath.ProjectX(0, 2.0));
    }
}

public class MinimapScissorTests {
    [Fact]
    public void the_box_is_the_16x9_fit_centred() {
        Assert.Equal((1920, 320), MinimapScissor.Box(new SizeI(2560, 1080)));
        Assert.Equal((2560, 1280), MinimapScissor.Box(new SizeI(5120, 1440)));
        Assert.Equal((1280, 0), MinimapScissor.Box(new SizeI(1280, 720)));   // stock: not wider
    }

    [Fact]
    public void formulas_match_the_game_on_a_16x9_target() {
        // 1280x720, ffx-rust ui-draw.md capture fw1-a: scissor [97, 56, 337, 236] (x0, y0, x1, y1): x 97, 240 wide
        // (the "Y" getter's value, from the width), 180 high (Size)
        Assert.Equal(97, MinimapScissor.X(1280, 0, 1, false));
        Assert.Equal(240, MinimapScissor.Y(1280, false));            // 1280 * 96 / 512
        Assert.Equal(180, MinimapScissor.Size(1280, false));         // 1280 * 104 * 9 / 16 / 416
        // the uiwide UEWASM measurement at 1680x720 with the 16:9 box: [297, 56, 240, 180] = stock + 200
        (int w, int left) = MinimapScissor.Box(new SizeI(1680, 720));
        Assert.Equal(297, MinimapScissor.X(w, left, 1, false));
        Assert.Equal(180, MinimapScissor.Size(w, false));
    }

    [Fact]
    public void wide_target_gives_the_stock_panel_moved_by_the_box_left() {
        (int w, int left) = MinimapScissor.Box(new SizeI(2560, 1080));
        Assert.Equal(MinimapScissor.Size(1920, false), MinimapScissor.Size(w, false));
        Assert.Equal(MinimapScissor.X(1920, 0, 1, false) + 320, MinimapScissor.X(w, left, 1, false));
        Assert.Equal(MinimapScissor.X(1920, 0, 3, false) + 320, MinimapScissor.X(w, left, 3, false));
        Assert.Equal(MinimapScissor.Y(1920, false), MinimapScissor.Y(w, false));
        Assert.Equal(0, MinimapScissor.X(w, 0, 0, false));           // no minimap type: x 0 as the game
    }

    [Fact]
    public void blitzball_variant() {
        Assert.Equal(368.75f, MinimapScissor.XBase(3, true));
        Assert.Equal((int)(1920.0 * 120.25 * 0.0625 * 9.0 / 416.0), MinimapScissor.Size(1920, true));
        Assert.Equal((int)(1920.0 * 111 / 512), MinimapScissor.Y(1920, true));
    }
}

public class NumberCullTests {
    [Fact]
    public void bias_and_immediates() {
        Assert.Equal(0, NumberCull.Bias(1.0));
        Assert.Equal(86, NumberCull.Bias(4.0 / 3.0));
        Assert.Equal(256, NumberCull.Bias(2.0));
        Assert.Equal(0x209, NumberCull.CounterImm(0));
        Assert.Equal(0x200, NumberCull.PopupImm(0));
        Assert.Equal(0x209 + 512, NumberCull.CounterImm(256));
        Assert.Equal(0x200 + 512, NumberCull.PopupImm(256));
    }

    [Fact]
    public void a_number_at_the_wide_edge_passes_the_widened_cull_and_lands_back() {
        // an actor projected at PS2 x -60 (left of the old box) at 32:9: bias 256 -> 196 in the biased frame
        int bias = NumberCull.Bias(2.0);
        int x = -60 + bias;
        Assert.True(x >= 0 && x <= NumberCull.PopupImm(bias));       // drawn
        Assert.True(-60 + 0 < 0);                                     // stock: culled (x + w >= 0 fails for w < 60)
        Assert.Equal(-60, x - bias);                                  // the record goes back to its real place
        // right edge: 512 + 200 at 32:9
        Assert.True(712 + bias <= NumberCull.PopupImm(bias));
        Assert.False(712 <= NumberCull.POPUP_IMM);
    }

    [Fact]
    public void the_clamp_widens_with_the_screen() {
        Assert.Equal(NumberCull.CLAMP_LO, NumberCull.ClampX(-500, 0));
        Assert.Equal(NumberCull.CLAMP_HI, NumberCull.ClampX(900, 0));
        Assert.Equal(NumberCull.CLAMP_LO - 256, NumberCull.ClampX(-500, 256));
        Assert.Equal(NumberCull.CLAMP_HI + 256, NumberCull.ClampX(900, 256));
        Assert.Equal(300, NumberCull.ClampX(300, 256));
    }
}

public class BlitzTallMinimapTests {
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void blitz_minimap_stays_with_bottom_score_for_every_panel_type(int type) {
        Assert.Equal(509, MinimapScissor.Top(new SizeI(1920, 1080), type, true));
        Assert.Equal(517, MinimapScissor.Top(new SizeI(1440, 1080), type, true));
        Assert.Equal(VerticalAnchor.Bottom, UiAnchors.MinimapVertical(type, true));
        Assert.Equal(0f, MinimapAnchor.TallProjM21(new SizeI(1920, 1080), type, true, 1, 0));
        Assert.Equal(0.04197531f, MinimapAnchor.TallProjM21(new SizeI(1440, 1080), type, true, 4.0 / 3, 72), 6);
    }
}

public class FillsTests {
    [Fact]
    public void vertical_strips_cover_only_the_added_scene() {
        var (top, bottom) = Fills.VerticalStrips(72);
        Assert.Equal(new Ps2Rect(0, -72, 512, 0), top);
        Assert.Equal(new Ps2Rect(0, 416, 512, 488), bottom);
    }

    [Fact]
    public void esc_dim_meets_odd_iggy_band_without_a_double_dim() {
        var (top, bottom, left, right) = Fills.EscStrips(new RectI(0, 0, 1080, 1080), new RectI(0, 236, 1080, 607));
        Assert.Equal(new RectI(0, 0, 1080, 237), top);
        Assert.Equal(new RectI(0, 844, 1080, 236), bottom);
        Assert.True(left.Size.IsEmpty && right.Size.IsEmpty);
    }

    [Theory]
    [InlineData(2560, 1080, 560, 1440, 135, 810)]
    [InlineData(2560, 1440, 320, 1920, 180, 1080)]
    public void esc_dim_stays_in_custom_tall_output(int w, int h, int x, int width, int y, int bandHeight) {
        SizeI window = new(w, h);
        WsConfig cfg = WsConfig.Default with { Aspect = AspectSetting.Custom, AspectW = 4, AspectH = 3 };
        RectI output = WsState.OutputViewport(cfg, window, PolicyKind.Tall);
        RectI band = WsState.UiBox(cfg, window, PolicyKind.Tall);
        Assert.Equal(new RectI(x, y, width, bandHeight), band);
        var (top, bottom, left, right) = Fills.EscStrips(output, band);
        Assert.Equal(new RectI(x, 0, width, y), top);
        Assert.Equal(new RectI(x, y + bandHeight, width, y), bottom);
        Assert.True(left.Size.IsEmpty && right.Size.IsEmpty);
    }

    [Fact]
    public void side_strips_cover_the_extent_each_side() {
        (Ps2Rect l, Ps2Rect r) = Fills.Sides(86f, 0f, 416f);
        Assert.Equal(new Ps2Rect(-86f, 0f, 0f, 416f), l);
        Assert.Equal(new Ps2Rect(512f, 0f, 598f, 416f), r);
    }

    [Fact]
    public void the_extent_reaches_the_window_edge() {
        // the UI box maps PS2 512 to the 16:9 box's pixels; the strip must reach the target edge
        foreach (SizeI t in new[] { new SizeI(2560, 1080), new SizeI(5120, 1440), new SizeI(3440, 1440), new SizeI(2000, 900) }) {
            double k = UiMath.Widen(true, t);
            int e = UiMath.SideExtentPs2Ceil(k);
            double box = Coordinates.Fit16x9(t).W;
            double strip_px = e * box / 512.0;
            Assert.True(strip_px >= (t.W - box) / 2.0 - 0.01, $"{t}: {strip_px} < {(t.W - box) / 2.0}");
            Assert.True(strip_px < (t.W - box) / 2.0 + box / 512.0 + 0.01);
        }
    }

    [Fact]
    public void alpha_bg_bands_as_the_game_draws_them() {
        ReadOnlySpan<DimBand> b = Fills.AlphaBgBands(0x60);
        Assert.Equal(4, b.Length);
        Assert.Equal(new DimBand(40f, 120f, 0x60, 0), b[0]);
        Assert.Equal(new DimBand(296f, 376f, 0, 0x60), b[1]);
        Assert.Equal(new DimBand(0f, 40f, 0x60, 0x60), b[2]);
        Assert.Equal(new DimBand(376f, 416f, 0x60, 0x60), b[3]);
        // together they cover 0..416 apart from the clear middle 120..296
        float covered = 0f;
        foreach (DimBand d in b) { covered += d.Y1 - d.Y0; }
        Assert.Equal(416f - (296f - 120f), covered);
    }

    [Fact]
    public void tap_colour_is_the_darkened_art_at_the_weight() {
        Assert.Equal(0x805A5A5Au, Fills.TapColour(0x80));            // rgb 0x5A: darkened x 0.70 (L2: folded in)
        Assert.Equal(0x405A5A5Au, Fills.TapColour(0x40));
    }

    // one channel through the menu blend (ONE, INV_SRC_ALPHA; premultiplied rgb = art x TAP_RGB / 0x80)
    private static double Strip(double fade, double under, double[] art) {
        double v = under;
        for (int i = 0; i < art.Length; i++) {
            double w = Fills.TapAlpha(i, art.Length, fade) / 128.0;
            v = art[i] * Fills.TAP_RGB / 128.0 * w + v * (1 - w);
        }
        return v;
    }

    [Fact]
    public void side_fill_fades_with_the_art_as_a_lerp() {
        // review L2: no pop at the end of a fade; strip = f x darkened mean + (1 - f) x what was under it
        double[] art = [100, 120, 80, 90, 110, 95, 105, 85, 115];
        double full = art.Average() * (0x80 - Fills.DARKEN_ALPHA) / 128.0;
        foreach (double f in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 }) {
            Assert.Equal(f * full + (1 - f) * 30.0, Strip(f, 30.0, art), 0);   // within a level (byte rounding)
        }
        Assert.Equal(0x80 * 0.70, Fills.TAP_RGB, 0);                  // the measured x 0.70
        for (int i = 0; i < 9; i++) { Assert.Equal((int)Math.Round(0x80 / (double)(i + 1)), Fills.TapAlpha(i, 9, 1.0)); }
        Assert.Equal(0, Fills.TapAlpha(0, 9, 0.0));
    }

    [Fact]
    public void fade_follows_the_lower_art_alpha() {
        Assert.Equal(1.0, Fills.Fade(0x80808080u, 0x80808080u));
        Assert.Equal(0.5, Fills.Fade(0x40000000u, 0x80000000u));
        Assert.Equal(0.0, Fills.Fade(0x00000000u, 0x80000000u));
        Assert.Equal(1.0, Fills.Fade(0xFF000000u, 0xFF000000u));
    }

    [Fact]
    public void grey_word() {
        Assert.Equal(0x80808080u, Fills.Grey(0x80));
        Assert.Equal(0u, Fills.Grey(-4));
        Assert.Equal(0xFFFFFFFFu, Fills.Grey(400));
    }

    [Fact]
    public void esc_strips_beside_the_iggy_rect() {
        var win = new SizeI(2560, 1080);
        var (_, _, l, r) = Fills.EscStrips(new RectI(0, 0, win.W, win.H), Coordinates.OutputViewport(win));
        Assert.Equal(new RectI(0, 0, 320, 1080), l);
        Assert.Equal(new RectI(2240, 0, 320, 1080), r);
        var (_, _, l2, r2) = Fills.EscStrips(new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1080));
        Assert.Equal(RectI.Empty, l2); Assert.Equal(RectI.Empty, r2);
    }
}

public class ConfigUiTests {
    [Fact]
    public void fix_ui_and_fills_default_on() {
        Assert.True(WsConfig.Default.FixUi);
        Assert.True(WsConfig.Default.FixFills);
        WsConfig c = WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false, true, false, false);
        Assert.False(c.FixUi);
        Assert.False(c.FixFills);
    }
}

public class MinimapContentTests {
    [Fact]
    public void panel_centre_in_stock_ndc() {
        Assert.Equal((39 + 48) / 256.0 - 1.0, MinimapContent.PanelNdc(1, false), 6);   // top-left panel: -0.66
        Assert.Equal((377 + 48) / 256.0 - 1.0, MinimapContent.PanelNdc(4, false), 6);  // right panel: +0.66
        Assert.Equal(0.0, MinimapContent.PanelNdc(0, false));
    }

    [Fact]
    public void clip_translation_brings_the_content_back_over_the_panel() {
        // content at NDC o in the wide target lands at o (stock offset does not shrink with the aspect); the panel is
        // at o / k. The translation t = o (1/k - 1) moves it there: o + t == o / k. Entry [2][0] = -t (w = -z).
        foreach (double k in new[] { 4.0 / 3.0, 2.0 }) {
            double o = MinimapContent.PanelNdc(1, false);
            float m20 = MinimapContent.ProjM20(1, false, k);
            Assert.Equal(o / k, o + -m20, 5);
        }
        Assert.Equal(0f, MinimapContent.ProjM20(1, false, 1.0));
    }

    [Fact]
    public void minimap_camera_keeps_the_stock_aspect_unless_the_ui_fix_is_active() {
        // review M1: fix.ui off / UI hooks missing -> step 3's M4 (stock 16/9 from the chained original)
        float stock = (float)(1.0 * 3.0 * 0.25 * (16.0 / 9.0));
        float wide = Wide3DMath.CameraAspect(1f, 2560f / 1080f);
        Assert.Equal(stock, MinimapContent.CameraAspect(false, stock, wide));
        Assert.Equal(wide, MinimapContent.CameraAspect(true, stock, wide));
    }

    [Fact]
    public void ui_fix_is_inactive_with_fix_ui_off_or_not_wide() {
        var t = new SizeI(2560, 1080);
        Assert.True(UiMath.Active(WsConfig.Default, true, t));
        Assert.False(UiMath.Active(WsConfig.Default with { FixUi = false }, true, t));
        Assert.False(UiMath.Active(WsConfig.Default, false, t));
        Assert.False(UiMath.Active(WsConfig.Default with { Mode = WiderscreenMode.DependencyOnly }, true, t));
    }
}

public class LimitBarCullTests {
    [Fact]
    public void bias_is_a_multiple_of_4_covering_the_side_extent() {
        Assert.Equal(0, LimitBarCull.Bias(1.0));
        Assert.Equal(88, LimitBarCull.Bias(4.0 / 3.0));             // extent 86 -> 88
        Assert.Equal(256, LimitBarCull.Bias(2.0));
        Assert.Equal(330, LimitBarCull.UiShift(88));                // 88 x 3.75
        Assert.Equal(0x200, LimitBarCull.Imm(0));
        Assert.Equal(0x200 + 512, LimitBarCull.Imm(256));
    }

    [Theory]
    [InlineData(2.0, 700)]      // 32:9: P1 x 1400, in the right side strip (box half-width 960, window 1920)
    [InlineData(2.0, -900)]     // left strip, near the window edge
    [InlineData(2.0, 1500)]     // past the window edge: still culled
    [InlineData(4.0 / 3.0, 1250)]
    [InlineData(4.0 / 3.0, 0)]
    public void bar_on_screen_in_the_wide_view_is_drawn_and_lands_where_it_did(double k, int ui_x_stock) {
        int bias = LimitBarCull.Bias(k);
        int wide_x = UiMath.ProjectX(ui_x_stock, k);              // P1 for every caller
        int stock_ps2 = LimitBarCull.Ps2X(wide_x);
        int shifted_ps2 = LimitBarCull.Ps2X(wide_x + LimitBarCull.UiShift(bias));
        bool on_screen = Math.Abs(wide_x) <= 960 * k;
        Assert.Equal(on_screen, LimitBarCull.Drawn(shifted_ps2, LimitBarCull.Imm(bias)));
        Assert.InRange(LimitBarCull.Unbias(shifted_ps2, 0, bias) - stock_ps2, -1, 1);   // f32 rounding at most 1
    }

    [Fact]
    public void stock_bound_culls_a_bar_in_the_side_strip() {
        int wide_x = UiMath.ProjectX(700, 2.0);                    // x 1400: on screen, in the right strip
        Assert.False(LimitBarCull.Drawn(LimitBarCull.Ps2X(wide_x), LimitBarCull.IMM));
    }

    [Fact]
    public void unbias_keeps_behind_and_restores_untouched_fields() {
        Assert.Equal(LimitBarCull.BEHIND, LimitBarCull.Unbias(LimitBarCull.BEHIND, 7, 88));
        Assert.Equal(7, LimitBarCull.Unbias(LimitBarCull.SENTINEL, 7, 88));
        Assert.Equal(300, LimitBarCull.Unbias(388, 7, 88));
    }
}

public class GameSideAddressTests {
    private static string Ui() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return File.ReadAllText(Path.Combine(dir, "src/Xertrov.Widerscreen/WiderscreenModule.Ui.cs"));
    }

    [Fact]
    public void battle_actor_table_is_the_pointer_MsGetChr_reads() {
        // MsGetChr 0x00794020: add eax, [0x011334d4]; Fahrenheit alpha12's Globals.Battle.player_characters reads the
        // same pointer (get_at<nint>(0xD334D4)). A hand offset 0x9334D4 once left the P2 hook a no-op (review L6).
        string s = Ui();
        Assert.Contains("Fahrenheit.FFX.Globals.Battle.player_characters", s);
        Assert.DoesNotContain("0x9334D4", s);
    }

    [Fact]
    public void limit_bar_hook_and_cull_immediate_offsets() {
        string s = Ui();
        Assert.Contains("OFF_LIMIT_BAR_FLAG  = 0x395250", s);    // 0x00795250 MsGetChrLimitBarFlag
        Assert.Contains("OFF_CULL_LIMIT_BAR  = 0x39538B", s);    // 0x00795389 81 fb 00 02 00 00, imm32 at +2
    }

    [Fact]
    public void battle_digits_install_the_consumer_hook_and_scope_the_widened_box_to_its_draw() {
        string src = Ui();
        Assert.Contains("at<VoidFn>(OFF_DRAW_DAMAGE).hook(this, h_draw_damage)", src);
        Assert.Matches(@"(?s)private void h_draw_damage\(\) \{.*?if \(!_ui_active.*?OFF_DMG_REC_COUNT\) <= 0\).*?"
            + @"NumberCull\.DamageClip\(inherited, .*?\) is not Ps2Rect widened.*?"
            + @"box\[0\] = widened\.X0; box\[1\] = widened\.Y0; box\[2\] = widened\.X1; box\[3\] = widened\.Y1;\s*"
            + @"try \{ orig\(\); \}\s*finally \{\s*box\[0\] = inherited\.X0; box\[1\] = inherited\.Y0; "
            + @"box\[2\] = inherited\.X1; box\[3\] = inherited\.Y1;", src);
    }

    [Theory]
    [InlineData(256, 0, -256, 0, 768, 416)]
    [InlineData(0, 450, 0, -450, 512, 866)]
    [InlineData(86, 70, -86, -70, 598, 486)]
    public void battle_digits_expand_only_shifted_axes(int x, int y, int x0, int y0, int x1, int y1) =>
        Assert.Equal(new Ps2Rect(x0, y0, x1, y1), NumberCull.DamageClip(new(0, 0, 512, 416), x, y));

    [Theory]
    [InlineData(0, 0, 512, 416, 0, 0)]
    [InlineData(1, 0, 512, 416, 200, 0)]
    [InlineData(0, 1, 512, 416, 200, 0)]
    [InlineData(0, 0, 511, 416, 0, 200)]
    [InlineData(0, 0, 512, 415, 0, 200)]
    [InlineData(-1, 0, 512, 416, 200, 0)]
    [InlineData(0, -1, 512, 416, 200, 0)]
    [InlineData(0, 0, 513, 416, 0, 200)]
    [InlineData(0, 0, 512, 417, 0, 200)]
    [InlineData(0, 0, 256, 416, 200, 0)]
    [InlineData(-8, 0, 520, 416, 200, 0)]
    [InlineData(float.NaN, 0, 512, 416, 200, 0)]
    public void battle_digits_leave_stock_shape_or_nonstock_clip_alone(float x0, float y0, float x1, float y1, int x, int y) =>
        Assert.Null(NumberCull.DamageClip(new(x0, y0, x1, y1), x, y));

    [Theory]
    [InlineData(2560, 1080, -86, 0, 598, 416)]
    [InlineData(3840, 1080, -256, 0, 768, 416)]
    [InlineData(1440, 1080, 0, -70, 512, 486)]
    [InlineData(1080, 1920, 0, -450, 512, 866)]
    public void battle_digit_clip_matches_the_visible_band(int w, int h, int x0, int y0, int x1, int y1) {
        SizeI target = new(w, h);
        int x = NumberCull.Bias(UiMath.Widen(true, target));
        int y = UiMath.VerticalExtentPs2Ceil(Math.Max(1.0, Coordinates.GameSixteenByNine / (double)Wide3DMath.Ratio(target)));
        Assert.Equal(new Ps2Rect(x0, y0, x1, y1), NumberCull.DamageClip(new(0, 0, 512, 416), x, y));
    }

    [Fact]
    public void cull_immediates_point_at_the_cmp_operands() {
        string s = Ui();
        Assert.Contains("OFF_CULL_COUNTER    = 0x39F7F8", s);   // 0x0079f7f7 3d 09 02 00 00
        Assert.Contains("OFF_CULL_POPUP      = 0x39F947", s);   // 0x0079f945 81 fb 00 02 00 00
    }

    [Fact]
    public void the_subtitle_tag_reads_the_menu_flag_on_both_sides() {
        // 0x01340824 g_MovieFading, a dword: TkMenuMainLoop 0x008a9ca0 writes 1 at 0x008a9d8a (c7 05 24 08 34 01 01 00
        // 00 00) and 0 at 0x008a9fcb (a3 24 08 34 01), and nothing else writes it. The rule must be used where the group
        // is switched on (update_anchor) and where a window is tagged (the window hooks)
        string mod = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        Assert.Contains("OFF_G_MOVIE_FADING = 0xF40824;  // 0x01340824 g_MovieFading (dword;", mod);
        string anchor = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.Anchor.cs"));
        Assert.Contains("private static bool tk_menu_open() => *FhUtil.ptr_at<int>(OFF_G_MOVIE_FADING) != 0;", anchor);
        Assert.Equal(2, Regex.Matches(anchor, @"GroupStack\.Subtitle\(fmv_playing\(\), tk_menu_open\(\)\)").Count);
    }

    [Fact]
    public void the_dream_stock_is_kept_after_the_draws_gate() {
        // fix round 1, M1: a gated frame (flag clear, fade 1.0) returns before the game rewrites the records; keeping
        // them there would store the last widened records as "stock"
        string[] lines = Ui().Split('\n');
        int gate = Array.FindIndex(lines, l => l.Contains("if (!Dream.Draws(map, scen, level"));
        int save = Array.FindIndex(lines, l => l.Contains("_dream_stock.Save(dream_rec(0)"));
        Assert.True(gate >= 0 && save >= 0, "draw_dream's gate or save was not found");
        Assert.True(save > gate, $"the save (line {save + 1}) must come after the gate (line {gate + 1})");
        Assert.DoesNotContain("save_dream_stock", Ui());
    }

    [Fact]
    public void dream_alpha_immediate_is_the_layer_alphas_mov() {
        // 0x0063df83 c7 85 90 fd ff ff 6e 1e c8 5a: the imm32 sits 6 bytes after the opcode pair set_dream_alphas checks
        string s = Ui();
        Assert.Contains("OFF_DREAM_ALPHAS    = 0x23DF89", s);
        Assert.Contains("OFF_DRAW_DREAM      = 0x23DF70", s);
    }

    [Fact]
    public void native_screen_mode_switch_captures_the_monitor_before_the_game_moves_the_window() {
        string module = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        int begin = module.IndexOf("private void h_apply_screen_mode()", StringComparison.Ordinal);
        int capture = module.IndexOf("capture_windowed_placement(hwnd)", begin, StringComparison.Ordinal);
        int chain = module.IndexOf("chain_from(h_apply_screen_mode)", begin, StringComparison.Ordinal);
        int place = module.IndexOf("place_mode_window(hwnd, target", begin, StringComparison.Ordinal);
        Assert.True(begin < capture && capture < chain && chain < place);
    }

    [Fact]
    public void borderless_uses_the_window_monitor_and_its_captured_fallback() {
        string module = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        string modes = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.ScreenMode.cs"));
        Assert.Matches(@"(?s)private void h_apply_screen_mode\(\).*?bool wasWindowed = owned && WindowResizePolicy\.IsWindowed\([^\n]+;\s*if \(wasWindowed && AltEnterPolicy\.IsNonwindowed\(target\)\) \{\s*"
            + @"capture_windowed_placement\(hwnd\);.*?screen_monitor\(target, hwnd, _windowed_placement\.Monitor, out monitor\)", module);
        Assert.Matches(@"(?s)private static bool screen_monitor\([^\n]+\s*\{(?:(?!\n    \}).)*?"
            + @"\? MonitorFromWindow\(hwnd, MonitorDefaultToNearest\) : 0;", modes);
    }

    [Fact]
    public void windowed_mode_restores_the_saved_origin_without_resizing_before_remaximizing() {
        string modes = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.ScreenMode.cs"));
        Assert.Matches(@"(?s)else if \(target == AltEnterPolicy\.Windowed && _windowed_placement != default\) \{"
            + @"(?:(?!\n        \}).)*?monitor_info\(restore\.Monitor, out MonitorInfoEx savedMonitor\).*?"
            + @"WindowResizePolicy\.ClampOrigin\(.*?SetWindowPos\(hwnd, 0, x, y, 0, 0,\s*SWP_NOSIZE\b.*?"
            + @"if \(restore\.Maximized\) \{ ShowWindow\(hwnd, 3\); \}", modes);
    }

    [Fact]
    public void first_windowed_return_reuses_startup_memory_unless_a_video_pick_or_session_size_wins() {
        string module = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        Assert.Matches(@"(?s)private void h_apply_screen_mode\(\).*?if \(owned && target == AltEnterPolicy\.Windowed && !wasWindowed\s*"
            + @"&& !pendingPick && restore\.IsEmpty && _windowed_placement == default\).*?chain_from\(h_apply_screen_mode\).*?"
            + @"if \(restoreRemembered\) \{ restore_window_size\(\); \}.*?place_mode_window\(hwnd, target", module);
    }

    [Fact]
    public void native_screen_mode_switch_leaves_the_game_resolution_when_a_video_pick_is_pending() {
        string module = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        Assert.Matches(@"(?s)private void h_apply_screen_mode\(\).*?bool pendingPick = app != null && app\[AppDisplayModePending\] != 0;\s*"
            + @"SizeI nativeSize = haveMonitor && !pendingPick \? monitor_size\(target, &monitor\) : default;", module);
    }

    [Fact]
    public void monitor_sized_startup_sets_the_application_size_before_creating_the_window() {
        string module = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        int begin = module.IndexOf("private int h_create_window(", StringComparison.Ordinal);
        int size = module.IndexOf("set_app_client(app, startSize)", begin, StringComparison.Ordinal);
        int chain = module.IndexOf("chain_from(h_create_window)", begin, StringComparison.Ordinal);
        Assert.True(begin < size && size < chain);
    }

    private static string SrcDir() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return Path.Combine(dir, "src/Xertrov.Widerscreen");
    }

    [Fact]
    public void every_hook_call_uses_a_cached_link() {
        // step 6c: no FhCallHandle, chain_from, lock or dictionary lookup per hook call. Every call through fnptr
        // goes through a field (a captured local inside a hook's lambda) resolved once (??=). The "was the hook
        // installed" checks (fnptr != null, never called, run once from check_hooks) and the menu background's first
        // build are left as they are.
        // Fix round 1, L4: the scan reads statements, not lines (a call may wrap), and a "??=" inside a comment does
        // not count. A chained link (chain_from(h_x)) must belong to its own hook: (1) the location and the hook are
        // a pair this module registers (.hook(this, h_x) at that location), (2) its field is resolved in one place
        // only, (3) that place is h_x itself, or the one helper listed for it in HELPER_OF.
        var re_register = new Regex(@"(at<\w+>\(\w+\)|FhCall\.\w+)\.hook\(this,\s*(\w+)\)");
        var re_call = new Regex(@"(at<\w+>\(\w+\)|FhCall\.\w+)\.chain_from\(([\w!]+)\)");
        var re_field = new Regex(@"(\w+)\s*\?\?=");
        var re_member = new Regex(@"^    (?:public|private|internal|protected)\b[^=;]*?\b(\w+)\s*\(");
        var helper_of = new Dictionary<string, string> { ["black_bg"] = "h_black_bg", ["alpha_bg"] = "h_alpha_bg", ["draw_dream"] = "h_draw_dream" };
        string[] files = Directory.GetFiles(SrcDir(), "WiderscreenModule*.cs").Order().ToArray();
        string[][] src = files.Select(f => File.ReadAllLines(f)).ToArray();
        var registered = new HashSet<(string, string)>();
        foreach (string[] lines in src) {
            foreach (string l in lines) {
                foreach (Match m in re_register.Matches(Code(l))) { registered.Add((m.Groups[1].Value, m.Groups[2].Value)); }
            }
        }
        int calls = 0, chained = 0, helper_hits = 0;
        var resolved_in = new Dictionary<string, int>();
        for (int f = 0; f < files.Length; f++) {
            string[] lines = src[f];
            string name = Path.GetFileName(files[f]);
            for (int i = 0; i < lines.Length; i++) {
                string code = Code(lines[i]);
                if (!code.Contains(".fnptr!")) { continue; }
                calls++;
                // the statement: this line, plus the open lines before it (not ended by ; { or })
                string stmt = code;
                for (int k = i - 1; k >= 0 && k >= i - 5 && !IsClosed(Code(lines[k])); k--) { stmt = Code(lines[k]) + " " + stmt; }
                Assert.True(stmt.Contains("??="), $"{name}:{i + 1} resolves per call: {lines[i].Trim()}");
                Match c = re_call.Match(stmt);
                if (!c.Success || c.Groups[2].Value == "self!") { continue; }    // a direct callee, or a hook lambda's own link
                chained++;
                string loc = c.Groups[1].Value, hook = c.Groups[2].Value.TrimEnd('!'), field = re_field.Match(stmt).Groups[1].Value;
                Assert.True(registered.Contains((loc, hook)), $"{name}:{i + 1}: chain_from({hook}) at {loc}: not a hook this module registers there");
                Assert.NotEqual("", field);
                resolved_in[field] = resolved_in.GetValueOrDefault(field) + 1;
                string member = "";
                for (int k = i; k >= 0 && member == ""; k--) {
                    Match m = re_member.Match(Code(lines[k]));
                    if (m.Success) { member = m.Groups[1].Value; }
                }
                string owner = hook.StartsWith("_hd_") ? "h_" + hook[4..] : hook;
                bool by_helper = helper_of.TryGetValue(member, out string? serves) && serves == owner;
                Assert.True(member == owner || by_helper, $"{name}:{i + 1}: chain_from({hook}) is resolved in {member}, not in {owner}");
                if (by_helper) { helper_hits++; }
            }
        }
        Assert.True(calls >= 30 && chained >= 30, $"the scan found {calls} calls through fnptr, {chained} chained");
        Assert.Equal(helper_of.Count, helper_hits);                // every listed helper holds a link, or the list is stale
        foreach ((string field, int n) in resolved_in) { Assert.True(n == 1, $"{field} is resolved in {n} places"); }

        // the code part of a source line: a // inside a string is not a comment
        static string Code(string line) {
            bool in_string = false;
            for (int i = 0; i < line.Length; i++) {
                char ch = line[i];
                if (in_string) {
                    if (ch == '\\') { i++; } else if (ch == '"') { in_string = false; }
                } else if (ch == '"') {
                    in_string = true;
                } else if (ch == '/' && i + 1 < line.Length && line[i + 1] == '/') {
                    return line[..i];
                }
            }
            return line;
        }
        static bool IsClosed(string code) {
            string t = code.TrimEnd();
            return t.Length == 0 || t[^1] is ';' or '{' or '}';
        }
    }
}

public class DreamTests {
    [Fact]
    public void dream_covers_both_ends_of_a_square_target() {
        Assert.Equal(-161.77778f, Dream.TallY(0, 16.0 / 9), 4);
        Assert.Equal(208f, Dream.TallY(208, 16.0 / 9));
        Assert.Equal(577.77778f, Dream.TallY(416, 16.0 / 9), 4);
    }

    [Fact]
    public void draws_follows_the_game_gate() {
        Assert.True(Dream.Draws(0xa5, 0, 0, 1, 0.5f));                // Zanarkand flashback, fading in
        Assert.False(Dream.Draws(0xa5, 0, 0, 0, 0f));                 // flag clear: returns early
        Assert.False(Dream.Draws(0xa5, 0, 0, 1, 1.0f));               // fade 1.0: returns early
        Assert.True(Dream.Draws(0xa5, 0, 6, 0, 1.0f));                // level >= 6: not gated
        Assert.True(Dream.Draws(0x86, 0x38e, 0, 0, 1.0f));            // the one exempt case
    }

    [Fact]
    public void alphas_are_the_games_bytes_faded_and_truncated() {
        // 0x5ac81e6e: sparks 0x6e, grain 0x1e, vignette 0xc8, sepia 0x5a (0x0063e0bb.. read bytes 1, 3, 2, 0)
        Assert.Equal(0x1e, Dream.Alpha(Dream.NOISE_BYTE, true, 0f));
        Assert.Equal(0x5a, Dream.Alpha(Dream.SEPIA_BYTE, true, 0f));
        Assert.Equal(0xc8, Dream.Alpha(Dream.VIGNETTE_BYTE, true, 0f));
        Assert.Equal(0x6e, Dream.Alpha(Dream.SPARK_BYTE, true, 0f));
        Assert.Equal(100, Dream.Alpha(Dream.VIGNETTE_BYTE, true, 0.5f));
        Assert.Equal(45, Dream.Alpha(Dream.SEPIA_BYTE, true, 0.5f));   // 0x5a = 90 -> 45
    }

    [Fact]
    public void layers_cover_the_whole_window() {
        foreach (double k in new[] { 4.0 / 3.0, 2.0 }) {
            float e = UiMath.SideExtentPs2(k);
            Assert.Equal(-e, Dream.WideX(0f, k), 3);                  // left window edge
            Assert.Equal(512f + e, Dream.WideX(512f, k), 3);          // right window edge
            Assert.Equal(256f, Dream.WideX(256f, k));
        }
    }

    // ---- step 6c: bd4a024 review L2, L4, L5 ----

    private static float[] StockRecord() {
        // a layer record as the game writes it: the box 0,0..512,416; uv 0..1.875 x 0..1 (the grain's tiling)
        var r = new float[Dream.REC_FLOATS];
        r[8] = 512f; r[9] = 416f; r[10] = 1.875f; r[11] = 1f;
        return r;
    }

    [Fact]
    public void layers_reach_at_least_the_flat_fills_strips() {
        // the flat fills cover the side extent rounded up; a filter layer must never stop inside them (L4), and goes
        // no further than one PS2 unit past them
        foreach (double k in new[] { 1.0, (21.0 / 9.0) / (16.0 / 9.0), 4.0 / 3.0, (32.0 / 9.0) / (16.0 / 9.0), 2.0 }) {
            int e = UiMath.SideExtentPs2Ceil(k);
            (float x0, float x1) = Dream.LayerX(k);
            Assert.True(x0 <= -e && x1 >= 512 + e, $"k {k:0.####}: {x0}..{x1}, strips to {-e}..{512 + e}");
            Assert.True(x0 >= -e - 1 && x1 <= 512f + e + 1, $"k {k:0.####}: past the strips: {x0}..{x1}");
        }
        foreach (double ky in new[] { 1.0, 16.0 / 9.0, 2.0 }) {
            int e = UiMath.VerticalExtentPs2Ceil(ky);
            (float y0, float y1) = Dream.LayerY(ky);
            Assert.True(y0 <= -e && y1 >= 416 + e, $"ky {ky:0.####}: {y0}..{y1}, strips to {-e}..{416 + e}");
            Assert.True(y0 >= -e - 1 && y1 <= 416f + e + 1, $"ky {ky:0.####}: past the strips: {y0}..{y1}");
        }
        Assert.Equal((0f, 512f), Dream.LayerX(1.0));                  // 16:9: the game's own record, untouched
        Assert.Equal((0f, 416f), Dream.LayerY(1.0));
    }

    [Fact]
    public void widen_sets_the_edges_alphas_and_the_grain_span() {
        float[] grain = StockRecord();
        Dream.Widen(grain, 0x1e, 2.0, 1.0, tiled: true);
        Assert.Equal(-256f, grain[0]);                                // 21:9..: the whole window
        Assert.Equal(512f + 256f, grain[8]);
        Assert.Equal(0f, grain[1]);
        Assert.Equal(416f, grain[9]);
        Assert.Equal(1.875f * 2f, grain[10] - grain[2], 4);           // the grain keeps its texel size
        Assert.Equal(1f, grain[11] - grain[3], 4);
        Assert.Equal(0x1e, MemoryMarshal.Cast<float, int>(grain)[7]);
        Assert.Equal(0x1e, MemoryMarshal.Cast<float, int>(grain)[15]);

        float[] vignette = StockRecord();                             // a 0..1 texture: the quad stretches, not the texels
        vignette[10] = 1f;
        Dream.Widen(vignette, 0xc8, 2.0, 1.0, tiled: false);
        Assert.Equal((0f, 0f, 1f, 1f), (vignette[2], vignette[3], vignette[10], vignette[11]));
        Assert.Equal(-256f, vignette[0]);
        Assert.Equal(0xc8, MemoryMarshal.Cast<float, int>(vignette)[7]);
    }

    private static int Word(float[] rec, int i) => MemoryMarshal.Cast<float, int>(rec)[i];

    /// <summary>Everything but the two colour alphas (index 7 and 15) is as the game wrote it.</summary>
    private static void SameExceptAlphas(float[] want, float[] actual) {
        for (int i = 0; i < 16; i++) {
            if (i == 7 || i == 15) { continue; }
            Assert.Equal(want[i], actual[i]);
        }
    }

    [Fact]
    public void the_stock_records_come_back_when_the_fills_stop() {
        // L2: the pause branch draws the saved records as they are, so they must be the game's own once the fills are off
        var stock = new DreamStock();
        float[] grain = StockRecord(), vignette = StockRecord(), sepia = StockRecord(), spark = StockRecord();
        sepia[5] = 1.5f; spark[0] = 100f;
        Assert.False(stock.Restore(grain, vignette, sepia, spark));   // nothing kept yet: nothing is touched
        Assert.Equal(StockRecord(), grain);
        stock.Save(grain, vignette, sepia, 0x1e, 0xc8, 0x5a);
        Dream.Widen(grain, 0, 2.0, 16.0 / 9.0, true);
        Dream.Widen(vignette, 0, 2.0, 16.0 / 9.0, false);
        Assert.True(stock.Saved);
        Assert.True(stock.Restore(grain, vignette, sepia, spark));
        SameExceptAlphas(StockRecord(), grain);
        SameExceptAlphas(StockRecord(), vignette);
        Assert.Equal(1.5f, sepia[5]);                                 // untouched fields are copied as they were
        Assert.Equal(100f, spark[0]);                                 // no spark record kept: the spark is left alone
        Assert.False(stock.Saved);
        Assert.False(stock.Restore(grain, vignette, sepia, spark));   // once

        // the spark record is kept on the game's spark frames only: back to the game's, not to an older frame's
        stock.Save(grain, vignette, sepia, 0x1e, 0xc8, 0x5a);
        stock.SaveSpark(spark, 0x6e);
        spark[0] = 700f;
        Assert.True(stock.Restore(grain, vignette, sepia, spark));
        Assert.Equal(100f, spark[0]);
        stock.Save(grain, vignette, sepia, 0x1e, 0xc8, 0x5a);         // a later frame, no spark: the last kept spark returns
        spark[0] = 900f;
        Assert.True(stock.Restore(grain, vignette, sepia, spark));
        Assert.Equal(100f, spark[0]);
    }

    [Fact]
    public void the_kept_records_carry_the_alphas_the_game_would_have_used() {
        // fix round 1, M1: the game writes the records while the mod has the layer alphas' imm32 at 0 (its box-sized
        // draws are then invisible), so their colour alphas read 0. The kept copy gets Dream.Alpha's values for the
        // frame: put back as 0, the paused filter would vanish instead of returning to the game's own.
        var stock = new DreamStock();
        float[] grain = StockRecord(), vignette = StockRecord(), sepia = StockRecord(), spark = StockRecord();
        int ga = Dream.Alpha(Dream.NOISE_BYTE, gated: false, 0f), va = Dream.Alpha(Dream.VIGNETTE_BYTE, false, 0f),
            sa = Dream.Alpha(Dream.SEPIA_BYTE, false, 0f), pa = Dream.Alpha(Dream.SPARK_BYTE, false, 0f);
        Assert.Equal((0x1e, 0xc8, 0x5a, 0x6e), (ga, va, sa, pa));      // the four bytes of 0x5ac81e6e
        stock.Save(grain, vignette, sepia, ga, va, sa);
        stock.SaveSpark(spark, pa);
        Assert.Equal(0, Word(grain, 7));                             // the save does not touch the game's records
        Assert.True(stock.Restore(grain, vignette, sepia, spark));
        foreach ((float[] rec, int alpha) in new[] { (grain, ga), (vignette, va), (sepia, sa), (spark, pa) }) {
            Assert.Equal(alpha, Word(rec, 7));
            Assert.Equal(alpha, Word(rec, 15));
            Assert.Equal(0f, rec[4]);                                // rgb stays what the game wrote
        }
        // a gated level fading in: the byte x (1 - fade), truncated, as the game computes it
        stock.Save(grain, vignette, sepia, Dream.Alpha(Dream.NOISE_BYTE, true, 0.5f), Dream.Alpha(Dream.VIGNETTE_BYTE, true, 0.5f), sa);
        Assert.True(stock.Restore(grain, vignette, sepia, spark));
        Assert.Equal(0x0f, Word(grain, 7));
        Assert.Equal(0x64, Word(vignette, 7));
        Assert.Equal(sa, Word(sepia, 7));
    }

    [Fact]
    public void grain_keeps_its_texel_size() {
        (float u0, float u1) = Dream.WideU(0.3f, 0.3f + 1.875f, 2.0);
        Assert.Equal(1.875f * 2f, u1 - u0, 4);                        // twice the width -> twice the u span
        Assert.Equal(0.3f + 1.875f / 2f, (u0 + u1) / 2f, 4);           // about its centre
    }

    [Fact]
    public void sparks_spread_over_the_window() {
        Assert.Equal(-256f, Dream.SparkX(0.0, 2.0));
        Assert.Equal(256f, Dream.SparkX(0.5, 2.0));
        Assert.Equal(768f, Dream.SparkX(1.0, 2.0));
    }
}

public class UiFixSwitchTests {
    // Step 7 (L1): the UI fix itself is on only in full mode, with fix.ui on, and for a wide or tall target. The
    // layout callbacks no longer depend on it (design 2.7): they run in every picture and mode while the writer hooks
    // are installed (see LayoutScopeTests).
    [Theory]
    [InlineData(WiderscreenMode.Full, true, true, true)]
    [InlineData(WiderscreenMode.Full, true, false, false)]
    [InlineData(WiderscreenMode.Full, false, true, false)]
    [InlineData(WiderscreenMode.DependencyOnly, true, true, false)]
    [InlineData(WiderscreenMode.DependencyOnly, false, false, false)]
    public void ui_fix_is_on_in_full_mode_with_fix_ui_and_a_wide_or_tall_target(WiderscreenMode mode, bool fix_ui, bool wide, bool want) {
        WsConfig cfg = WsConfig.Default with { Mode = mode, FixUi = fix_ui };
        Assert.Equal(want, UiMath.Active(cfg, wide, new SizeI(2560, 1080)));    // 21:9
        Assert.Equal(want, UiMath.Active(cfg, wide, new SizeI(1440, 1080)));    // 4:3 (step 5b)
        Assert.Equal(want, UiMath.Active(cfg, wide, new SizeI(5120, 1440)));    // 32:9
        Assert.False(UiMath.Active(cfg, wide, new SizeI(1920, 1080)));          // 16:9: nothing to fix
        Assert.False(UiMath.Active(cfg, wide, new SizeI(0, 0)));                // no target yet
    }
}
