namespace Xertrov.Widerscreen;

internal static class AspectSweep {
    // Sample every fourth outer frame to give the real resize path time to commit and present.
    public const int FrameStride = 4;

    public static int Width(int height, float period, double elapsed) {
        if (height <= 0 || !float.IsFinite(period) || period <= 0f || !double.IsFinite(elapsed)) { return 0; }
        double phase = elapsed % period / period;
        double f = (1.0 - Math.Cos(2.0 * Math.PI * phase)) / 2.0;
        double width = height * (SpreadMath.ASPECT_64X27 + (SpreadMath.ASPECT_32X9 - SpreadMath.ASPECT_64X27) * f);
        // A fixed height that cannot accommodate the maximum width has no honest 32:9 sweep.
        if (height * SpreadMath.ASPECT_32X9 > WindowResizePolicy.MaxClient.W) { return 0; }
        return (int)Math.Round(width);
    }
}
