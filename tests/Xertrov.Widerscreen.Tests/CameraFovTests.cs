using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class CameraFovTests {
    [Fact]
    public void magic_saves_stock_fov_and_restores_it_once_at_the_current_aspect() {
        var sample = new CameraFovSample(0.582914f, 0.979915f);
        float saved = sample.ForMagicSave(0.979915f, sameCamera: true);
        Assert.Equal(0.582914f, saved);
        Assert.Equal(0.979915f, Wide3DMath.VerticalFov(saved, 16.0 / 9), 6);
        Assert.Equal(1.517577f, Wide3DMath.VerticalFov(saved, 256.0 / 81), 5);
        Assert.Equal(0.582914f, Wide3DMath.VerticalFov(saved, 1));
    }

    [Fact]
    public void another_camera_or_a_direct_write_does_not_use_the_sample() {
        var sample = new CameraFovSample(0.582914f, 0.979915f);
        Assert.Equal(0.979915f, sample.ForMagicSave(0.979915f, sameCamera: false));
        Assert.Equal(0.7f, sample.ForMagicSave(0.7f, sameCamera: true));
    }
}
