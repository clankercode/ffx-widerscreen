using System.Diagnostics;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private struct UiExtent {
        public int Count;
        public float X0, Y0, X1, Y1;

        public void Add(float x, float y) {
            if (!float.IsFinite(x) || !float.IsFinite(y)) { return; }
            if (Count++ == 0) { X0 = X1 = x; Y0 = Y1 = y; return; }
            X0 = Math.Min(X0, x); Y0 = Math.Min(Y0, y);
            X1 = Math.Max(X1, x); Y1 = Math.Max(Y1, y);
        }
    }

    private bool _measure_ui;
    private long _measure_start;
    private SizeI _measure_target;
    private readonly UiExtent[] _measure_tk = new UiExtent[UiGroups.All.Count];
    private readonly UiExtent[] _measure_vfx = new UiExtent[UiGroups.All.Count];

    private void update_ui_extents(bool active, float spread, SizeI target) {
        bool on = active && spread == 0 && _settings?.dev_ui_extents.get() == true;
        if (!on && !_measure_ui) { return; }
        long now = Stopwatch.GetTimestamp();
        if (_measure_ui && (!on || target != _measure_target || Stopwatch.GetElapsedTime(_measure_start, now).TotalSeconds >= 2)) {
            log_ui_extents("Tk", _measure_tk);
            log_ui_extents("VFX", _measure_vfx);
            _measure_start = now;
        }
        if (!_measure_ui) { _measure_start = now; }
        _measure_target = target;
        _measure_ui = on;
    }

    private void log_ui_extents(string path, UiExtent[] extents) {
        for (int g = 0; g < extents.Length; ++g) {
            UiExtent e = extents[g];
            if (e.Count == 0) { continue; }
            _logger.Info($"stock UI extents {_measure_target} {path} {UiGroups.All[g]}: " +
                $"x {e.X0 + 960:0.###}..{e.X1 + 960:0.###}, y {e.Y0 + 540:0.###}..{e.Y1 + 540:0.###} ({e.Count} vertices)");
            extents[g] = default;
        }
    }

    private void measure_tk(int g, float* v) {
        for (int i = 0; i < 4; i++, v += 3) { _measure_tk[g].Add(v[0], v[1]); }
    }

    private static void clip_stock_quad(int* h, int first, float sx, float sy, float tx, float ty) {
        var positions = new Span<float>((float*)h[3] + first * 3, 12);
        var uv = h[6] == 0 ? Span<float>.Empty : new Span<float>((float*)h[6] + first * 2, 8);
        var colors = h[5] == 0 ? Span<float>.Empty : new Span<float>((float*)h[5] + first * 4, 16);
        StockQuadClip.Apply(positions, uv, colors, sx, sy, tx, ty);
    }

    private static void clip_stock_sprite(float* m) {
        if (m[1] != 0 || m[4] != 0 || m[8] != 0 || m[9] != 0 || ((int*)m)[0x20] != 0) { return; }
        int* header = *(int**)((byte*)m + 0x94);
        if (header == null || header[3] == 0 || header[2] is <= 0 or > 65535 || header[2] % 6 != 0) { return; }
        // Atel shape counts are 12 position floats and six indices per rectangle, not four vertices.
        int n = (header[2] / 6) * 4;
        if (header[1] != n * 3) { return; }
        for (int i = 0; i < n; i += 4) { clip_stock_quad(header, i, m[0], m[5], m[12], m[13]); }
    }

    // updateVFXRenderDataAtelShp (0x007196f0) writes a row-vector local-to-UI matrix and a geometry header.
    private void measure_vfx(int g, float* m) {
        int* header = *(int**)((byte*)m + 0x94);
        if (header == null || header[1] is <= 0 or > 65535 || header[2] <= 0 || header[3] == 0) { return; }
        float* v = (float*)header[3];
        int count = Math.Min(header[1], (header[2] / 6) * 4);
        for (int i = 0; i < count; i++, v += 3) {
            _measure_vfx[g].Add(v[0] * m[0] + v[1] * m[4] + v[2] * m[8] + m[12],
                                v[0] * m[1] + v[1] * m[5] + v[2] * m[9] + m[13]);
        }
    }
}
