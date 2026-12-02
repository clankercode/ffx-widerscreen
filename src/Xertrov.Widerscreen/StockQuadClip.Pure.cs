namespace Xertrov.Widerscreen;

/// <summary>Clip an axis-aligned quad before applying its group placement. Local sprite coordinates may have a
/// diagonal scale and translation; for Tk vertices these are identity. Keep the original vertex order and indices.
/// </summary>
internal static class StockQuadClip {
    public static void Apply(Span<float> positions, Span<float> uv, Span<float> colors,
                             float sx, float sy, float tx, float ty) {
        float x0 = positions[0], x1 = x0, y0 = positions[1], y1 = y0;
        for (int i = 3; i < 12; i += 3) {
            x0 = Math.Min(x0, positions[i]); x1 = Math.Max(x1, positions[i]);
            y0 = Math.Min(y0, positions[i + 1]); y1 = Math.Max(y1, positions[i + 1]);
        }
        if (!(x1 > x0 && y1 > y0) || !float.IsFinite(sx) || !float.IsFinite(sy) || sx == 0 || sy == 0) { return; }
        float bx0 = (-960f - tx) / sx, bx1 = (960f - tx) / sx;
        float by0 = (-540f - ty) / sy, by1 = (540f - ty) / sy;
        float l = Math.Max(x0, Math.Min(bx0, bx1)), r = Math.Min(x1, Math.Max(bx0, bx1));
        float t = Math.Max(y0, Math.Min(by0, by1)), b = Math.Min(y1, Math.Max(by0, by1));
        if (l == x0 && r == x1 && t == y0 && b == y1) { return; }
        if (r <= l || b <= t) {
            for (int i = 3; i < 12; i += 3) { positions[i] = positions[0]; positions[i + 1] = positions[1]; }
            return;
        }
        // Both native writers can emit non-rectangular shapes. Do not distort those when partially clipped.
        Span<int> corners = stackalloc int[4];
        int seen = 0;
        for (int i = 0; i < 4; i++) {
            float x = positions[3 * i], y = positions[3 * i + 1];
            if ((x != x0 && x != x1) || (y != y0 && y != y1)) { return; }
            int k = (x == x1 ? 1 : 0) | (y == y1 ? 2 : 0);
            if ((seen & (1 << k)) != 0) { return; }
            seen |= 1 << k;
            corners[k] = i;
        }
        Span<float> old = stackalloc float[16];
        for (int k = 0; k < 4; k++) {
            int i = corners[k];
            positions[3 * i] = (k & 1) == 0 ? l : r;
            positions[3 * i + 1] = (k & 2) == 0 ? t : b;
        }
        remap(uv, old, 2, corners, (l-x0)/(x1-x0), (r-x0)/(x1-x0), (t-y0)/(y1-y0), (b-y0)/(y1-y0));
        remap(colors, old, 4, corners, (l-x0)/(x1-x0), (r-x0)/(x1-x0), (t-y0)/(y1-y0), (b-y0)/(y1-y0));
    }

    private static void remap(Span<float> dst, Span<float> old, int stride, ReadOnlySpan<int> map,
                              float l, float r, float t, float b) {
        if (dst.IsEmpty) { return; }
        dst.CopyTo(old);
        for (int k = 0; k < 4; k++) {
            float x = (k & 1) == 0 ? l : r, y = (k & 2) == 0 ? t : b;
            for (int j = 0; j < stride; j++) {
                float up = lerp(old[map[0] * stride + j], old[map[1] * stride + j], x);
                float down = lerp(old[map[2] * stride + j], old[map[3] * stride + j], x);
                dst[map[k] * stride + j] = lerp(up, down, y);
            }
        }
    }

    private static float lerp(float a, float b, float f) => f == 1f ? b : a + (b - a) * f;
}
