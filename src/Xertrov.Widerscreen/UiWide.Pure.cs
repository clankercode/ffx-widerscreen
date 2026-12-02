// Pure maths behind the unstretched UI (step 4, fix group "ui"): the UI cameras' aspect, the minimap scissor in the
// centred 16:9 box, the 3D-anchored UI (projected points and the damage-number cull), and the full-screen fills
// (flat dims widened with matched side quads, textured menu backgrounds with a blurred side fill, the Esc backdrop
// strips). No Fahrenheit or game types.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step4.md, FFX.exe build 25501027, verified in Ghidra unless noted):
// - UI cameras: PCameraOrthographic objects embedded in the scene at +0xa84 (Tk UI) and +0x4fc (2D VFX); aspect +0x150,
//   half-height +0x154 (540), projection rebuilt by vtable slot 1. PhyreScene_initScene 0x0065f450 sets both to f32
//   16/9 (0x00b41cf0) once (0x0065f7ab, 0x0065f946). With aspect = the target's, the 1920x1080 UI box keeps its size
//   and lands centred (ortho width = 2 x 540 x aspect).
// - Minimap scissor getters, thiscall(scene), reading the live scene target's width W (+0x1c) and height (+0x20):
//   Size 0x0065e320 = trunc(f32(W*104) * 0.0625 * 9 / 416) (blitzball, scene byte 0 set: trunc(W * 120.25 * 0.0625 *
//   9 / 416)); X 0x0065e3f0 = trunc(f32(W) * base / 512), base 39 (types 1, 2), 377 (3, 4; 368.75 in blitzball), else 0;
//   Y 0x0065e560 = trunc(f32(W) * (96, blitzball 111) / 512); Top 0x0065e4a0 uses the height and calls Size directly.
// - PhyreScene_Project3DPointOntoScreen 0x006526a0, modes 0/1: out.x = trunc(960 * ndc_x), out.y = trunc(-540 *
//   ndc_y) (1920x1080 units about the centre; disassembly 0x0065286d..0x006528bc).
// - MsNumberDrawProcess 0x0079f660: counters drawn when (x + 9) <= 0x209 unsigned (cmp imm32 at 0x0079f7f8), popups
//   when x + w >= 0 and x <= 0x200 (cmp imm32 at 0x0079f947); x from actor +0xF3C, +0xF44 or the clamped +0xF4C
//   (MsCalcCursorPos 0x0079f380 clamps +0xF44 to 0x1b..0x1e5 into +0xF4C).
// - Flat dims: DrawBlackBackGround 0x008db870 one quad (0,0)-(512,416) black alpha 0x80; TODrawAlphaBG 0x008f3a50 four
//   bands x 0..512: y 40..120 (alpha a -> 0), 296..376 (0 -> a), 0..40 and 376..416 (a), kind 2.
// - Menu backgrounds: TODrawMenuBG 0x008f5c10 = TOMkpShapeXYWHUV(-2, 0, 0, 512, 416, 0, 0, 1920, 1024) (sheet 0x3e82,
//   u /2048, v /1024); TODrawMenuBGC2 0x008f5c60 the same through TOMkpShapeXYWHUVC2 with colours c0, c1 & 0xff000000.

using System.Runtime.InteropServices;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

internal static class UiMath {
    /// <summary>The PS2 screen the Tk path draws in.</summary>
    public const float PS2_W = 512f, PS2_H = 416f;

    /// <summary>Whether the UI fix applies: mode full, fix.ui on, the applied policy wide and the scene target wider
    ///     than 16:9. Otherwise every UI change is undone (stock).</summary>
    public static bool Active(WsConfig cfg, bool wide, SizeI target) =>
        cfg.Mode == WiderscreenMode.Full && cfg.FixUi && wide && !target.IsEmpty && Wide3DMath.Ratio(target) != Wide3DMath.SIXTEEN_BY_NINE_F32;

    /// <summary>Whether the UI fix is switched on in full mode, whatever the picture (step 6c). The FMV subtitle's
    ///     group is placed by it while a movie plays, when <see cref="Active"/> is false because movies are
    ///     pillarboxed; only what a consumer asks for applies then (the extents are 0).</summary>
    public static bool UiFixOn(WsConfig cfg) => cfg.Mode == WiderscreenMode.Full && cfg.FixUi;

    /// <summary>The UI cameras' aspect: the target's (f32 W / H) while active, else the game's own f32 16/9.</summary>
    public static float CameraAspect(bool active, SizeI target) =>
        active ? Wide3DMath.Ratio(target) : Wide3DMath.SIXTEEN_BY_NINE_F32;

    /// <summary>How much wider than the 16:9 box the target is (target aspect / 16:9); 1 when not active.</summary>
    public static double Widen(bool active, SizeI target) =>
        active ? Math.Max(1.0, (double)Wide3DMath.Ratio(target) / Coordinates.GameSixteenByNine) : 1.0;

    /// <summary>The extra width at each side of the centred box, in PS2 units: 256 (k - 1). 80 at 21:9 (2560x1080),
    ///     256 at 32:9.</summary>
    public static float SideExtentPs2(double k) => k <= 1.0 ? 0f : (float)(256.0 * (k - 1.0));

    /// <summary>The same in whole PS2 units, rounded up so a widened fill always reaches the window edge.</summary>
    public static int SideExtentPs2Ceil(double k) => (int)Math.Ceiling(SideExtentPs2(k) - 1e-4);

    public const float STOCK_HALF_HEIGHT = 540f;

    public static float HalfHeight(double ky) => (float)(STOCK_HALF_HEIGHT * ky);
    public static int VerticalExtentPs2Ceil(double ky) => (int)Math.Ceiling(208.0 * (ky - 1.0) - 1e-4);
    public static int ProjectY(int y, double ky) => ProjectX(y, ky);

    /// <summary>Project3DPointOntoScreen's x (1920x1080 units about the centre) for a Hor+ camera with the UI box
    ///     centred: the game maps NDC x to 960 units, the wide view needs 960 k.</summary>
    public static int ProjectX(int x, double k) => k == 1.0 ? x : (int)Math.Round(x * k, MidpointRounding.AwayFromZero);
}

/// <summary>The minimap scissor getters computed for the centred 16:9 box instead of the whole target.</summary>
internal static class MinimapScissor {
    /// <summary>The 16:9 box's width and left edge inside a target, in pixels: the game's own fit (largest 16:9),
    ///     centred, left rounded down. A target that is not wider than 16:9 gives (W, 0): stock.</summary>
    public static (int W, int Left) Box(SizeI target) {
        if (!Coordinates.WiderThan16x9(target)) { return (target.W, 0); }
        SizeI s = Coordinates.Fit16x9(target);
        return (s.W, (target.W - s.W) / 2);
    }

    /// <summary>PhyreScene_getMinimapViewportSize 0x0065e320 with box width <paramref name="w"/>.</summary>
    public static int Size(int w, bool blitz) {
        if (blitz) { return (int)((double)(uint)w * 120.25 * 0.0625 * 9.0 / 416.0); }
        float f = (float)(w * 0x68);
        return (int)((double)f * 0.0625 * 9.0 / 416.0);
    }

    /// <summary>Stock minimap top recomputed in the centred band, including the offset where tall.</summary>
    public static int Top(SizeI target, int type, bool blitz) {
        RectI band = Coordinates.Box16x9(target);
        double base_y = type switch { 1 or 2 or 3 or 4 when blitz => 316.125, 1 or 3 => 136, 2 or 4 => 384, _ => 0 };
        return band.Y + band.H - (int)(band.H - base_y * band.H / 416.0) - Size(band.W, blitz);
    }

    /// <summary>The base x (PS2 units) for a minimap type (scene +0x74).</summary>
    public static float XBase(int type, bool blitz) => type switch {
        1 or 2 => 39f,
        3 or 4 => blitz ? 368.75f : 377f,
        _ => 0f,
    };

    /// <summary>PhyreScene_getMinimapViewportX 0x0065e3f0 with box width <paramref name="w"/>, moved by the box's
    ///     left edge.</summary>
    public static int X(int w, int left, int type, bool blitz) =>
        (int)((double)(float)w * XBase(type, blitz) * 0.001953125) + left;

    /// <summary>PhyreScene_getMinimapViewportY 0x0065e560 with box width <paramref name="w"/> (the game takes this
    ///     y from the width too).</summary>
    public static int Y(int w, bool blitz) => (int)((double)(float)w * (blitz ? 111f : 96f) * 0.001953125);
}

/// <summary>The minimap's 3D content. Its camera (scene +0x654) draws into a viewport the size of the whole target, and
///     the content sits at a fixed NDC offset o (the panel's centre) that does not scale with the camera aspect, so
///     in a target k times wider than 16:9 it lands k times further from the centre than the centred panel. A clip
///     translation of t = o (1/k - 1) (projection row 2, column 0 = -t, since w = -z) puts it back.</summary>
internal static class MinimapContent {
    /// <summary>The panel centre's x in stock NDC (-1..1 over the 16:9 box) for a minimap type: x base + half the
    ///     scissor width (96, blitzball 111), over 512.</summary>
    public static double PanelNdc(int type, bool blitz) {
        float xb = MinimapScissor.XBase(type, blitz);
        if (xb == 0f) { return 0.0; }
        double half = (blitz ? 111.0 : 96.0) / 2.0;
        return (xb + half) / 256.0 - 1.0;
    }

    /// <summary>The minimap camera's aspect (+0x654, +0x150) in a wide 3D scene (review M1). While the UI fix is
    ///     active: the target's, like the main camera (<paramref name="widened"/>), with the clip translation
    ///     (<see cref="ProjM20"/>) moving the content over the centred panel. Otherwise the stock value the chained
    ///     original stored (<paramref name="stock"/>): in the full-target viewport the map then scales with the
    ///     stretched panel (step 3 review M4).</summary>
    public static float CameraAspect(bool ui_active, float stock, float widened) => ui_active ? widened : stock;

    /// <summary>The projection entry [2][0] (index 8) for widen factor <paramref name="k"/>: -t, t = o (1/k - 1).</summary>
    public static float ProjM20(int type, bool blitz, double k) =>
        k <= 1.0 ? 0f : (float)(-(PanelNdc(type, blitz) * (1.0 / k - 1.0)));
}

/// <summary>The damage-number cull, widened: actors' x are biased by <c>Bias</c> before MsNumberDrawProcess runs and
///     the records it appends are moved back by the same amount; the two upper bounds grow by 2 x Bias.</summary>
internal static class NumberCull {
    /// <summary>The stock immediates at 0x0079f7f8 (counters, unsigned x + 9) and 0x0079f947 (popups, signed x).</summary>
    public const int COUNTER_IMM = 0x209, POPUP_IMM = 0x200;
    /// <summary>MsCalcCursorPos's clamp of the popup base x (+0xF44 -> +0xF4C).</summary>
    public const int CLAMP_LO = 0x1b, CLAMP_HI = 0x1e5;
    /// <summary>+0xF3C reads this when the actor's target point is behind the camera.</summary>
    public const int BEHIND = -0x200;

    /// <summary>The bias (PS2 units) for a widen factor: the side extent, whole units.</summary>
    public static int Bias(double k) => UiMath.SideExtentPs2Ceil(k);

    public static int CounterImm(int bias) => COUNTER_IMM + 2 * bias;
    public static int CounterYImm(int bias) => 0x1b1 + 2 * bias;
    public static int PopupYImm(int bias) => 0x1a0 + 2 * bias;
    public static int ClampY(int raw_y, int bias) => Math.Clamp(raw_y, 0x22 - bias, 0x187 + bias);

    public static int PopupImm(int bias) => POPUP_IMM + 2 * bias;

    /// <summary>Expand only the stock full-band Tk clip, using the same extents as the digit cull.</summary>
    public static Ps2Rect? DamageClip(Ps2Rect inherited, int x, int y) =>
        (x != 0 || y != 0) && inherited == new Ps2Rect(0, 0, 512, 416)
            ? new Ps2Rect(-x, -y, 512 + x, 416 + y) : null;

    /// <summary>The clamped popup base x for a wider screen: the game's clamp moved out by the bias each side.</summary>
    public static int ClampX(int raw_x, int bias) => Math.Clamp(raw_x, CLAMP_LO - bias, CLAMP_HI + bias);
}

/// <summary>Review M2: the enemy limit bar's cull, widened. MsGetChrLimitBarFlag 0x00795250 projects the actor
///     (P1, UI units about the centre), converts x to PS2 units (x / 3.75 + 256, truncated) and drops the bar when
///     that x is above 0x200 unsigned (cmp ebx, 0x200 / ja at 0x00795389, imm32 at 0x0079538b; negative x too). While
///     it runs, P1's x is shifted right by <see cref="UiShift"/> UI units (= <see cref="Bias"/> PS2 units), the bound
///     grows by 2 x Bias, and the x it stores at +0xF54 gets the bias back.</summary>
internal static class LimitBarCull {
    /// <summary>The stock immediate at 0x0079538b.</summary>
    public const int IMM = 0x200;
    /// <summary>+0xF54 when the actor's point is behind the camera (the flag is 0, nothing drawn).</summary>
    public const int BEHIND = -0x200;
    /// <summary>A value MsGetChrLimitBarFlag never stores, put in +0xF54 before the call: still there afterwards means
    ///     it returned early (no bar, or magic 0x130/0x254) and wrote nothing.</summary>
    public const int SENTINEL = int.MinValue + 0x5A5A;

    /// <summary>The bias in PS2 units: the side extent rounded up to a multiple of 4, so the UI shift (3.75 x bias) is
    ///     a whole number of UI units and the truncated PS2 x moves by exactly the bias.</summary>
    public static int Bias(double k) { int e = UiMath.SideExtentPs2Ceil(k); return (e + 3) / 4 * 4; }

    /// <summary>The same in P1's UI units (1920 / 512 = 3.75 per PS2 unit).</summary>
    public static int UiShift(int bias) => bias * 15 / 4;

    public static int Imm(int bias) => IMM + 2 * bias;

    /// <summary>The PS2 x the game computes from P1's x: trunc(x / 3.75 + 256) (0x0079532d..0x00795342; f32 maths,
    ///     ftol truncates).</summary>
    public static int Ps2X(int ui_x) => (int)(ui_x / 3.75f + 256.0);

    public static int Ps2Y(int ui_y) => (int)(ui_y / (1080f / 416f) + 208f);

    /// <summary>Let stock X/behind checks run with a proxy Y only where the stock Y guard would reject a visible bar.</summary>
    public static bool NeedsTallProxy(int y, int extent) => extent > 0 &&
        (y < 10 || y > 406) && y >= 10 - extent && y <= 406 + extent;

    /// <summary>The game's test: drawn when x is 0..imm (unsigned compare).</summary>
    public static bool Drawn(int ps2_x, int imm) => (uint)ps2_x <= (uint)imm;

    /// <summary>+0xF54 after the call: the sentinel -> <paramref name="saved"/> (nothing was written); behind (-0x200)
    ///     stays; anything else gets the bias taken back off.</summary>
    public static int Unbias(int after, int saved, int bias) =>
        after == SENTINEL ? saved : after == BEHIND ? BEHIND : after - bias;
}

/// <summary>A Tk quad in PS2 units: x0, y0, x1, y1.</summary>
internal readonly record struct Ps2Rect(float X0, float Y0, float X1, float Y1);

/// <summary>One band of a flat dim: y0..y1 and the alpha bytes of the record's two colours (colour 0 at +0x10, colour
///     1 at +0x30), as the original writes them.</summary>
internal readonly record struct DimBand(float Y0, float Y1, int Alpha0, int Alpha1);

internal static class Fills {
    /// <summary>TODrawAlphaBG's four bands for alpha <paramref name="a"/>, in its draw order (colour 0 / colour 1
    ///     alpha: a / 0, 0 / a, a / a, a / a; drawn with kind 2, a vertical gradient).</summary>
    ///     <remarks>Step 6c: one array per thread, rewritten for the alpha asked (the dim draws on the game thread
    ///     and reads it before the next call), so a draw allocates nothing. Read-only for that reason (fix round 1,
    ///     L5): a caller that kept the array would see it change under it.</remarks>
    public static ReadOnlySpan<DimBand> AlphaBgBands(int a) {
        DimBand[] bands = s_alpha_bands ??= new DimBand[4];
        bands[0] = new(40f, 120f, a, 0);
        bands[1] = new(296f, 376f, 0, a);
        bands[2] = new(0f, 40f, a, a);
        bands[3] = new(376f, 416f, a, a);
        return bands;
    }
    [ThreadStatic] private static DimBand[]? s_alpha_bands;

    /// <summary>The two side strips of a full-width quad: left (-e .. 0) and right (512 .. 512 + e).</summary>
    public static (Ps2Rect Left, Ps2Rect Right) Sides(float e, float y0, float y1) =>
        (new Ps2Rect(-e, y0, 0f, y1), new Ps2Rect(UiMath.PS2_W, y0, UiMath.PS2_W + e, y1));

    public static (Ps2Rect Top, Ps2Rect Bottom) VerticalStrips(float extent) =>
        (new(0f, -extent, UiMath.PS2_W, 0f), new(0f, UiMath.PS2_H, UiMath.PS2_W, UiMath.PS2_H + extent));

    // ---- the menu background beside the page (MenuBg.Pure.cs): the art sheet, taps, darkening ----

    /// <summary>The menu art's sheet coordinates (TODrawMenuBG: u 0..1920 of 2048, v 0..1024 of 1024).</summary>
    public const float ART_U = 1920f, ART_V = 1024f;
    /// <summary>The darkening of the side fill as a black quad's alpha (Tk byte): measured live (Triangle menu,
    ///     2560x1080) as strips x 0.70 of the undarkened fill, the "Blurred" mockup's 0.7. Since review L2 it is folded
    ///     into the taps' colour (<see cref="TAP_RGB"/>) so it never darkens what lies under a fading fill.</summary>
    public const int DARKEN_ALPHA = 0x26;
    /// <summary>The taps' rgb byte: 0x80 (the art at its own brightness) x (1 - DARKEN_ALPHA / 0x80) = 0x5A.</summary>
    public const int TAP_RGB = 0x80 - DARKEN_ALPHA;

    /// <summary>Review L2: the alpha byte of tap <paramref name="i"/> (0-based) of <paramref name="n"/> when the art
    ///     draws at <paramref name="fade"/> (0..1). Weight w = f / (n - (n - j) f) for j = i + 1, so the strip ends as
    ///     f x mean(taps) + (1 - f) x what was under it: the same lerp as the faded art. f = 1: w = 1 / j.</summary>
    public static int TapAlpha(int i, int n, double fade) {
        double f = Math.Clamp(fade, 0.0, 1.0);
        if (f <= 0) { return 0; }
        int j = i + 1;
        return (int)Math.Round(0x80 * f / (n - (n - j) * f));
    }

    /// <summary>The fade of the menu art: min(a0, a1) / 0x80 of the colours the game drew it with (TODrawMenuBG: 0x80;
    ///     TODrawMenuBGC2: c0, c1), 0..1.</summary>
    public static double Fade(uint c0, uint c1) => Math.Clamp(Math.Min(c0 >> 24, c1 >> 24) / (double)0x80, 0.0, 1.0);

    /// <summary>A tap's colour word: rgb <see cref="TAP_RGB"/> (the art darkened) and alpha <paramref name="a"/> (the
    ///     tap's weight); the menu blend (ONE, INV_SRC_ALPHA, premultiplied) lays the darkened art over what is
    ///     there with weight a / 0x80.</summary>
    public static uint TapColour(int a) =>
        (uint)TAP_RGB * 0x010101u | (uint)Math.Clamp(a, 0, 255) << 24;

    /// <summary>A Tk colour word (r, g, b, a bytes from the low end) with every channel = <paramref name="c"/>.</summary>
    public static uint Grey(int c) { uint b = (uint)Math.Clamp(c, 0, 255); return b | b << 8 | b << 16 | b << 24; }

    // ---- Esc (Iggy) backdrop ----

    /// <summary>The Esc backdrop as measured at the Iggy box edge (ffx-uiwide; re-measured natively in step 4): plain
    ///     black at alpha 0.75.</summary>
    public const float ESC_DIM_ALPHA = 0.75f;

    /// <summary>The scene output minus the Iggy band (window pixels), never including the black bars.</summary>
    public static (RectI Top, RectI Bottom, RectI Left, RectI Right) EscStrips(RectI output, RectI iggy) {
        int x0 = Math.Max(output.X, iggy.X), x1 = Math.Min(output.Right, iggy.Right);
        int y0 = Math.Max(output.Y, iggy.Y), y1 = Math.Min(output.Bottom, iggy.Bottom);
        if (x0 >= x1 || y0 >= y1) { return (RectI.Empty, RectI.Empty, RectI.Empty, RectI.Empty); }
        // With an odd band height the centred Iggy dim raster starts and ends one row below the integer rect.
        if ((iggy.H & 1) != 0) {
            if (y0 > output.Y) { y0++; }
            if (y1 < output.Bottom) { y1++; }
        }
        return (rect(output.X, output.Y, output.Right, y0), rect(output.X, y1, output.Right, output.Bottom),
                rect(output.X, y0, x0, y1), rect(x1, y0, output.Right, y1));

        static RectI rect(int left, int top, int right, int bottom) => right > left && bottom > top
            ? new RectI(left, top, right - left, bottom - top) : RectI.Empty;
    }
}

/// <summary>L4: the flashback / dream filter (graphicDrawDream 0x0063df70). Rule (Max, 2026-12-02): a translucent filter
///     covers 100 % of the target. The game draws three full-box quads over live 3D (Noise.dds grain, tiled, u span
///     1.875; a flat sepia 0xba9e55; Vignette.dds 0..1) and, every third frame, three 10.5-unit dirt sparks, all at the
///     alphas packed in one imm32 (0x5ac81e6e at 0x0063df89). In a wide target the mod zeroes that imm32 (the game's
///     own box-sized draws become invisible) and draws the layers again, widened: x about the centre by k, the grain's u
///     span scaled by k (texel size kept), the vignette stretched with its quad (its dark edges at the window edges),
///     sparks at their size with x spread over the window.</summary>
internal static class Dream {
    /// <summary>The imm32 of <c>mov [ebp-0x270], 0x5ac81e6e</c> at 0x0063df83 (bytes c7 85 90 fd ff ff, imm at +6).</summary>
    public const uint ALPHAS = 0x5ac81e6eu;
    /// <summary>Which byte of <see cref="ALPHAS"/> each layer uses (0x0063e0bb, 0x0063e190, 0x0063e218, 0x0063e2ea).</summary>
    public const int SPARK_BYTE = 0, NOISE_BYTE = 1, VIGNETTE_BYTE = 2, SEPIA_BYTE = 3;

    /// <summary>Whether the alpha fade applies (0x0063df94..0x0063dfc4): dream levels 0..5 except map 0x86 at scenario
    ///     0x38e level 0.</summary>
    public static bool Gated(int map, int scenario, int level) =>
        !(map == 0x86 && scenario == 0x38e && level == 0) && level < 6 && level != -1;

    /// <summary>Whether graphicDrawDream draws anything this call: a gated level returns early while the draw flag
    ///     (0x012ffae8) is clear or the fade (f32 0x012ffaf4) is 1.0.</summary>
    public static bool Draws(int map, int scenario, int level, int flag, float fade) =>
        !(Gated(map, scenario, level) && (flag == 0 || fade == 1.0f));

    /// <summary>A layer's alpha as the game computes it: the byte x (1 - fade), truncated (FLDCW | 0xc00), when gated.</summary>
    public static int Alpha(int layer_byte, bool gated, float fade) {
        int b = (int)(ALPHAS >> (8 * layer_byte)) & 0xff;
        return gated ? (int)(b * (1.0 - fade)) : b;
    }

    /// <summary>A PS2 x widened about the screen centre (256) by k.</summary>
    public static float WideX(float x, double k) => (float)(256.0 + (x - 256.0) * k);

    public static float TallY(float y, double ky) => (float)(208.0 + (y - 208.0) * ky);

    /// <summary>A tiled texture's u range scaled about its centre by k (the texel size on screen is kept).</summary>
    public static (float U0, float U1) WideU(float u0, float u1, double k) {
        double c = (u0 + u1) / 2.0, h = (u1 - u0) / 2.0 * k;
        return ((float)(c - h), (float)(c + h));
    }

    /// <summary>The spark size (PS2 units), as the game draws them.</summary>
    public const float SPARK = 10.5f;

    /// <summary>A spark's left x for a uniform r in 0..1: the game's r x 512, spread over the window (size kept).</summary>
    public static float SparkX(double r, double k) => WideX((float)(r * UiMath.PS2_W), k);

    // ---- the layer records (step 6c) ----

    /// <summary>One 0x98-byte element record as floats: x0, y0, u0, v0 at +0, colour 0 at +0x10, x1, y1, u1, v1 at +0x20,
    ///     colour 1 at +0x30.</summary>
    public const int REC_FLOATS = 0x98 / 4;
    /// <summary>grain, vignette, sepia, spark.</summary>
    public const int REC_COUNT = 4;

    /// <summary>A widened layer's x range (PS2 units): the window's edges, and never inside the flat fills' side
    ///     strips, which reach the side extent rounded up (step 6c, bd4a024 review L4: a fractional extent left an
    ///     unfiltered sliver at each window edge).</summary>
    public static (float X0, float X1) LayerX(double k) {
        int e = UiMath.SideExtentPs2Ceil(k);
        return (Math.Min(WideX(0f, k), -e), Math.Max(WideX(UiMath.PS2_W, k), UiMath.PS2_W + e));
    }

    /// <summary>The same above and below the box in a taller window.</summary>
    public static (float Y0, float Y1) LayerY(double ky) {
        int e = UiMath.VerticalExtentPs2Ceil(ky);
        return (Math.Min(TallY(0f, ky), -e), Math.Max(TallY(UiMath.PS2_H, ky), UiMath.PS2_H + e));
    }

    /// <summary>One layer record widened in place: the window edges (<see cref="LayerX"/>, <see cref="LayerY"/>), the two
    ///     colour alphas, and for the tiled grain its u and v spans scaled by k / ky (a 0..1 texture stretches with
    ///     the quad).</summary>
    public static void Widen(Span<float> rec, int alpha, double k, double ky, bool tiled) {
        (rec[0], rec[8]) = LayerX(k);
        (rec[1], rec[9]) = LayerY(ky);
        if (tiled) {
            (rec[2], rec[10]) = WideU(rec[2], rec[10], k);
            (rec[3], rec[11]) = WideU(rec[3], rec[11], ky);
        }
        Span<int> words = MemoryMarshal.Cast<float, int>(rec);
        words[7] = alpha;
        words[15] = alpha;
    }
}

/// <summary>The layer records as the game last wrote them (step 6c, bd4a024 review L2). The game's pause branch draws
///     the saved records as they are, so when the fills stop while the game is paused (fix.fills or fix.ui off, or a
///     fill error) the stock records are put back and the filter is the game's own box-sized one again. The game writes
///     those records while this mod has the layer alphas' imm32 at 0 (so its box-sized draws are invisible), so their
///     colour alphas read 0: the kept copy carries the alphas the game would have used (<see cref="Dream.Alpha"/>; fix
///     round 1, M1), or the put-back records would draw nothing.</summary>
internal sealed class DreamStock {
    private readonly float[] _recs = new float[Dream.REC_FLOATS * Dream.REC_COUNT];
    private bool _saved, _spark_saved;

    public bool Saved => _saved;

    /// <summary>Keeps the three layer records (grain, vignette, sepia) as they are now, with the colour alphas the game
    ///     would have used this frame (<paramref name="grain_alpha"/>, <paramref name="vignette_alpha"/>,
    ///     <paramref name="sepia_alpha"/>). The game rewrites them every frame it draws, so right after a call that drew
    ///     their positions are its own; their alphas are not (class remarks). The records themselves are not touched.</summary>
    public void Save(ReadOnlySpan<float> grain, ReadOnlySpan<float> vignette, ReadOnlySpan<float> sepia,
                     int grain_alpha, int vignette_alpha, int sepia_alpha) {
        Keep(grain, 0, grain_alpha);
        Keep(vignette, 1, vignette_alpha);
        Keep(sepia, 2, sepia_alpha);
        _saved = true;
    }

    /// <summary>Keeps the spark record as it is now, with the alpha the game would have used. The game rewrites it only
    ///     on its spark frames, so the caller does this right after one, before it moves the sparks.</summary>
    public void SaveSpark(ReadOnlySpan<float> spark, int alpha) {
        Keep(spark, 3, alpha);
        _spark_saved = true;
    }

    private void Keep(ReadOnlySpan<float> rec, int slot, int alpha) {
        Span<float> dst = _recs.AsSpan(slot * Dream.REC_FLOATS, Dream.REC_FLOATS);
        rec.CopyTo(dst);
        Span<int> words = MemoryMarshal.Cast<float, int>(dst);
        words[7] = alpha;                                         // colour 0's alpha at +0x1c
        words[15] = alpha;                                        // colour 1's alpha at +0x3c
    }

    /// <summary>Puts the kept records back (the spark record only if one was kept). False (and nothing written) when
    ///     no layer was kept.</summary>
    public bool Restore(Span<float> grain, Span<float> vignette, Span<float> sepia, Span<float> spark) {
        if (!_saved) { return false; }
        _recs.AsSpan(0 * Dream.REC_FLOATS, Dream.REC_FLOATS).CopyTo(grain);
        _recs.AsSpan(1 * Dream.REC_FLOATS, Dream.REC_FLOATS).CopyTo(vignette);
        _recs.AsSpan(2 * Dream.REC_FLOATS, Dream.REC_FLOATS).CopyTo(sepia);
        if (_spark_saved) { _recs.AsSpan(3 * Dream.REC_FLOATS, Dream.REC_FLOATS).CopyTo(spark); }
        _saved = false;
        return true;
    }
}
