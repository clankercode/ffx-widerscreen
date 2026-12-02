using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class StockClipTests {
    [Fact]
    public void stock_clip_preserves_mapping_on_both_axes() {
        float[] p = [900, 500, 1, 1100, 500, 1, 900, 600, 1, 1100, 600, 1];
        float[] uv = [0, 0, 1, 0, 0, 1, 1, 1];
        float[] colors = [0, 0, 0, 1, 1, 0, 0, 1, 0, 1, 0, 1, 1, 1, 0, 1];
        StockQuadClip.Apply(p, uv, colors, 1, 1, 0, 0);
        Assert.Equal(new float[] { 900, 500, 1, 960, 500, 1, 900, 540, 1, 960, 540, 1 }, p);
        Assert.Equal(0.3f, uv[2], 6);
        Assert.Equal(0.4f, uv[5], 6);
        Assert.Equal(uv[2], colors[4]);
        Assert.Equal(uv[5], colors[9]);
    }

    [Fact]
    public void sprite_clip_uses_stock_translation_and_scale_not_shift() {
        float[] p = [-10, -2, 1, 100, -2, 1, -10, 2, 1, 100, 2, 1];
        float[] u = [0, 0, 1, 0, 0, 1, 1, 1];
        StockQuadClip.Apply(p, u, Span<float>.Empty, 2, 1, 900, 0);
        Assert.Equal(30f, p[3]);
        Assert.Equal(40f / 110, u[2], 6);
    }

    [Fact]
    public void fully_hidden_quad_collapses_without_sampling_texture() {
        float[] p = [970, -2, 1, 1000, -2, 1, 970, 2, 1, 1000, 2, 1];
        float[] u = [0, 0, 1, 0, 0, 1, 1, 1];
        StockQuadClip.Apply(p, u, Span<float>.Empty, 1, 1, 0, 0);
        Assert.Equal(p[0], p[9]);
        Assert.Equal(p[1], p[10]);
        Assert.Equal(1f, u[2]);
    }

    [Fact]
    public void already_visible_quad_is_untouched() {
        float[] p = [-960,-540,1, 960,-540,1, -960,540,1, 960,540,1];
        float[] u = [0, 0, 1, 0, 0, 1, 1, 1];
        float[] original = (float[])p.Clone();
        StockQuadClip.Apply(p, u, Span<float>.Empty, 1, 1, 0, 0);
        Assert.Equal(original, p);
        Assert.Equal(1f, u[2]);
    }
}
