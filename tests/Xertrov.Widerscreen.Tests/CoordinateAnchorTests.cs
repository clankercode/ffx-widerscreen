using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 5 (design 2.2): the coordinate overloads with an anchor on each axis and a spread. They are
///     what a consumer places an overlay with so that it lands where widerscreen places its own groups.</summary>
public class CoordinateAnchorTests {
    private static readonly Anchor[] Xs = [Anchor.Left, Anchor.Centre, Anchor.Right];
    private static readonly VerticalAnchor[] Ys = [VerticalAnchor.Top, VerticalAnchor.Centre, VerticalAnchor.Bottom];
    private static readonly UiSpace[] Spaces = [UiSpace.Ps2, UiSpace.Ui720, UiSpace.Ui1080, UiSpace.Screen];
    private static readonly float[] Spreads = [0f, 0.25f, 0.3f, 0.5f, 0.75f, 0.9f, 1f];

    private static readonly SizeI[] Sizes = [
        new(2560, 1080),    // 21:9 (64:27)
        new(3440, 1440),    // 21:9 (43:18)
        new(5120, 1440),    // 32:9
        new(3840, 2160),    // 16:9
        new(1600, 1200),    // 4:3
        new(1440, 1080),    // 4:3
        new(1080, 1920),    // 9:16
        new(2000, 900),     // odd size
        new(1366, 768),     // wider than 16:9 by a hair
        new(1280, 1024),    // 5:4
    ];

    /// <summary>The layout the module reports for <paramref name="render"/> under <paramref name="kind"/>, built the
    ///     way the module builds it.</summary>
    private static ScreenLayout Layout(SizeI render, PolicyKind kind, UiAnchorMode mode = UiAnchorMode.Edges) => new() {
        Render = render, Box16x9 = WsState.UiBox(WsConfig.Default, render, kind),
        UiRegion = WsState.UiRegion(WsConfig.Default, render, kind), AnchorMode = mode,
    };

    /// <summary>Every size under each policy that can apply to it, plus the pillarbox (what a pre-rendered room or
    ///     dependency-only mode reports).</summary>
    public static IEnumerable<(string Name, ScreenLayout Layout)> Layouts() {
        foreach (SizeI size in Sizes) {
            yield return ($"{size} wide", Layout(size, PolicyKind.Wide));
            yield return ($"{size} tall", Layout(size, PolicyKind.Tall));
            yield return ($"{size} pillarbox", Layout(size, PolicyKind.Pillarbox16x9));
        }
    }

    /// <summary>The extents and the pixels per unit the module shifts the groups with: from the scene target while
    ///     the UI is widened, all zero in a pillarboxed picture (no room, and the spread is 0).</summary>
    private static (float Ex, float Ey, float Ppu) Units(ScreenLayout l) =>
        l.UiRegion == l.Box16x9 ? (0f, 0f, SpreadMath.PixelsPerUnit(l.Render))
                                : (SpreadMath.Extent(l.Render).X, SpreadMath.Extent(l.Render).Y, SpreadMath.PixelsPerUnit(l.Render));

    private static bool Near(PointF a, PointF b, float tol) => Math.Abs(a.X - b.X) <= tol && Math.Abs(a.Y - b.Y) <= tol;

    [Fact]
    public void the_shift_is_the_group_shift_to_the_pixel() {
        // For every placed group: what its quads get (GroupShift.Resolve, in pixels) and what the API says, for each
        // spread, in each picture
        int checks = 0;
        foreach ((string name, ScreenLayout l) in Layouts()) {
            (float ex, float ey, float ppu) = Units(l);
            foreach (string id in UiGroups.All.Where(id => id != UiGroups.FieldMinimap && UiGroups.Capabilities(id) != UiGroupCaps.None)) {
                (Anchor ax, VerticalAnchor ay) = UiGroups.NaturalAnchor(id);
                foreach (float spread in Spreads) {
                    GroupShift s = GroupShift.Resolve(new UiPlacement { Anchor = ax, VerticalAnchor = ay, Spread = spread }, ex, ey, ppu);
                    var groups = new PointF(s.Dx * ppu, s.Dy * ppu);
                    PointF api = Coordinates.AnchorShiftPx(l, ax, ay, spread);
                    Assert.True(Near(groups, api, 0.001f), $"{name}, {id}, spread {spread}: the groups move {groups}, the API says {api}");
                    checks++;
                }
            }
        }
        Assert.Equal(10 * 3 * 18 * 7, checks);           // 10 sizes, 3 pictures, 18 anchored placed groups, 7 spreads
    }

    [Fact]
    public void named_values() {
        // 21:9, 2560x1080: the box is 320 px from each edge; the automatic spread holds 0.75 through 43:18
        ScreenLayout w = Layout(new SizeI(2560, 1080), PolicyKind.Wide);
        Assert.Equal(new PointF(240f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Top, 0.75f));
        Assert.Equal(new PointF(-240f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Left, VerticalAnchor.Bottom, 0.75f));
        Assert.Equal(new PointF(320f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Centre, 1f));
        // 32:9, 5120x1440: 1280 px each side
        Assert.Equal(new PointF(640f, 0f), Coordinates.AnchorShiftPx(Layout(new SizeI(5120, 1440), PolicyKind.Wide), Anchor.Right, VerticalAnchor.Bottom, 0.5f));
        // 4:3, 1440x1080: 135 px above and below, nothing at the sides
        ScreenLayout t = Layout(new SizeI(1440, 1080), PolicyKind.Tall);
        Assert.Equal(new RectI(0, 135, 1440, 810), t.Box16x9);
        Assert.Equal(new PointF(0f, -135f), Coordinates.AnchorShiftPx(t, Anchor.Right, VerticalAnchor.Top, 1f));
        Assert.Equal(new PointF(0f, 135f), Coordinates.AnchorShiftPx(t, Anchor.Left, VerticalAnchor.Bottom, 1f));
        Assert.Equal(new PointF(0f, 0f), Coordinates.AnchorShiftPx(t, Anchor.Right, VerticalAnchor.Centre, 1f));
        // 9:16, 1080x1920: the box is 1080x607 at y 656
        ScreenLayout p = Layout(new SizeI(1080, 1920), PolicyKind.Tall);
        Assert.Equal(new PointF(0f, -656f), Coordinates.AnchorShiftPx(p, Anchor.Centre, VerticalAnchor.Top, 1f));
        // at 21:9 the 1.0 overloads and the 1.4 ones at spread 1 are the same, exactly
        Assert.Equal(Coordinates.ToScreen(w, UiSpace.Ui1080, new PointF(1880, 40), Anchor.Right),
                    Coordinates.ToScreen(w, UiSpace.Ui1080, new PointF(1880, 40), Anchor.Right, VerticalAnchor.Centre, 1f));
        // the sample's overlay: UI (1880, 40), right and top, at spread 0.75, lands at the box corner plus the shift
        Assert.Equal(new PointF(2440f, 40f), Coordinates.ToScreen(w, UiSpace.Ui1080, new PointF(1880, 40), Anchor.Right, VerticalAnchor.Top, 0.75f));
        Assert.Equal(new PointF(1960f, 40f), Coordinates.ToScreen(w, UiSpace.Ui1080, new PointF(1880, 40), Anchor.Left, VerticalAnchor.Top, 0.75f));   // 320 + 1880 - 240
    }

    [Fact]
    public void a_pillarboxed_picture_and_centre16x9_shift_nothing() {
        ScreenLayout pillar = Layout(new SizeI(2560, 1080), PolicyKind.Pillarbox16x9);
        Assert.Equal(pillar.Box16x9, pillar.UiRegion);
        foreach (Anchor x in Xs) {
            foreach (VerticalAnchor y in Ys) {
                Assert.Equal(new PointF(0f, 0f), Coordinates.AnchorShiftPx(pillar, x, y, 1f));
            }
        }
        ScreenLayout centre = Layout(new SizeI(2560, 1080), PolicyKind.Wide, UiAnchorMode.Centre16x9);
        Assert.NotEqual(centre.Box16x9, centre.UiRegion);                         // there is room; the setting says no
        foreach (Anchor x in Xs) {
            Assert.Equal(0f, Coordinates.AnchorShiftPx(centre, x, VerticalAnchor.Bottom, 0.75f).X);
        }
        // a wide picture still moves top/bottom groups there: ui.anchor is a horizontal rule (as for the groups)
        Assert.Equal(0f, Coordinates.AnchorShiftPx(centre, Anchor.Right, VerticalAnchor.Bottom, 0.75f).Y);
    }

    [Fact]
    public void half_a_pixel_rounds_away_from_zero_on_either_side() {
        // 1922 wide: 1 px between the box and each edge
        var l = new ScreenLayout { Render = new SizeI(1922, 1080), Box16x9 = new RectI(1, 0, 1920, 1080), UiRegion = new RectI(0, 0, 1922, 1080) };
        Assert.Equal(1f, Coordinates.AnchorShiftPx(l, Anchor.Right, VerticalAnchor.Centre, 0.5f).X);     // +0.5 -> 1
        Assert.Equal(-1f, Coordinates.AnchorShiftPx(l, Anchor.Left, VerticalAnchor.Centre, 0.5f).X);     // -0.5 -> -1
        Assert.Equal(0f, Coordinates.AnchorShiftPx(l, Anchor.Right, VerticalAnchor.Centre, 0.49f).X);
        Assert.Equal(0f, Coordinates.AnchorShiftPx(l, Anchor.Left, VerticalAnchor.Centre, 0f).X);
        Assert.False(float.IsNegative(Coordinates.AnchorShiftPx(l, Anchor.Left, VerticalAnchor.Centre, 0.1f).X));   // no -0
    }

    [Fact]
    public void a_spread_that_is_not_a_number_counts_as_zero_and_the_spread_is_not_clamped() {
        ScreenLayout w = Layout(new SizeI(2560, 1080), PolicyKind.Wide);
        Assert.Equal(new PointF(0f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Top, float.NaN));
        Assert.Equal(new PointF(0f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Top, float.PositiveInfinity));
        Assert.Equal(new PointF(0f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Top, float.NegativeInfinity));
        Assert.Equal(new PointF(640f, 0f), Coordinates.AnchorShiftPx(w, Anchor.Right, VerticalAnchor.Centre, 2f));
    }

    [Fact]
    public void from_screen_inverts_to_screen_for_every_anchor_and_spread() {
        foreach ((string name, ScreenLayout l) in Layouts()) {
            foreach (UiSpace space in Spaces) {
                foreach (Anchor x in Xs) {
                    foreach (VerticalAnchor y in Ys) {
                        foreach (float spread in new[] { 0f, 0.5f, 0.75f, 1f }) {
                            var p = new PointF(123.5f, 77.25f);
                            PointF back = Coordinates.FromScreen(l, space, Coordinates.ToScreen(l, space, p, x, y, spread), x, y, spread);
                            Assert.True(Near(p, back, 0.01f), $"{name}, {space}, {x}, {y}, {spread}: {p} came back {back}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void the_1_0_overloads_are_the_centre_spread_1_case() {
        // To the pixel. The one allowed difference: a size where the 16:9 box leaves an odd pixel at one side (1366x768,
        // 2000x900): the 1.0 shift counts the box's whole-pixel edges, this one follows the UI camera like the groups
        foreach ((string name, ScreenLayout l) in Layouts()) {
            foreach (UiSpace space in Spaces) {
                foreach (Anchor x in Xs) {
                    var p = new PointF(123.5f, 77.25f);
                    PointF a = Coordinates.ToScreen(l, space, p, x), b = Coordinates.ToScreen(l, space, p, x, VerticalAnchor.Centre, 1f);
                    Assert.True(Near(a, b, 1f), $"{name}, {space}, {x}: 1.0 gives {a}, 1.4 gives {b}");
                    PointF fa = Coordinates.FromScreen(l, space, p, x), fb = Coordinates.FromScreen(l, space, p, x, VerticalAnchor.Centre, 1f);
                    Assert.True(Near(fa, fb, 3f), $"{name}, {space}, {x}: 1.0 gives {fa}, 1.4 gives {fb}");
                    if ((l.UiRegion.W - l.Box16x9.W) % 2 == 0) {       // an even leftover: the same shift exactly
                        Assert.Equal((float)Coordinates.AnchorOffsetPx(l, x), Coordinates.AnchorShiftPx(l, x, VerticalAnchor.Centre, 1f).X);
                    }
                }
            }
        }
    }
}
