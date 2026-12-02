using System.Diagnostics;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    // Game-thread only. Disabling the sweep leaves the last width in place; later window actions may save it.
    private float _aspect_sweep_period;
    private long _aspect_sweep_start, _aspect_sweep_first_frame;

    private void update_aspect_sweep(long now) {
        float period = _cfg.AspectSweepSeconds;
        nint hwnd = _resize_window;
        if (!float.IsFinite(period) || period <= 0f || IsZoomed(hwnd) || IsIconic(hwnd)) {
            _aspect_sweep_period = 0;
            return;
        }
        uint style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
        if (!resize_windowed(hwnd, style)) { _aspect_sweep_period = 0; return; }
        if (_aspect_sweep_period != period) {
            _aspect_sweep_period = period;
            _aspect_sweep_first_frame = _window_frames;
            _aspect_sweep_start = now;
            _logger.Info($"dev aspect sweep: {period:0.###} s per loop, every {AspectSweep.FrameStride} frames");
        }
        if ((_window_frames - _aspect_sweep_first_frame) % AspectSweep.FrameStride != 0
            || !GetClientRect(hwnd, out WinRect client)) { return; }
        int width = AspectSweep.Width(client.Size.H, period, Stopwatch.GetElapsedTime(_aspect_sweep_start, now).TotalSeconds);
        if (width == client.Size.W || width < WindowResizePolicy.MinClient.W) { return; }
        WinRect frame = new() { Right = width, Bottom = client.Size.H };
        const uint SWP_NOMOVE = 0x0002;
        if (adjust_rect(hwnd, style, ref frame)) {
            SetWindowPos(hwnd, 0, 0, 0, frame.Size.W, frame.Size.H, SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOZORDER);
        }
    }
}
