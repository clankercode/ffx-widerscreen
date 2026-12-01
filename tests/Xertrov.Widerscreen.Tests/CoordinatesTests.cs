using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class Fit16x9Tests {
    [Theory]
    [InlineData(1280, 720, 1280, 720)]     // exactly 16:9
    [InlineData(1920, 1080, 1920, 1080)]
    [InlineData(2560, 1080, 1920, 1080)]   // 21:9 -> pillarbox
    [InlineData(3440, 1440, 2560, 1440)]
    [InlineData(5120, 1440, 2560, 1440)]   // 32:9
    [InlineData(2000, 900, 1600, 900)]     // odd size
    [InlineData(1280, 1024, 1280, 720)]    // 5:4 -> letterbox
    [InlineData(1680, 1050, 1680, 945)]    // 16:10: 1680 * 0.0625 * 9 = 945
    [InlineData(1366, 768, 1365, 768)]     // wider than 16:9 by a hair: 768 / 9 * 16 = 1365.33 -> 1365
    public void matches_the_game_fit(int w, int h, int ew, int eh) {
        Assert.Equal(new SizeI(ew, eh), Coordinates.Fit16x9(new SizeI(w, h)));
    }

    [Fact]
    public void empty_in_empty_out() {
        Assert.Equal(SizeI.Zero, Coordinates.Fit16x9(SizeI.Zero));
        Assert.Equal(SizeI.Zero, Coordinates.Fit16x9(new SizeI(100, 0)));
    }

    [Fact]
    public void box_is_centred() {
        Assert.Equal(new RectI(320, 0, 1920, 1080), Coordinates.Box16x9(new SizeI(2560, 1080)));
        Assert.Equal(new RectI(200, 0, 1600, 900), Coordinates.Box16x9(new SizeI(2000, 900)));
        Assert.Equal(new RectI(1280, 0, 2560, 1440), Coordinates.Box16x9(new SizeI(5120, 1440)));
        Assert.Equal(new RectI(0, 140, 1280, 720), Coordinates.Box16x9(new SizeI(1280, 1000)));
        Assert.Equal(new RectI(0, 0, 1280, 720), Coordinates.Box16x9(new SizeI(1280, 720)));
    }

    [Fact]
    public void box_offset_rounds_an_odd_leftover_down() {
        Assert.Equal(new RectI(0, 0, 1365, 768), Coordinates.Box16x9(new SizeI(1366, 768)));    // leftover 1
        Assert.Equal(new RectI(200, 0, 1600, 900), Coordinates.Box16x9(new SizeI(2001, 900)));  // leftover 401
        Assert.Equal(new RectI(0, 140, 1280, 720), Coordinates.Box16x9(new SizeI(1280, 1001)));  // letterbox, leftover 281
    }

    [Theory]
    [InlineData(2000, 900, 200, 0, 1599, 900)]     // measured: 200/201 px bars (step-2 capture C), 1 px under the 1600 target
    [InlineData(3440, 1440, 440, 0, 2559, 1440)]   // 1 px under the 2560 target
    [InlineData(2999, 1000, 610, 0, 1777, 1000)]   // 1 px left of Box16x9's x 611
    [InlineData(2560, 1080, 320, 0, 1920, 1080)]
    [InlineData(1920, 1080, 0, 0, 1920, 1080)]     // exactly 16:9: the whole window
    [InlineData(1280, 720, 0, 0, 1280, 720)]
    [InlineData(1280, 1024, 0, 152, 1280, 720)]    // letterbox (5:4)
    public void output_viewport_matches_the_games_copy(int w, int h, int x, int y, int vw, int vh) {
        Assert.Equal(new RectI(x, y, vw, vh), Coordinates.OutputViewport(new SizeI(w, h)));
    }

    [Fact]
    public void output_viewport_empty_in_empty_out() {
        Assert.Equal(RectI.Empty, Coordinates.OutputViewport(SizeI.Zero));
    }

    [Theory]
    [InlineData(1280, 720, false)]
    [InlineData(1920, 1080, false)]
    [InlineData(1366, 768, true)]
    [InlineData(2560, 1080, true)]
    [InlineData(1280, 1024, false)]
    public void wider_than_16x9_uses_the_game_compare(int w, int h, bool wider) {
        Assert.Equal(wider, Coordinates.WiderThan16x9(new SizeI(w, h)));
    }

    [Fact]
    public void fit_aspect_centres_a_custom_box() {
        Assert.Equal(new RectI(0, 0, 2520, 1080), Coordinates.FitAspect(new SizeI(2520, 1080), 21.0 / 9));
        Assert.Equal(new RectI(1040, 0, 3040, 1440), Coordinates.FitAspect(new SizeI(5120, 1440), 19.0 / 9));
        Assert.Equal(new RectI(0, 0, 100, 50), Coordinates.FitAspect(new SizeI(100, 50), double.NaN));
        Assert.Equal(new RectI(0, 15, 100, 20), Coordinates.FitAspect(new SizeI(100, 50), 5.0));
    }
}

public class AnchorAndConversionTests {
    private static ScreenLayout wide(SizeI render, UiAnchorMode mode = UiAnchorMode.Edges) =>
        new() { Render = render, Box16x9 = Coordinates.Box16x9(render), UiRegion = new RectI(0, 0, render.W, render.H), AnchorMode = mode };

    [Fact]
    public void anchor_offsets_reach_the_edges() {
        ScreenLayout l = wide(new SizeI(2560, 1080));
        Assert.Equal(-320, Coordinates.AnchorOffsetPx(l, Anchor.Left));
        Assert.Equal(320, Coordinates.AnchorOffsetPx(l, Anchor.Right));
        Assert.Equal(0, Coordinates.AnchorOffsetPx(l, Anchor.Centre));
    }

    [Fact]
    public void centre16x9_mode_and_pillarbox_give_no_offset() {
        ScreenLayout c = wide(new SizeI(2560, 1080), UiAnchorMode.Centre16x9);
        Assert.Equal(0, Coordinates.AnchorOffsetPx(c, Anchor.Left));
        Assert.Equal(0, Coordinates.AnchorOffsetPx(c, Anchor.Right));
        var render = new SizeI(2560, 1080);
        var pillar = new ScreenLayout { Render = render, Box16x9 = Coordinates.Box16x9(render), UiRegion = Coordinates.Box16x9(render) };
        Assert.Equal(0, Coordinates.AnchorOffsetPx(pillar, Anchor.Left));
        Assert.Equal(0, Coordinates.AnchorOffsetPx(pillar, Anchor.Right));
    }

    [Fact]
    public void anchor_offset_in_ui_units() {
        // 5120x1440: box 2560 wide, shift 1280 px = 960 UI1080 units = 256 PS2 units = 640 UI720 units
        ScreenLayout l = wide(new SizeI(5120, 1440));
        Assert.Equal(960f, Coordinates.AnchorOffset(l, Anchor.Right, UiSpace.Ui1080), 3);
        Assert.Equal(-256f, Coordinates.AnchorOffset(l, Anchor.Left, UiSpace.Ps2), 3);
        Assert.Equal(640f, Coordinates.AnchorOffset(l, Anchor.Right, UiSpace.Ui720), 3);
        Assert.Equal(1280f, Coordinates.AnchorOffset(l, Anchor.Right, UiSpace.Screen), 3);
    }

    [Fact]
    public void convert_between_ui_spaces_matches_the_game_remaps() {
        // graphicUiRemapX2/Y2: x * 512 / 1920, y * 416 / 1080; graphicUiRemapX/Y: x * 512 / 1280, y * 416 / 720
        PointF p = Coordinates.Convert(new PointF(960, 540), UiSpace.Ui1080, UiSpace.Ps2);
        Assert.Equal(256f, p.X, 3);
        Assert.Equal(208f, p.Y, 3);
        PointF q = Coordinates.Convert(new PointF(640, 360), UiSpace.Ui720, UiSpace.Ps2);
        Assert.Equal(256f, q.X, 3);
        Assert.Equal(208f, q.Y, 3);
        PointF r = Coordinates.Convert(new PointF(1280, 720), UiSpace.Ui720, UiSpace.Ui1080);
        Assert.Equal(1920f, r.X, 3);
        Assert.Equal(1080f, r.Y, 3);
        Assert.Throws<ArgumentException>(() => Coordinates.Convert(p, UiSpace.Screen, UiSpace.Ps2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Coordinates.Convert(p, (UiSpace)9, UiSpace.Ps2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Coordinates.Convert(p, UiSpace.Ps2, (UiSpace)9));
    }

    [Fact]
    public void to_screen_places_ui_in_the_box() {
        ScreenLayout l = wide(new SizeI(2560, 1080));
        Assert.Equal(new PointF(320, 0), Coordinates.ToScreen(l, UiSpace.Ui1080, new PointF(0, 0)));
        Assert.Equal(new PointF(2240, 1080), Coordinates.ToScreen(l, UiSpace.Ui1080, new PointF(1920, 1080)));
        Assert.Equal(new PointF(1280, 540), Coordinates.ToScreen(l, UiSpace.Ps2, new PointF(256, 208)));
        // anchored: a left group's x 0 lands on the screen's left edge, a right group's x 1920 on the right edge
        Assert.Equal(0f, Coordinates.ToScreen(l, UiSpace.Ui1080, new PointF(0, 0), Anchor.Left).X);
        Assert.Equal(2560f, Coordinates.ToScreen(l, UiSpace.Ui1080, new PointF(1920, 0), Anchor.Right).X);
    }

    [Theory]
    [InlineData(UiSpace.Ps2, Anchor.Left)]
    [InlineData(UiSpace.Ui720, Anchor.Centre)]
    [InlineData(UiSpace.Ui1080, Anchor.Right)]
    [InlineData(UiSpace.Screen, Anchor.Right)]
    public void from_screen_inverts_to_screen(UiSpace space, Anchor anchor) {
        ScreenLayout l = wide(new SizeI(2000, 900));
        var p = new PointF(123.5f, 77.25f);
        PointF back = Coordinates.FromScreen(l, space, Coordinates.ToScreen(l, space, p, anchor), anchor);
        Assert.Equal(p.X, back.X, 3);
        Assert.Equal(p.Y, back.Y, 3);
    }

    [Fact]
    public void scale_is_uniform_for_16x9_spaces() {
        ScreenLayout l = wide(new SizeI(2000, 900));
        PointF s = Coordinates.Scale(l, UiSpace.Ui1080);
        Assert.Equal(s.X, s.Y, 5);
        Assert.Equal(1600f / 1920f, s.X, 5);
        PointF ps2 = Coordinates.Scale(l, UiSpace.Ps2);
        Assert.Equal(1600f / 512f, ps2.X, 5);
        Assert.Equal(900f / 416f, ps2.Y, 5);
    }
}
