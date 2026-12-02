using Xunit;
using Xertrov.Widerscreen;

namespace Xertrov.Widerscreen.Tests;

public class MenuBgTests {
    private const float AU = 1920f, AV = 1024f;

    [Theory]
    [InlineData(960f, -161.7778f, 577.7778f)]
    [InlineData(1706.6667f, -449.3827f, 865.3827f)]
    public void menu_art_fills_tall_strips_without_covering_the_page(float half_height, float y0, float y1) {
        var p = MenuBg.Pieces(half_height / 540.0, MenuBgTransform.Identity, 0, AU, AV, 18, half_height - 540f);
        Assert.Equal(2, p.Count);
        Assert.Equal(y0, p[0].Min(v => v.Y), 3);
        Assert.Equal(0f, p[0].Max(v => v.Y), 3);
        Assert.Equal(416f, p[1].Min(v => v.Y), 3);
        Assert.Equal(y1, p[1].Max(v => v.Y), 3);
    }

    [Theory]
    [InlineData(1.0, 1.0, 1.0)]
    [InlineData(4.0 / 3.0, 1.0, 4.0 / 3.0)]   // 21:9: fills the width
    [InlineData(2.0, 1.0, 2.0)]               // 32:9
    [InlineData(1.0, 1.25, 1.25)]             // taller than 16:9 (5b): fills the height
    [InlineData(0.5, 0.5, 1.0)]               // never below 1
    public void fill_scale_covers_the_longer_axis(double kx, double ky, double want) =>
        Assert.Equal(want, MenuBg.FillScale(kx, ky), 9);

    [Fact]
    public void identity_corners_are_the_scaled_box() {
        (float X, float Y)[] c = MenuBg.Corners(2.0, MenuBgTransform.Identity);
        Assert.Equal((-1920f, -1080f), c[0]);
        Assert.Equal((1920f, -1080f), c[1]);
        Assert.Equal((1920f, 1080f), c[2]);
        Assert.Equal((-1920f, 1080f), c[3]);
    }

    [Fact]
    public void pieces_cover_only_the_side_strips_and_sample_the_scaled_art() {
        // 32:9: k = 2, side = 960 UI units each side; the art scaled 2x reaches x -1920..1920
        List<BgVertex[]> p = MenuBg.Pieces(2.0, MenuBgTransform.Identity, 960f, AU, AV, 0f);
        Assert.Equal(2, p.Count);
        foreach (BgVertex[] poly in p) {
            Assert.True(poly.Length >= 4);
            foreach (BgVertex v in poly) {
                bool left = v.X <= 0.001f, right = v.X >= 512f - 0.001f;
                Assert.True(left || right, $"x {v.X} inside the page");
                Assert.InRange(v.Y, -0.01f, 416.01f);
                Assert.InRange(v.U, -0.01f, AU + 0.01f);
                Assert.InRange(v.V, -0.01f, AV + 0.01f);
            }
        }
        // the left strip's outer edge (x -960 - 960 = -1920 UI = PS2 -256) shows the art's left edge; its inner edge
        // (x -960 UI = PS2 0) shows a quarter of the way in; the screen's vertical middle shows the art's middle row
        BgVertex[] l = p[0];
        Assert.Equal(0f, l.Where(v => Math.Abs(v.X - -256f) < 0.01f).Min(v => v.U), 2);
        Assert.Equal(AU / 4, l.Where(v => Math.Abs(v.X) < 0.01f).Max(v => v.U), 1);
        // the art is scaled 2x but only 1080 of its 2160 rows are on screen: v spans 256..768 (cropped top and bottom)
        Assert.Equal(AV / 4, l.Min(v => v.V), 1);
        Assert.Equal(AV * 3 / 4, l.Max(v => v.V), 1);
    }

    [Fact]
    public void inset_keeps_blur_taps_inside_the_art() {
        foreach (BgVertex[] poly in MenuBg.Pieces(4.0 / 3.0, MenuBgTransform.Identity, 320f, AU, AV, 18f)) {
            foreach (BgVertex v in poly) {
                Assert.InRange(v.U - 18f, -0.01f, AU + 0.01f); Assert.InRange(v.U + 18f, -0.01f, AU + 0.01f);
                Assert.InRange(v.V - 18f, -0.01f, AV + 0.01f); Assert.InRange(v.V + 18f, -0.01f, AV + 0.01f);
            }
        }
    }

    [Fact]
    public void the_dev_transform_moves_rotates_and_scales() {
        var off = new MenuBgTransform(1f, 1f, 0f, 100f, -50f);
        Assert.Equal((-1820f, -1130f), MenuBg.Corners(2.0, off)[0]);
        (float X, float Y)[] r = MenuBg.Corners(1.0, new MenuBgTransform(1f, 1f, 90f, 0f, 0f));
        Assert.Equal(540f, r[0].X, 2); Assert.Equal(-960f, r[0].Y, 2);    // top-left turns to the top right (clockwise)
        (float X, float Y)[] s = MenuBg.Corners(1.0, new MenuBgTransform(2f, 0.5f, 0f, 0f, 0f));
        Assert.Equal((-1920f, -270f), s[0]);
        // a rotated art still clips to the strips: every piece vertex lies in a strip
        foreach (BgVertex[] poly in MenuBg.Pieces(2.0, new MenuBgTransform(1f, 1f, 30f, 0f, 0f), 960f, AU, AV, 0f)) {
            foreach (BgVertex v in poly) { Assert.True(v.X <= 0.01f || v.X >= 511.99f); Assert.InRange(v.Y, -0.01f, 416.01f); }
        }
    }

    [Fact]
    public void bad_transform_values_fall_back_and_no_strip_draws_nothing() {
        MenuBgTransform t = new MenuBgTransform(float.NaN, -1f, float.PositiveInfinity, float.NaN, 3f).Sane();
        Assert.Equal(new MenuBgTransform(1f, 1f, 0f, 0f, 3f), t);
        Assert.Empty(MenuBg.Pieces(2.0, MenuBgTransform.Identity, 0f, AU, AV, 0f));
        // an art moved far off screen leaves the strips empty
        Assert.Empty(MenuBg.Pieces(1.0, new MenuBgTransform(1f, 1f, 0f, 0f, 1080f * 2), 320f, AU, AV, 0f));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(30f)]
    [InlineData(-120f)]
    public void pieces_have_the_game_s_winding(float rotate) {
        // the game's rect quad: bottom-left, bottom-right, top-right, top-left (live: the other winding drew nothing)
        BgVertex[] game = [new(0, 416, 0, 0), new(512, 416, 0, 0), new(512, 0, 0, 0), new(0, 0, 0, 0)];
        Assert.True(MenuBg.SignedArea(game) < 0);
        foreach (BgVertex[] poly in MenuBg.Pieces(2.0, new MenuBgTransform(1f, 1f, rotate, 0f, 0f), 960f, AU, AV, 0f)) {
            Assert.True(MenuBg.SignedArea(poly) < 0);
        }
        // a mirrored transform (negative scale is not allowed: Sane) cannot flip it either
        foreach (BgVertex[] poly in MenuBg.Pieces(4.0 / 3.0, new MenuBgTransform(2f, 0.5f, 90f, 30f, -40f), 320f, AU, AV, 18f)) {
            Assert.True(MenuBg.SignedArea(poly) < 0);
        }
    }

    [Fact]
    public void taps_are_a_3x3_box_or_one_sharp_tap() {
        Assert.Equal(9, MenuBg.TapOffsets(18f).Length);
        Assert.Contains((-18f, -18f), MenuBg.TapOffsets(18f));
        Assert.Equal([(0f, 0f)], MenuBg.TapOffsets(0f));
        Assert.Equal(MenuBg.MAX_BLUR, MenuBg.TapOffsets(1000f).Max(o => o.Du));
    }

    [Fact]
    public void fan_quads_cover_a_convex_polygon() {
        BgVertex V(float x, float y) => new(x, y, 0, 0);
        Assert.Single(MenuBg.FanQuads([V(0, 0), V(1, 0), V(1, 1), V(0, 1)]));
        var five = MenuBg.FanQuads([V(0, 0), V(2, 0), V(3, 1), V(2, 2), V(0, 2)]);
        Assert.Equal(2, five.Count);
        Assert.Equal(five[1].C, five[1].D);                         // odd tail: a repeated vertex (a triangle)
        Assert.Single(MenuBg.FanQuads([V(0, 0), V(1, 0), V(1, 1)]));
    }
}
