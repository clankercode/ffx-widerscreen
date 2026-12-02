using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class MinimapPlacementTests {
    [Theory]
    [InlineData(-480f, 0f, -26.25f, 190f)]  // Luca still crosses screen centre if a stale left shift is applied.
    [InlineData(960f, 0f, 1413.75f, 190f)]
    [InlineData(0f, 72f, 453.75f, 262f)]
    [InlineData(0f, 0f, 453.75f, 190f)]
    public void guide_placement_changes_only_the_written_vertices(float dx, float dy, float x, float y) {
        // Native rule: classify at x=368, y>208 (type 4), then remap the left edge to x=453.75 UI units.
        float[] positions = [453.75f,190,1, 813.75f,190,1, 813.75f,460,1, 453.75f,460,1];
        MinimapAnchor.PlaceGuideQuad(positions, [], [], dx, dy);
        Assert.Equal(new float[] {x,y,1, x+360,y,1, x+360,y+270,1, x,y+270,1}, positions);
    }

    [Fact]
    public void guide_clip_uses_stock_coordinates_before_translation() {
        float[] positions = [900,0,1, 1000,0,1, 1000,80,1, 900,80,1];
        float[] uv = [0,0, 1,0, 1,1, 0,1];
        MinimapAnchor.PlaceGuideQuad(positions, uv, [], 480, 72);
        Assert.Equal(new float[] {1380,72,1, 1440,72,1, 1440,152,1, 1380,152,1}, positions);
        Assert.Equal(new float[] {0,0, .6f,0, .6f,1, 0,1}, uv);
    }

    [Fact]
    public void projection_reapplies_on_type_change_at_zero_spread() {
        var djose = new MinimapOffset(1, false, 0, 0);
        var luca = new MinimapOffset(4, false, 0, 0);
        Assert.NotEqual(djose, luca);
        Assert.NotEqual(djose, djose with { Blitz = true });
    }
}
