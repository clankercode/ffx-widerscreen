// Pure maths for FINAL FANTASY X-2 HD Remaster (FFX-2.exe, Steam build 25501027, including Last Mission / FFX2LM).
// No Fahrenheit or game types.
//
// Facts (ff33 research/ffx/2027-01-01-widerscreen-ffx2.md, FFX-2.exe sha256 6ea7f142..., verified in Ghidra):
// - Unlike FFX (which hardcodes 1920x1080 in its 2D UI writers), FFX-2's 2D UI writers and ortho cameras (+0x4D0,
//   +0xBB8, +0xD10) scale directly from scene +0xFFF8/+0xFFFC (SCENE_TARGET_W/H), mapping PS2 (0..512, 0..416) into
//   [-sw/2..+sw/2, -sh/2..+sh/2].
// - Setting all three ortho cameras to aspect = target.W/target.H and half_height = target.H/2 makes ortho space exact
//   1:1 target pixels. While fix.ui is active, UI writers transiently see the centred 16:9 box (boxW, boxH) instead of
//   (targetW, targetH), emitting unstretched UI into [-boxW/2..+boxW/2, -boxH/2..+boxH/2], while framebuffer snapshots
//   ("RealFrameBuffer", "PreFrameBuffer"), 3D effects, and full-screen flat dims keep (targetW, targetH).
// - Minimap scissor getters (0x0046e410, 0x0046e780, 0x0046e890, 0x0046e9a0) read scene +0xE758 (type 1..5),
//   scene +0xE6C8 (flag byte), and globals g_MinimapOffX (0x00d64e44, default 27) / g_MinimapOffY (0x00d64e48, default 20).
// - Flashback / dream filter (0x0044d2a0): 0x90-byte (36-float) records, alpha imm32 0x50c8236e at 0x0044d2c5
//   (sparks 0x6e, noise 0x23, vignette 0xc8, sepia 0x50), gated when g_DreamLevel (0x00d50658) < 6.

using System.Runtime.InteropServices;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>FFX-2 minimap scissor and 3D content projection maths (types 1..5, dynamic g_MinimapOffX/Y).</summary>
internal static class Ffx2MinimapScissor {
    public const int DEFAULT_OFF_X = 27, DEFAULT_OFF_Y = 20;

    /// <summary>PhyreScene_getMinimapViewportSize 0x0046e410 computed for the 16:9 box width.</summary>
    public static int Size(int box_w, int type, bool flag) {
        if (flag) {
            int mul = type == 5 ? 0xD0 : 0x68;
            return (int)Math.Round(((double)(float)((uint)box_w * (uint)mul) * 0.0625 * 9.0) / 416.0, MidpointRounding.ToEven);
        }
        return type switch {
            1 or 3 => Size(box_w, type, true) - 12,
            2 or 4 => Size(box_w, type, true),
            _ => 0,
        };
    }

    /// <summary>PS2 base x (0..512) from 0x0046e780 for minimap type 1..5 and g_MinimapOffX.</summary>
    public static float XBase(int type, int off_x = DEFAULT_OFF_X) => type switch {
        1 or 2 => off_x + 12f,
        3 or 4 => 404f - off_x,
        5 => 161f,
        _ => 0f,
    };

    /// <summary>PS2 base y (0..416) from 0x0046e890 for minimap type 1..5 and g_MinimapOffY.</summary>
    public static float YBase(int type, int off_y = DEFAULT_OFF_Y) => type switch {
        1 or 3 => off_y + 116f,
        2 or 4 => 404f - off_y,
        5 => 312f,
        _ => 0f,
    };

    /// <summary>PhyreScene_getMinimapViewportX 0x0046e780 for the centred 16:9 box.</summary>
    public static int X(int box_w, int box_left, int type, int off_x = DEFAULT_OFF_X) =>
        (int)Math.Round((double)(float)box_w * XBase(type, off_x) * 0.001953125, MidpointRounding.ToEven) + box_left;

    /// <summary>PhyreScene_getMinimapViewportY (width in pixels) 0x0046e9a0 for the centred 16:9 box.</summary>
    public static int Y(int box_w, int type) =>
        (int)(((uint)box_w * (uint)(type == 5 ? 0xC0 : 0x60)) >> 9);

    /// <summary>PhyreScene_getMinimapViewportTop 0x0046e890 for the centred 16:9 band.</summary>
    public static int Top(SizeI target, int type, bool flag, int off_y = DEFAULT_OFF_Y) {
        RectI band = Coordinates.Box16x9(target);
        double base_y = YBase(type, off_y);
        int from_bottom = (int)(band.H - base_y * band.H / 416.0);
        return band.Y + (band.H - from_bottom) - Size(band.W, type, flag);
    }

    /// <summary>Panel centre in stock 16:9 NDC (-1..1). Type 5 (large centre map) sits at 0 (matches 0x004b9ef0).</summary>
    public static double PanelNdc(int type, int off_x = DEFAULT_OFF_X) => type switch {
        1 or 2 or 3 or 4 => (XBase(type, off_x) + 48.0) / 256.0 - 1.0,
        _ => 0.0,
    };

    /// <summary>Minimap camera projection [2][0] (index 8) in FFX-2 for wide targets and horizontal anchor shift.</summary>
    public static float ProjM20(int type, int off_x, double k, float dx_ui) {
        if (k <= 1.0) { return 0f; }
        double o = PanelNdc(type, off_x);
        double o2 = o + dx_ui / 960.0;
        return (float)-(o2 / k - o);
    }

    /// <summary>Minimap camera projection [2][1] (index 9) in FFX-2 for tall targets and vertical anchor shift.</summary>
    public static float TallProjM21(SizeI target, int type, bool flag, int off_y, double ky, float dy_ui) {
        if (ky <= 1.0) { return MinimapAnchor.ProjM21(dy_ui); }
        RectI band = Coordinates.Box16x9(target);
        double centre = Top(target, type, flag, off_y) - band.Y + Size(band.W, type, flag) / 2.0;
        double o = 1.0 - 2.0 * centre / band.H;
        return (float)(o * (1.0 - 1.0 / ky)) + MinimapAnchor.ProjM21(dy_ui, ky);
    }
}

/// <summary>FFX-2 minimap projection cache key (includes dynamic offsets and the flag byte).</summary>
internal readonly record struct Ffx2MinimapOffset(int Type, bool Flag, int OffX, int OffY, float Dx, float Dy);

/// <summary>FFX-2 ortho-pixel UI helpers: unit scaling, stock-box clipping, full-screen dim detection, and custom-aspect projection.</summary>
internal static class Ffx2UiMath {
    /// <summary>Converts a <see cref="GroupShift"/> from 1920x1080 UI units into FFX-2 ortho target pixels.</summary>
    public static GroupShift ToOrthoPixels(GroupShift s, float ppu) =>
        s.IsIdentity || s.Hidden || ppu == 1f
            ? s
            : new GroupShift(s.Dx * ppu, s.Dy * ppu, s.Scale, s.PivotX * ppu, s.PivotY * ppu, false);

    /// <summary>True when a NoTexture UI element call draws a stock full-screen PS2 (0..512, 0..416) flat fill/dim that
    ///     should span the whole wide/tall target when fix.fills is active (excludes already-widened dream quads).</summary>
    public static bool IsFullScreenFlatFill(float x0, float y0, float x1, float y1, nint name, int ps2, int kind) {
        int k = kind & 0x7fffffff;
        return name == 0 && ps2 == 1 && k != 1 && k != 4
            && x0 >= -1f && x0 <= 1f && y0 >= -1f && y0 <= 1f
            && x1 >= UiMath.PS2_W - 1f && x1 <= UiMath.PS2_W + 1f
            && y1 >= UiMath.PS2_H - 1f && y1 <= UiMath.PS2_H + 1f;
    }

    /// <summary>Scales a Project3DPointOntoScreen coordinate from app window pixels to scene target pixels when custom
    ///     aspect makes the two differ. Returns <paramref name="coord"/> unchanged when target == window.</summary>
    public static int ProjectScale(int coord, int app_dim, int target_dim) =>
        app_dim <= 0 || target_dim <= 0 || app_dim == target_dim
            ? coord
            : (int)Math.Round(coord * ((double)target_dim / app_dim), MidpointRounding.AwayFromZero);

    /// <summary>Clips an axis-aligned FFX-2 ortho quad to the centred 16:9 box [-half_w..+half_w, -half_h..+half_h]
    ///     before applying its group shift.</summary>
    public static void ClipStockQuad(Span<float> positions, Span<float> uv, Span<float> colors, float half_w, float half_h) {
        if (!(half_w > 0f) || !(half_h > 0f)) { return; }
        // Re-express the clip in StockQuadClip's 960x540 space via uniform diagonal scale sx = 960/half_w, sy = 540/half_h.
        StockQuadClip.Apply(positions, uv, colors, 960f / half_w, 540f / half_h, 0f, 0f);
    }

    /// <summary>Clips and translates a FFX-2 minimap guide quad in ortho pixels.</summary>
    public static void PlaceGuideQuad(Span<float> positions, Span<float> uv, Span<float> colors,
                                      float half_w, float half_h, float dx_px, float dy_px) {
        ClipStockQuad(positions, uv, colors, half_w, half_h);
        for (int i = 0; i < 12; i += 3) {
            positions[i] += dx_px;
            positions[i + 1] += dy_px;
        }
    }
}

/// <summary>FFX-2 flashback / dream filter (0x0044d2a0): 0x90-byte records, alpha imm32 0x50c8236e at 0x0044d2c5.</summary>
internal static class Ffx2Dream {
    public const uint ALPHAS = 0x50c8236eu;
    public const int SPARK_BYTE = 0, NOISE_BYTE = 1, VIGNETTE_BYTE = 2, SEPIA_BYTE = 3;
    public const int REC_FLOATS = 0x90 / 4;
    public const int REC_COUNT = 4;

    public static bool Gated(int level) => level < 6;

    public static bool Draws(int level, int flag, float fade) =>
        !(Gated(level) && (flag == 0 || fade == 1.0f));

    public static int Alpha(int layer_byte, bool gated, float fade) {
        int b = (int)(ALPHAS >> (8 * layer_byte)) & 0xff;
        return gated ? (int)Math.Round(b * (1.0 - fade), MidpointRounding.ToEven) : b;
    }

    public static void Widen(Span<float> rec, int alpha, double k, double ky, bool tiled) =>
        Dream.Widen(rec, alpha, k, ky, tiled);
}

/// <summary>Saved stock 0x90-byte dream records for FFX-2, restored whenever fix.fills or fix.ui turns off.</summary>
internal sealed class Ffx2DreamStock {
    private readonly float[] _recs = new float[Ffx2Dream.REC_FLOATS * Ffx2Dream.REC_COUNT];
    private bool _saved, _spark_saved;

    public bool Saved => _saved;

    public void Save(ReadOnlySpan<float> grain, ReadOnlySpan<float> vignette, ReadOnlySpan<float> sepia,
                     int grain_alpha, int vignette_alpha, int sepia_alpha) {
        Keep(grain, 0, grain_alpha);
        Keep(vignette, 1, vignette_alpha);
        Keep(sepia, 2, sepia_alpha);
        _saved = true;
    }

    public void SaveSpark(ReadOnlySpan<float> spark, int alpha) {
        Keep(spark, 3, alpha);
        _spark_saved = true;
    }

    private void Keep(ReadOnlySpan<float> rec, int slot, int alpha) {
        Span<float> dst = _recs.AsSpan(slot * Ffx2Dream.REC_FLOATS, Ffx2Dream.REC_FLOATS);
        rec.CopyTo(dst);
        Span<int> words = MemoryMarshal.Cast<float, int>(dst);
        words[7] = alpha;
        words[15] = alpha;
    }

    public bool Restore(Span<float> grain, Span<float> vignette, Span<float> sepia, Span<float> spark) {
        if (!_saved) { return false; }
        _recs.AsSpan(0 * Ffx2Dream.REC_FLOATS, Ffx2Dream.REC_FLOATS).CopyTo(grain);
        _recs.AsSpan(1 * Ffx2Dream.REC_FLOATS, Ffx2Dream.REC_FLOATS).CopyTo(vignette);
        _recs.AsSpan(2 * Ffx2Dream.REC_FLOATS, Ffx2Dream.REC_FLOATS).CopyTo(sepia);
        if (_spark_saved) { _recs.AsSpan(3 * Ffx2Dream.REC_FLOATS, Ffx2Dream.REC_FLOATS).CopyTo(spark); }
        _saved = false;
        return true;
    }
}
