// The menu background beside the centred page (Max 2026-12-02; replaces step 4's stretched edge-band blur): the menu
// art drawn again behind the page, scaled uniformly to fill the width (or the height in a taller window), centred,
// cropped, blurred and darkened, then clipped to the side strips so the page itself is never drawn over. Dev settings
// add a transform over that scaling (scale x/y, rotate, offset). Pure geometry; the module draws the pieces.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step5.md): TODrawMenuBG 0x008f5c10 draws sheet 0x3e82 texels
// u 0..1920 (of 2048), v 0..1024 (of 1024) over the box 0,0..512,416 (PS2 units); graphicDrawUIElement 0x0063eee0 with
// screen = 1 maps PS2 (x, y) to UI units (x * 3.75 - 960, y * 2.5961537 - 540); kind 4 takes four free corners
// (x, y, u, v, rgba at +0, +0x20, +0x40, +0x60) drawn as triangles (0, 1, 3) and (3, 1, 2).

namespace Xertrov.Widerscreen;

/// <summary>The dev transform over the fill scaling (identity by default). Offsets in UI units (1920 across the box).</summary>
internal readonly record struct MenuBgTransform(float ScaleX, float ScaleY, float RotateDeg, float OffsetX, float OffsetY) {
    public static readonly MenuBgTransform Identity = new(1f, 1f, 0f, 0f, 0f);

    /// <summary>Non-finite or non-positive scales read as 1, non-finite angles and offsets as 0.</summary>
    public MenuBgTransform Sane() => new(
        float.IsFinite(ScaleX) && ScaleX > 0f ? ScaleX : 1f,
        float.IsFinite(ScaleY) && ScaleY > 0f ? ScaleY : 1f,
        float.IsFinite(RotateDeg) ? RotateDeg : 0f,
        float.IsFinite(OffsetX) ? OffsetX : 0f,
        float.IsFinite(OffsetY) ? OffsetY : 0f);
}

/// <summary>One vertex of a piece: position in PS2 units (the draw's screen mapping) and the art texel it shows.</summary>
internal readonly record struct BgVertex(float X, float Y, float U, float V);

/// <summary>One kind-4 quad of a piece, as <see cref="MenuBg.FanQuads"/> builds it (step 6c).</summary>
internal readonly record struct MenuBgQuad(BgVertex A, BgVertex B, BgVertex C, BgVertex D);

/// <summary>One blur tap with every quad drawn with it (step 6c): the cached geometry of a menu background.</summary>
internal readonly record struct MenuBgDraw((float Du, float Dv) Tap, MenuBgQuad[] Quads);

/// <summary>The menu background's geometry for the last inputs (step 6c): rebuilt only when the blur, the fill scale,
///     the transform or a strip width changes. The menu draw takes it from here, so nothing is allocated per draw.</summary>
internal sealed class MenuBgGeometryCache {
    private readonly record struct Key(float Blur, double Fill, MenuBgTransform Transform, float SideUi, float VerticalUi);
    private Key _key = new(float.NaN, 0.0, MenuBgTransform.Identity, -1f, -1f);
    private MenuBgDraw[] _draws = [];

    /// <summary>The draws for these inputs: the same array until an input changes (treat it as read-only).</summary>
    public MenuBgDraw[] Get(float blur, double fill, MenuBgTransform transform, float side_ui, float vertical_ui) {
        blur = float.IsFinite(blur) ? Math.Clamp(blur, 0f, MenuBg.MAX_BLUR) : 0f;
        transform = transform.Sane();
        var key = new Key(blur, fill, transform, side_ui, vertical_ui);
        if (key != _key) { _key = key; _draws = MenuBg.Geometry(blur, fill, transform, side_ui, vertical_ui); }
        return _draws;
    }
}

internal static class MenuBg {
    public const float UI_W = 1920f, UI_H = 1080f;
    public const float PS2_PER_UI_X = 1f / 3.75f, PS2_PER_UI_Y = 1f / 2.5961537f;
    /// <summary>Default blur step in texels: step 4's 3 x 3 box (the current look).</summary>
    public const float DEFAULT_BLUR = 18f;
    public const float MAX_BLUR = 64f;

    /// <summary>The uniform fill scale: the art covers the target's width (kx = target aspect / 16:9) or, in a taller
    ///     target, its height (ky); never below 1.</summary>
    public static double FillScale(double kx, double ky) => Math.Max(1.0, Math.Max(kx, ky));

    /// <summary>The 3 x 3 tap offsets (texels) for blur step <paramref name="step"/>; one tap (sharp) at 0.</summary>
    public static (float Du, float Dv)[] TapOffsets(float step) {
        if (!(step > 0f)) { return [(0f, 0f)]; }
        float s = Math.Min(step, MAX_BLUR);
        var o = new (float, float)[9];
        int i = 0;
        for (int dy = -1; dy <= 1; dy++) { for (int dx = -1; dx <= 1; dx++) { o[i++] = (dx * s, dy * s); } }
        return o;
    }

    /// <summary>Everything the background's draw needs that does not depend on the fade (step 6c): per tap, its offset
    ///     and the pieces' quads, in draw order (taps outer, pieces, fan quads inner, as before the cache). Empty when
    ///     nothing draws (no strips, or the transform moves the art off both strips).</summary>
    public static MenuBgDraw[] Geometry(float blur, double fill, MenuBgTransform t, float side_ui, float vertical_ui) {
        (float Du, float Dv)[] taps = TapOffsets(blur);
        float inset = Math.Min(Math.Max(float.IsFinite(blur) ? blur : 0f, 0f), MAX_BLUR);
        List<BgVertex[]> pieces = Pieces(fill, t, side_ui, Fills.ART_U, Fills.ART_V, inset, vertical_ui);
        if (pieces.Count == 0) { return []; }
        var draws = new MenuBgDraw[taps.Length];
        for (int i = 0; i < taps.Length; i++) {
            var quads = new List<MenuBgQuad>();
            foreach (BgVertex[] poly in pieces) {
                foreach ((BgVertex a, BgVertex b, BgVertex c, BgVertex d) in FanQuads(poly)) { quads.Add(new(a, b, c, d)); }
            }
            draws[i] = new(taps[i], quads.ToArray());
        }
        return draws;
    }

    /// <summary>The affine map from the unscaled art (UI units about the box centre, y down) to the screen (UI units):
    ///     scale by <paramref name="fill"/> x the transform's scales, rotate, then offset.</summary>
    public static (double A, double B, double C, double D, double Tx, double Ty) Matrix(double fill, MenuBgTransform t) {
        t = t.Sane();
        double r = t.RotateDeg * Math.PI / 180.0, cos = Math.Cos(r), sin = Math.Sin(r);
        double sx = fill * t.ScaleX, sy = fill * t.ScaleY;
        // y grows downward, so a positive angle turns clockwise on screen
        return (cos * sx, -sin * sy, sin * sx, cos * sy, t.OffsetX, t.OffsetY);
    }

    /// <summary>The art's four corners on screen (UI units): top-left, top-right, bottom-right, bottom-left.</summary>
    public static (float X, float Y)[] Corners(double fill, MenuBgTransform t) {
        var m = Matrix(fill, t);
        (float, float) map(double fx, double fy) {
            double x = (fx - 0.5) * UI_W, y = (fy - 0.5) * UI_H;
            return ((float)(m.A * x + m.B * y + m.Tx), (float)(m.C * x + m.D * y + m.Ty));
        }
        return [map(0, 0), map(1, 0), map(1, 1), map(0, 1)];
    }

    /// <summary>The pieces to draw for side strips <paramref name="side_ui"/> UI units wide: the transformed art
    ///     clipped to x -960 - side .. -960 (left) and 960 .. 960 + side (right), y -540 .. 540, as convex polygons whose
    ///     vertices carry PS2 positions and art texels (the art inset by <paramref name="inset"/> texels each side, so
    ///     blur taps never read outside it).</summary>
    public static List<BgVertex[]> Pieces(double fill, MenuBgTransform t, float side_ui, float art_u, float art_v, float inset, float vertical_ui = 0f) {
        var pieces = new List<BgVertex[]>();
        if (!(side_ui > 0f) && !(vertical_ui > 0f)) { return pieces; }
        (float X, float Y)[] quad = Corners(fill, t);
        var m = Matrix(fill, t);
        double det = m.A * m.D - m.B * m.C;
        if (Math.Abs(det) < 1e-12) { return pieces; }
        float u0 = inset, u1 = art_u - inset, v0 = inset, v1 = art_v - inset;
        float x = UI_W / 2, y = UI_H / 2;
        (float X0, float Y0, float X1, float Y1)[] strips = vertical_ui > 0f
            ? [(-x, -y - vertical_ui, x, -y), (-x, y, x, y + vertical_ui)]
            : [(-x - side_ui, -y, -x, y), (x, -y, x + side_ui, y)];
        foreach (var r in strips) {
            List<(float X, float Y)> poly = ClipRect(quad, r.X0, r.Y0, r.X1, r.Y1);
            if (poly.Count < 3) { continue; }
            var vs = new BgVertex[poly.Count];
            for (int i = 0; i < poly.Count; i++) {
                (float px, float py) = poly[i];
                double dx = px - m.Tx, dy = py - m.Ty;
                double ax = (m.D * dx - m.B * dy) / det, ay = (-m.C * dx + m.A * dy) / det;
                double fx = ax / UI_W + 0.5, fy = ay / UI_H + 0.5;
                vs[i] = new BgVertex((px + UI_W / 2) * PS2_PER_UI_X, (py + UI_H / 2) * PS2_PER_UI_Y,
                                     (float)(u0 + fx * (u1 - u0)), (float)(v0 + fy * (v1 - v0)));
            }
            if (SignedArea(vs) > 0) { Array.Reverse(vs); }   // the game's winding (culling keeps only that one)
            pieces.Add(vs);
        }
        return pieces;
    }

    /// <summary>Twice the signed area in PS2 units (y down). The game's own quads (graphicDrawUIElement's vertex order
    ///     for a rect: bottom-left, bottom-right, top-right, top-left) come out negative; the other winding is culled.</summary>
    public static double SignedArea(IReadOnlyList<BgVertex> p) {
        double a = 0;
        for (int i = 0; i < p.Count; i++) { BgVertex u = p[i], v = p[(i + 1) % p.Count]; a += (double)u.X * v.Y - (double)v.X * u.Y; }
        return a;
    }

    /// <summary>A convex polygon as kind-4 quads (drawn as triangles 0-1-3 and 3-1-2): quad (p0, pi, pi+1, pi+2) covers
    ///     the fan triangles (p0, pi, pi+1) and (p0, pi+1, pi+2) of a convex polygon; an odd tail repeats a vertex.</summary>
    public static List<(BgVertex A, BgVertex B, BgVertex C, BgVertex D)> FanQuads(BgVertex[] poly) {
        var quads = new List<(BgVertex, BgVertex, BgVertex, BgVertex)>();
        for (int i = 1; i + 1 < poly.Length; i += 2) {
            BgVertex c = poly[i + 1];
            BgVertex d = i + 2 < poly.Length ? poly[i + 2] : c;
            quads.Add((poly[0], poly[i], c, d));
        }
        return quads;
    }

    /// <summary>Sutherland-Hodgman: a convex <paramref name="poly"/> (any winding) clipped to the axis rect.</summary>
    public static List<(float X, float Y)> ClipRect(IReadOnlyList<(float X, float Y)> poly, float x0, float y0, float x1, float y1) {
        var p = new List<(float X, float Y)>(poly);
        p = Clip(p, v => v.X - x0, (a, b) => Lerp(a, b, (x0 - a.X) / (b.X - a.X)));
        p = Clip(p, v => x1 - v.X, (a, b) => Lerp(a, b, (x1 - a.X) / (b.X - a.X)));
        p = Clip(p, v => v.Y - y0, (a, b) => Lerp(a, b, (y0 - a.Y) / (b.Y - a.Y)));
        p = Clip(p, v => y1 - v.Y, (a, b) => Lerp(a, b, (y1 - a.Y) / (b.Y - a.Y)));
        return p;
    }

    private static (float X, float Y) Lerp((float X, float Y) a, (float X, float Y) b, float t) =>
        (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static List<(float X, float Y)> Clip(List<(float X, float Y)> p, Func<(float X, float Y), float> inside,
                                                 Func<(float X, float Y), (float X, float Y), (float X, float Y)> cut) {
        var o = new List<(float X, float Y)>();
        for (int i = 0; i < p.Count; i++) {
            (float X, float Y) a = p[i], b = p[(i + 1) % p.Count];
            bool ia = inside(a) >= 0, ib = inside(b) >= 0;
            if (ia) { o.Add(a); }
            if (ia != ib) { o.Add(cut(a, b)); }
        }
        return o;
    }
}
