using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private const int SettingsScreenMode = 8, AppDisplayModePending = 0x17;
    private bool _alt_enter_queued;
    private SizeI _alt_enter_size, _alt_enter_windowed;
    private bool _alt_enter_maximized;
    private ApplyScreenModeFn? _screen_mode_entry;
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetForegroundWindow();

    private bool alt_enter_enabled => _start_cfg.Mode == WiderscreenMode.Full && (_settings?.fix_altenter.get() ?? true);

    // Skip the entire native Esc settings menu: the Video page and its asynchronous confirmation callbacks live
    // there. Also check the renderer's pending Video-pick flag before applying a deferred shortcut.
    private bool alt_enter_busy(byte* app) => app == null || app[APP_QUITTING] != 0 || app[APP_LOADING] != 0
        || app[AppDisplayModePending] != 0 || movie_playing()
        || (_is_esc_menu ??= at<IntFn>(OFF_IS_ESC_MENU).fnptr!)() != 0 || IsIconic(_resize_window);

    private bool try_queue_alt_enter(nint hwnd, uint flags) {
        if (!alt_enter_enabled || !_frame_ready || hwnd != GetForegroundWindow()) { return false; }
        // Consume repeat events too: they should neither toggle nor confirm an in-game prompt.
        if (AltEnterPolicy.IsFirstPress(flags) && !_in_frame && !alt_enter_busy(app_ptr())) { _alt_enter_queued = true; }
        return true;
    }

    private bool apply_queued_alt_enter(byte* app) {
        if (!_alt_enter_queued) { return false; }
        _alt_enter_queued = false;
        byte* settings = settings_ptr();
        if (settings == null || _resize_window != GetForegroundWindow()) { return false; }
        ref int mode = ref *(int*)(settings + SettingsScreenMode);
        int previous = mode;
        if (AltEnterPolicy.Next(previous, _last_nonwindowed, alt_enter_enabled, alt_enter_busy(app)) is not int next) {
            return false;
        }
        ApplyScreenModeFn? entry = _screen_mode_entry ??= at<ApplyScreenModeFn>(OFF_APPLY_SCREEN_MODE).fnptr;
        if (entry == null) { return false; }
        SizeI current = back_buffer();
        if (previous == AltEnterPolicy.Windowed) {
            _alt_enter_maximized = IsZoomed(_resize_window);
            _alt_enter_windowed = _alt_enter_maximized && !_normal_client.IsEmpty ? _normal_client : current;
            // Reset the Win32 maximize state before changing styles; Wine can otherwise retain fixed size hints
            // after the round trip even though the restored caption has a resize frame.
            if (_alt_enter_maximized) { ShowWindow(_resize_window, 9); } // SW_RESTORE
        }
        _alt_enter_size = next == AltEnterPolicy.Windowed && !_alt_enter_windowed.IsEmpty ? _alt_enter_windowed : current;
        mode = next;
        try {
            entry();
            if (next == AltEnterPolicy.Windowed && _alt_enter_maximized) {
                ShowWindow(_resize_window, 3); // SW_MAXIMIZE, after the normal client rect is restored
                _alt_enter_maximized = false;
            }
            _logger.Info($"Alt+Enter: screen mode {previous} -> {next}, client {_alt_enter_size}");
        }
        catch { mode = previous; throw; }
        finally { _alt_enter_size = SizeI.Zero; }
        return true;
    }
}
