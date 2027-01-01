using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xertrov.Widerscreen;
using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class Ffx2Tests {
    private static string SrcDir() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return Path.Combine(dir, "src", "Xertrov.Widerscreen");
    }

    // ---- Ffx2MinimapScissor ----

    [Fact]
    public void minimap_scissor_matches_stock_at_16x9_and_centres_when_wide() {
        // 1920x1080 (stock 16:9): box = (0, 0, 1920, 1080)
        RectI stock = Coordinates.Box16x9(new(1920, 1080));
        Assert.Equal(new RectI(0, 0, 1920, 1080), stock);
        int sz = Ffx2MinimapScissor.Size(stock.W, type: 1, flag: true);
        Assert.Equal(270, sz); // round(1920 * 104 * 0.0625 * 9 / 416) = 270
        Assert.Equal(258, Ffx2MinimapScissor.Size(stock.W, type: 1, flag: false)); // -12 for top corners when flag==0
        Assert.Equal(270, Ffx2MinimapScissor.Size(stock.W, type: 2, flag: false)); // unchanged for bottom corners
        Assert.Equal(540, Ffx2MinimapScissor.Size(stock.W, type: 5, flag: true));  // type 5 = double size (0xD0)
        Assert.Equal(360, Ffx2MinimapScissor.Y(stock.W, type: 1));                // (1920 * 96) >> 9 = 360
        Assert.Equal(720, Ffx2MinimapScissor.Y(stock.W, type: 5));                // (1920 * 192) >> 9 = 720

        // 2560x1080 (21:9): box = (320, 0, 1920, 1080)
        RectI wide = Coordinates.Box16x9(new(2560, 1080));
        Assert.Equal(new RectI(320, 0, 1920, 1080), wide);
        Assert.Equal(Ffx2MinimapScissor.X(stock.W, 0, 1) + 320, Ffx2MinimapScissor.X(wide.W, wide.X, 1));
        Assert.Equal(Ffx2MinimapScissor.X(stock.W, 0, 3) + 320, Ffx2MinimapScissor.X(wide.W, wide.X, 3));
        Assert.Equal(Ffx2MinimapScissor.X(stock.W, 0, 5) + 320, Ffx2MinimapScissor.X(wide.W, wide.X, 5));
    }

    [Fact]
    public void minimap_scissor_respects_dynamic_offsets_and_tall_band() {
        // Default offX = 27: type 1 base = 39, type 3 base = 377 (matches FFX!)
        Assert.Equal(39f, Ffx2MinimapScissor.XBase(1, 27));
        Assert.Equal(377f, Ffx2MinimapScissor.XBase(3, 27));
        Assert.Equal(161f, Ffx2MinimapScissor.XBase(5, 27));
        // Custom offX shifts corners symmetrically
        Assert.Equal(52f, Ffx2MinimapScissor.XBase(1, 40));
        Assert.Equal(364f, Ffx2MinimapScissor.XBase(3, 40));
        // PanelNdc matches 0x00d2a770 (-0.660 / +0.660) for types 1..4 and 0 for type 5
        Assert.Equal(-0.66015625, Ffx2MinimapScissor.PanelNdc(1, 27), 6);
        Assert.Equal(+0.66015625, Ffx2MinimapScissor.PanelNdc(3, 27), 6);
        Assert.Equal(0.0, Ffx2MinimapScissor.PanelNdc(5, 27), 6);

        // Tall 1440x1080: box is 1440x810 at y = 135
        SizeI tall = new(1440, 1080);
        int top1 = Ffx2MinimapScissor.Top(tall, type: 1, flag: true, off_y: 20);
        int top2 = Ffx2MinimapScissor.Top(tall, type: 2, flag: true, off_y: 20);
        Assert.True(top1 >= 135 && top1 < 400, $"top1={top1}");
        Assert.True(top2 > top1 && top2 < 945, $"top2={top2}");
    }

    [Fact]
    public void minimap_projection_shifts_align_with_wide_and_tall_anchors() {
        double k = (2560.0 / 1080.0) / Coordinates.GameSixteenByNine;
        // At 16:9, m20 is 0
        Assert.Equal(0f, Ffx2MinimapScissor.ProjM20(1, 27, 1.0, 0f));
        // Wide, unshifted (dx=0): pulls corner inward toward centred 16:9 box
        float m20_left = Ffx2MinimapScissor.ProjM20(1, 27, k, 0f);
        float m20_right = Ffx2MinimapScissor.ProjM20(3, 27, k, 0f);
        Assert.Equal(-m20_left, m20_right, 5);
        Assert.True(m20_left < 0f);
        // Type 5 (centred map): unshifted m20 is 0
        Assert.Equal(0f, Ffx2MinimapScissor.ProjM20(5, 27, k, 0f));
        // Shifting left corner all the way back to screen edge (-320 UI units at 2560x1080) returns closer to 0
        float m20_edge = Ffx2MinimapScissor.ProjM20(1, 27, k, -320f);
        Assert.True(Math.Abs(m20_edge) < Math.Abs(m20_left));

        // Tall 1440x1080: top corner shifts downward in clip space (negative m21? check opposite sign for bottom)
        SizeI tall = new(1440, 1080);
        double ky = Wide3DMath.TallScale(tall);
        float m21_top = Ffx2MinimapScissor.TallProjM21(tall, 1, true, 20, ky, 0f);
        float m21_bot = Ffx2MinimapScissor.TallProjM21(tall, 2, true, 20, ky, 0f);
        Assert.True(m21_top > 0f && m21_bot < 0f, $"top={m21_top}, bot={m21_bot}");
    }

    // ---- Ffx2UiMath ----

    [Fact]
    public void ortho_pixel_scaling_converts_1080p_shifts_and_pivots() {
        GroupShift s = new(-240f, 50f, 0.8f, -960f, 540f, false);
        // At 1080p (ppu = 1): unchanged
        Assert.Equal(s, Ffx2UiMath.ToOrthoPixels(s, 1f));
        // At 1440p (ppu = 4/3): shift and pivot scale by 4/3, scale unchanged
        GroupShift s1440 = Ffx2UiMath.ToOrthoPixels(s, 1440f / 1080f);
        Assert.Equal(-320f, s1440.Dx, 3);
        Assert.Equal(50f * 4f / 3f, s1440.Dy, 3);
        Assert.Equal(0.8f, s1440.Scale);
        Assert.Equal(-1280f, s1440.PivotX, 3);
        Assert.Equal(720f, s1440.PivotY, 3);
        // Hidden stays hidden without altering fields
        GroupShift hidden = GroupShift.Identity with { Hidden = true };
        Assert.Equal(hidden, Ffx2UiMath.ToOrthoPixels(hidden, 2f));
    }

    [Fact]
    public void full_screen_flat_fill_detection_matches_only_stock_dims() {
        // Full-screen PS2 NoTexture dim (0,0)-(512,416), ps2=1, kind=0 or 2
        Assert.True(Ffx2UiMath.IsFullScreenFlatFill(0f, 0f, 512f, 416f, 0, 1, 0));
        Assert.True(Ffx2UiMath.IsFullScreenFlatFill(0f, 0f, 512f, 416f, 0, 1, 2));
        // Textured quad -> false
        Assert.False(Ffx2UiMath.IsFullScreenFlatFill(0f, 0f, 512f, 416f, 0x123456, 1, 0));
        // Already widened dream quad -> false (must not double-expand!)
        Assert.False(Ffx2UiMath.IsFullScreenFlatFill(-86f, 0f, 598f, 416f, 0, 1, 0));
        // Sub-rect UI box -> false
        Assert.False(Ffx2UiMath.IsFullScreenFlatFill(10f, 20f, 300f, 200f, 0, 1, 0));
        // Non-ps2 or kind 1/4 -> false
        Assert.False(Ffx2UiMath.IsFullScreenFlatFill(0f, 0f, 512f, 416f, 0, 0, 0));
        Assert.False(Ffx2UiMath.IsFullScreenFlatFill(0f, 0f, 512f, 416f, 0, 1, 4));
    }

    [Fact]
    public void project_scale_is_identity_when_target_equals_window() {
        Assert.Equal(450, Ffx2UiMath.ProjectScale(450, 2560, 2560));
        Assert.Equal(338, Ffx2UiMath.ProjectScale(450, 2560, 1920));
        Assert.Equal(-338, Ffx2UiMath.ProjectScale(-450, 2560, 1920));
    }

    [Fact]
    public void clip_stock_quad_clips_to_arbitrary_half_dimensions() {
        // 1440p 16:9 box has halfW=1280, halfH=720
        float[] pos = [-1400f, -100f, 1f, 1000f, -100f, 1f, 1000f, 100f, 1f, -1400f, 100f, 1f];
        float[] uv = [0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f];
        Ffx2UiMath.ClipStockQuad(pos, uv, Span<float>.Empty, 1280f, 720f);
        Assert.Equal(-1280f, pos[0], 3);
        Assert.Equal(1000f, pos[3], 3);
        Assert.Equal(120f / 2400f, uv[0], 4);
    }

    // ---- Ffx2Dream & Ffx2DreamStock ----

    [Fact]
    public void ffx2_dream_alphas_gate_and_stock_restore() {
        // 0x50c8236e: spark 0x6e, noise 0x23, vignette 0xc8, sepia 0x50
        Assert.Equal(0x6e, Ffx2Dream.Alpha(Ffx2Dream.SPARK_BYTE, true, 0f));
        Assert.Equal(0x23, Ffx2Dream.Alpha(Ffx2Dream.NOISE_BYTE, true, 0f));
        Assert.Equal(0xc8, Ffx2Dream.Alpha(Ffx2Dream.VIGNETTE_BYTE, true, 0f));
        Assert.Equal(0x50, Ffx2Dream.Alpha(Ffx2Dream.SEPIA_BYTE, true, 0f));
        Assert.Equal(100, Ffx2Dream.Alpha(Ffx2Dream.VIGNETTE_BYTE, true, 0.5f));
        Assert.Equal(40, Ffx2Dream.Alpha(Ffx2Dream.SEPIA_BYTE, true, 0.5f));

        Assert.True(Ffx2Dream.Draws(2, 1, 0.5f));
        Assert.False(Ffx2Dream.Draws(2, 0, 0f));
        Assert.False(Ffx2Dream.Draws(2, 1, 1.0f));
        Assert.True(Ffx2Dream.Draws(6, 0, 1.0f)); // ungated at level >= 6

        var stock = new Ffx2DreamStock();
        float[] g = new float[Ffx2Dream.REC_FLOATS], v = new float[Ffx2Dream.REC_FLOATS],
                s = new float[Ffx2Dream.REC_FLOATS], p = new float[Ffx2Dream.REC_FLOATS];
        g[8] = 512f; g[9] = 416f; g[10] = 1.875f; g[11] = 1f;
        stock.Save(g, v, s, 0x23, 0xc8, 0x50);
        Ffx2Dream.Widen(g, 0x23, 2.0, 1.0, tiled: true);
        Assert.Equal(-256f, g[0]);
        Assert.Equal(768f, g[8]);
        Assert.Equal(3.75f, g[10] - g[2], 4);
        Assert.True(stock.Restore(g, v, s, p));
        Assert.Equal(0f, g[0]);
        Assert.Equal(512f, g[8]);
        Assert.Equal(0x23, MemoryMarshal.Cast<float, int>(g)[7]);
        Assert.Equal(0xc8, MemoryMarshal.Cast<float, int>(v)[7]);
        Assert.Equal(0x50, MemoryMarshal.Cast<float, int>(s)[7]);
    }

    // ---- Source & Patch Registry Consistency ----

    [Fact]
    public void module_loads_for_ffx_ffx2_and_ffx2lm() {
        string mod = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.cs"));
        Assert.Contains("[FhLoad(FhGameId.FFX | FhGameId.FFX2 | FhGameId.FFX2LM)]", mod);
    }

    [Fact]
    public void ffx2_patch_table_matches_game_side_offset() {
        string ffx2 = File.ReadAllText(Path.Combine(SrcDir(), "WiderscreenModule.Ffx2.cs"));
        Match m = Regex.Match(ffx2, @"X2_DREAM_ALPHAS\s*=\s*0x([0-9A-Fa-f]+)");
        Assert.True(m.Success, "X2_DREAM_ALPHAS not found");
        uint va = WsPatches.IMAGE_BASE + Convert.ToUInt32(m.Groups[1].Value, 16);
        Assert.Single(WsPatches.AllFfx2);
        Assert.Equal(va, WsPatches.Ffx2DreamAlphas.Address);
        Assert.Equal(BitConverter.GetBytes(unchecked((int)Ffx2Dream.ALPHAS)), WsPatches.Ffx2DreamAlphas.Original);
        Assert.Equal(WiderscreenPatchIds.DreamAlphas, WsPatches.Ffx2DreamAlphas.Id);
    }
}
