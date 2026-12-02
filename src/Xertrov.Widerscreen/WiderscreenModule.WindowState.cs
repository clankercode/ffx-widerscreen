using System.Text.Json;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo {
        public uint Size;
        public WinRect Bounds, Work;
        public uint Flags;
    }

    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMonitorInfoA(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool ShowWindow(nint hwnd, int command);

    private FileStream? _window_state_file;
    private RememberedWindow _remembered_window;
    private int _last_nonwindowed = AltEnterPolicy.Borderless;
    private sealed record WindowStateData(int Width, int Height, bool Maximized, int LastNonwindowed = 0, int? RenderWidth = null, int? RenderHeight = null);
    private SizeI start_render_settings => new(_start_cfg.RenderWidth, _start_cfg.RenderHeight);

    private void load_window_state(FileStream file) {
        if (_start_cfg.Mode != WiderscreenMode.Full) { return; }
        _window_state_file = file;
        try {
            if (file.Length is <= 0 or > 4096) { return; }
            var data = JsonSerializer.Deserialize<WindowStateData>(file);
            if (data != null && AltEnterPolicy.IsNonwindowed(data.LastNonwindowed)) {
                _last_nonwindowed = data.LastNonwindowed;
            }
            if (data != null && RememberedWindow.Valid(new(data.Width, data.Height))) {
                _remembered_window = new(new(data.Width, data.Height), data.Maximized);
                SizeI original = new(data.RenderWidth ?? 0, data.RenderHeight ?? 0);
                RememberedWindow kept = _remembered_window.ForRenderSettings(original, start_render_settings);
                if (kept != _remembered_window) {
                    _logger.Info("resize: render size settings changed; clearing the remembered window size");
                    save_window_state(kept);
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException) {
            _logger.Warning($"resize: could not read remembered window size ({e.Message})");
        }
    }

    private void remember_nonwindowed_mode(int mode) {
        int remembered = AltEnterPolicy.Remember(mode, _last_nonwindowed);
        if (remembered == _last_nonwindowed) { return; }
        _last_nonwindowed = remembered;
        save_window_state(_remembered_window, modeChanged: true);
    }

    private void save_window_state(RememberedWindow next, bool modeChanged = false) {
        if (_window_state_file is not { } file || (!modeChanged && _remembered_window == next)) { return; }
        _remembered_window = next;
        try {
            file.Position = 0;
            JsonSerializer.Serialize(file, new WindowStateData(next.Normal.W, next.Normal.H, next.Maximized, _last_nonwindowed, start_render_settings.W, start_render_settings.H));
            file.SetLength(file.Position);
            file.Flush();
        }
        catch (IOException e) {
            _logger.Warning($"resize: could not save remembered window size ({e.Message}); persistence is off this session");
            _window_state_file = null;
        }
    }

    private void remember_window_size(SizeI size, bool maximized, bool gameAsked) {
        if (_cfg.RememberResize) {
            save_window_state(_remembered_window.Observe(size, maximized, gameAsked, _normal_client));
        }
    }

    private void restore_window_size() {
        if (!_start_cfg.RememberResize || _remembered_window.Normal.IsEmpty) { return; }
        nint hwnd = _resize_window;
        uint style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
        if (!resize_windowed(hwnd, style)) { return; }
        WinRect chrome = default;
        MonitorInfo info = new() { Size = (uint)sizeof(MonitorInfo) };
        if (!GetMonitorInfoA(MonitorFromWindow(hwnd, 2), ref info) || !adjust_rect(hwnd, style, ref chrome)
            || !GetWindowRect(hwnd, out WinRect outer)) { return; }
        RememberedWindow start = _remembered_window.Start(true, true, info.Work.Size, chrome.Size);
        if (start.Normal.IsEmpty) { return; }
        SizeI frame = WindowResizePolicy.TrackSize(start.Normal, chrome.Size);
        WinRect work = info.Work;
        (int x, int y) = WindowResizePolicy.ClampOrigin(outer.Left, outer.Top,
            new(work.Left, work.Top, work.Size.W, work.Size.H), frame);
        if (!SetWindowPos(hwnd, 0, x, y, frame.W, frame.H, SWP_NOACTIVATE | SWP_NOZORDER)) { return; }
        _game_sized = true;
        _session_size = _normal_client = start.Normal;
        if (start.Maximized) { ShowWindow(hwnd, 3); }
        _logger.Info($"resize: restored remembered window {start.Normal}{(start.Maximized ? " (maximized)" : "")}");
    }
}
