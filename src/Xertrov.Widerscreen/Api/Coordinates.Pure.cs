// Coordinate helpers: the 16:9 box, anchor offsets and conversions between the game's UI spaces and screen pixels.
// Widerscreen's own fixes use exactly these functions, so other mods that place overlays with them line up with the
// game's UI.
//
// Facts used (ff33 research/ffx/2026-12-02-widerscreen-step2.md, FFX.exe build 25501027):
// - The scene target is the largest 16:9 box in the window, computed by PhyreScene_setResolutionScale 0x00652910:
//   ratio = f32(W) / f32(H) as f32; if ratio > f64 [0x00b43d68] (1.7777777910232544, the f32 16/9 widened):
//   W' = trunc(H / 9.0 * 16.0), else H' = trunc(W * 0.0625 * 9.0). Verified (disassembly 0x0065292f..0x006529a6).
// - The UI spaces: PS2 512x416 (g_GuScreenSize), 1280x720 and 1920x1080 layouts remapped to PS2 units by
//   graphicUiRemapX/Y 0x006447c0/0x00644800 (x * 512 / 1280, y * 416 / 720) and graphicUiRemapX2/Y2
//   0x006447e0/0x00644820 (x * 512 / 1920, y * 416 / 1080). Verified (decompile).
// - In stock 16:9 the UI box (1920x1080) covers the scene target, which the output copy places centred in the window.
// - The output copy's viewport is not the box: PostProcessManager_setNon16By9Viewport 0x00698750 redoes the fit in its
//   own float maths on the window size (application +0x26c/+0x270) and truncates x and width (or y and height)
//   separately, so it can be 1 px narrower than the scene target (2000x900: 1599 wide, 3440x1440: 2559) or 1 px further
//   left (2999x1000: x 610). Ported from the disassembly 0x0069877b..0x006988f2: inferred where the x87's extended
//   precision could round differently from doubles; the 2000x900 bars match the step-2 capture. The fit compares
//   with an aspect slot (f32 0x00c34154, 16/9 stock) that wide 3D changes; the narrower branch's 0.5625 is a constant
//   (f64 0x00b47c90), not the slot. Verified (disassembly 0x006987c0..0x006988a3).

namespace Xertrov.Widerscreen.Api;

/// <summary>Screen and UI coordinate maths.</summary>
public static class Coordinates {
    /// <summary>f64 at 0x00b43d68: the f32 value of 16/9, widened (the game's 16:9 compare).</summary>
    public const double GameSixteenByNine = 1.7777777910232544;

    /// <summary>The size of a UI space in its own units (<see cref="UiSpace.Screen"/> has no fixed size: returns 0x0).</summary>
    public static SizeI SpaceSize(UiSpace space) => space switch {
        UiSpace.Ps2 => new SizeI(512, 416),
        UiSpace.Ui720 => new SizeI(1280, 720),
        UiSpace.Ui1080 => new SizeI(1920, 1080),
        _ => SizeI.Zero,
    };

    /// <summary>The game's scene-target fit: the largest 16:9 size inside <paramref name="window"/>, with the game's
    ///     own float compare and truncation (PhyreScene_setResolutionScale 0x00652910). Empty in, empty out.</summary>
    public static SizeI Fit16x9(SizeI window) {
        if (window.IsEmpty) { return SizeI.Zero; }
        float ratio = (float)window.W / (float)window.H;
        if (ratio > GameSixteenByNine) {
            return new SizeI((int)((double)(float)window.H / 9.0 * 16.0), window.H);
        }
        return new SizeI(window.W, (int)((double)(float)window.W * 0.0625 * 9.0));
    }

    /// <summary>The centred 16:9 box inside <paramref name="render"/>: <see cref="Fit16x9"/>, centred (offsets rounded down).</summary>
    public static RectI Box16x9(SizeI render) {
        SizeI s = Fit16x9(render);
        if (s.IsEmpty) { return RectI.Empty; }
        return new RectI((render.W - s.W) / 2, (render.H - s.H) / 2, s.W, s.H);
    }

    /// <summary>f32 at 0x00c34154 (bytes 39 8e e3 3f): 16/9, the output copy's compare.</summary>
    private const float OutputSixteenByNine = 16f / 9f;

    /// <summary>The rectangle the game's output copy draws the scene target into, in window pixels
    ///     (PostProcessManager_setNon16By9Viewport 0x00698750), with the stock 16/9 in its aspect slot (0x00c34154):
    ///     the pillarbox (or letterbox) of a stock scene. See <see cref="OutputViewport(SizeI, float)"/>.</summary>
    public static RectI OutputViewport(SizeI window) => OutputViewport(window, OutputSixteenByNine);

    /// <summary>The rectangle the game's output copy draws the scene target into, in window pixels, with
    ///     <paramref name="slot_aspect"/> in its aspect slot f32 0x00c34154 (16/9 stock; while widerscreen shows a
    ///     scene wide, the wide scene target's f32(W) / f32(H)). PostProcessManager_setNon16By9Viewport 0x00698750:
    ///     r = f32(W) / f32(H) as f32. If r equals the slot: the whole window. Wider than the slot: k = f32(slot / r),
    ///     x = trunc((1 - k) * W * 0.5), width = trunc(k * W), full height. Narrower: k = f32(r * 0.5625), a constant
    ///     (f64 0x00b47c90) that ignores the slot, y = trunc((1 - k) * H * 0.5), height = trunc(k * H), full width.
    ///     Empty in, empty out.</summary>
    public static RectI OutputViewport(SizeI window, float slot_aspect) {
        if (window.IsEmpty) { return RectI.Empty; }
        float wf = window.W, hf = window.H;
        float r = wf / hf;
        if (r == slot_aspect) { return new RectI(0, 0, window.W, window.H); }
        if (!(slot_aspect > r)) {                           // fcom + test ah,0x41: slot <= r or unordered -> wider
            float k = (float)((double)slot_aspect * (1.0 / r));
            int x = (int)((1.0 - k) * wf * 0.5);
            return new RectI(x, 0, (int)((double)k * wf), window.H);
        } else {
            float k = (float)((double)r * 0.5625);
            int y = (int)((1.0 - k) * hf * 0.5);
            return new RectI(0, y, window.W, (int)((double)k * hf));
        }
    }

    /// <summary>The largest box of aspect <paramref name="aspect"/> (width / height) inside <paramref name="render"/>, centred.
    ///     Used for the custom aspect. A non-positive or non-finite aspect gives the whole render size.</summary>
    public static RectI FitAspect(SizeI render, double aspect) {
        if (render.IsEmpty) { return RectI.Empty; }
        if (!(aspect > 0) || double.IsInfinity(aspect)) { return new RectI(0, 0, render.W, render.H); }
        double r = (double)render.W / render.H;
        int w, h;
        if (r > aspect) { h = render.H; w = Math.Clamp((int)Math.Round(h * aspect), 1, render.W); }
        else { w = render.W; h = Math.Clamp((int)Math.Round(w / aspect), 1, render.H); }
        return new RectI((render.W - w) / 2, (render.H - h) / 2, w, h);
    }

    /// <summary>Whether <paramref name="size"/> is wider than the game's 16:9 (the same compare the game makes).</summary>
    public static bool WiderThan16x9(SizeI size) =>
        !size.IsEmpty && (float)size.W / (float)size.H > GameSixteenByNine;

    /// <summary>The horizontal shift in screen pixels that moves a group laid out in the 16:9 box to its anchor:
    ///     left edge of the UI region for <see cref="Anchor.Left"/>, right edge for <see cref="Anchor.Right"/>, 0 for
    ///     <see cref="Anchor.Centre"/>, and 0 for every anchor in <see cref="UiAnchorMode.Centre16x9"/>.</summary>
    public static int AnchorOffsetPx(ScreenLayout layout, Anchor anchor) {
        if (layout.AnchorMode == UiAnchorMode.Centre16x9 || layout.Box16x9.W <= 0 || layout.UiRegion.W <= 0) { return 0; }
        return anchor switch {
            Anchor.Left => layout.UiRegion.X - layout.Box16x9.X,
            Anchor.Right => layout.UiRegion.Right - layout.Box16x9.Right,
            _ => 0,
        };
    }

    /// <summary>The same shift as <see cref="AnchorOffsetPx"/>, in units of <paramref name="space"/> (x units).
    ///     <see cref="UiSpace.Screen"/> gives pixels.</summary>
    public static float AnchorOffset(ScreenLayout layout, Anchor anchor, UiSpace space) {
        int px = AnchorOffsetPx(layout, anchor);
        if (px == 0 || space == UiSpace.Screen) { return px; }
        return px * (float)SpaceSize(space).W / layout.Box16x9.W;
    }

    /// <summary>Converts a point between two UI spaces (not <see cref="UiSpace.Screen"/>): a per-axis scale.</summary>
    public static PointF Convert(PointF p, UiSpace from, UiSpace to) {
        if (from == UiSpace.Screen || to == UiSpace.Screen) {
            throw new ArgumentException("Convert maps between UI spaces; use ToScreen/FromScreen for screen pixels.");
        }
        if (!Enum.IsDefined(from) || !Enum.IsDefined(to)) {
            throw new ArgumentOutOfRangeException(Enum.IsDefined(from) ? nameof(to) : nameof(from), "not a UiSpace value");
        }
        if (from == to) { return p; }
        SizeI a = SpaceSize(from), b = SpaceSize(to);
        return new PointF(p.X * b.W / a.W, p.Y * b.H / a.H);
    }

    /// <summary>A point in <paramref name="space"/> to screen pixels: the UI space covers the 16:9 box, then the
    ///     anchor's shift applies. <see cref="UiSpace.Screen"/> in gives the point plus the shift.</summary>
    public static PointF ToScreen(ScreenLayout layout, UiSpace space, PointF p, Anchor anchor = Anchor.Centre) {
        float dx = AnchorOffsetPx(layout, anchor);
        if (space == UiSpace.Screen) { return new PointF(p.X + dx, p.Y); }
        RectI box = layout.Box16x9;
        SizeI s = SpaceSize(space);
        return new PointF(box.X + p.X * box.W / s.W + dx, box.Y + p.Y * box.H / s.H);
    }

    /// <summary>The inverse of <see cref="ToScreen"/> (same layout, space and anchor).</summary>
    public static PointF FromScreen(ScreenLayout layout, UiSpace space, PointF screen, Anchor anchor = Anchor.Centre) {
        float dx = AnchorOffsetPx(layout, anchor);
        if (space == UiSpace.Screen) { return new PointF(screen.X - dx, screen.Y); }
        RectI box = layout.Box16x9;
        if (box.W <= 0 || box.H <= 0) { return new PointF(0, 0); }
        SizeI s = SpaceSize(space);
        return new PointF((screen.X - dx - box.X) * s.W / box.W, (screen.Y - box.Y) * s.H / box.H);
    }

    /// <summary>Screen pixels per unit of <paramref name="space"/> (x, y). Uniform for the 16:9 spaces; the PS2 space
    ///     is not square (512x416 drawn into 16:9).</summary>
    public static PointF Scale(ScreenLayout layout, UiSpace space) {
        if (space == UiSpace.Screen) { return new PointF(1, 1); }
        SizeI s = SpaceSize(space);
        return new PointF((float)layout.Box16x9.W / s.W, (float)layout.Box16x9.H / s.H);
    }
}
