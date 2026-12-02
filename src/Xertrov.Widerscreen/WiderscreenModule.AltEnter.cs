using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private const int SettingsScreenMode = 8, AppDisplayModePending = 0x17;
    private const uint MonitorDefaultToPrimary = 1;
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorPoint { public int X, Y; }
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromPoint(MonitorPoint point, uint flags);

    private bool _alt_enter_queued, _alt_enter_switching;
    private SizeI _alt_enter_size, _alt_enter_windowed;
    private bool _alt_enter_maximized;
    private ApplyScreenModeFn? _screen_mode_entry;
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetForegroundWindow();

    private bool alt_enter_enabled => _alt_enter_input_hooks && _start_cfg.Mode == WiderscreenMode.Full && (_settings?.fix_altenter.get() ?? true);

    // Skip the entire native Esc settings menu: the Video page and its asynchronous confirmation callbacks live
    // there. Also check the renderer's pending Video-pick flag before applying a deferred shortcut.
    private bool alt_enter_busy(byte* app) => app == null || app[APP_QUITTING] != 0 || app[APP_LOADING] != 0
        || app[AppDisplayModePending] != 0 || movie_playing()
        || (_is_esc_menu ??= at<IntFn>(OFF_IS_ESC_MENU).fnptr!)() != 0 || IsIconic(_resize_window);

    private bool try_queue_alt_enter(nint hwnd, uint flags) {
        if (!alt_enter_enabled || !_frame_ready || hwnd != GetForegroundWindow()) { return false; }
        // Consume repeated window messages without queuing another switch. DirectInput is filtered separately.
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
        remember_nonwindowed_mode(previous);
        SizeI current = back_buffer();
        if (previous == AltEnterPolicy.Windowed) {
            _alt_enter_maximized = IsZoomed(_resize_window);
            _alt_enter_windowed = _alt_enter_maximized && !_normal_client.IsEmpty ? _normal_client : current;
            // Reset the Win32 maximize state before changing styles; Wine can otherwise retain fixed size hints
            // after the round trip even though the restored caption has a resize frame.
            if (_alt_enter_maximized) { ShowWindow(_resize_window, 9); } // SW_RESTORE
        }
        // applyScreenMode sets the window at (0,0) and switches the primary display mode,
        // regardless of the monitor the current window overlaps.
        MonitorInfoEx monitor = default;
        monitor.Info.Size = (uint)sizeof(MonitorInfoEx);
        bool haveMonitor = AltEnterPolicy.IsNonwindowed(next) && GetMonitorInfoExA(
            MonitorFromPoint(default, MonitorDefaultToPrimary), &monitor);
        SizeI monitorSize = !haveMonitor ? default : next == AltEnterPolicy.Borderless ? monitor.Info.Bounds.Size
            : read_display_mode(monitor.DeviceName);
        if (AltEnterPolicy.IsNonwindowed(next)) {
            string display = haveMonitor ? Marshal.PtrToStringAnsi((nint)monitor.DeviceName) ?? "unknown" : "unknown";
            string size = monitorSize.IsEmpty ? "size unavailable" : monitorSize.ToString();
            _logger.Info($"Alt+Enter: primary monitor {display}, {size}");
        }
        SizeI game = new(*(short*)(settings + SETTINGS_RES_W), *(short*)(settings + SETTINGS_RES_H));
        SizeI requested = AltEnterPolicy.RequestedSize(next, _alt_enter_windowed, _override, monitorSize, game);
        _alt_enter_size = requested;
        _alt_enter_switching = true;
        mode = next;
        try {
            entry();
            if (next == AltEnterPolicy.Windowed && _alt_enter_maximized) {
                ShowWindow(_resize_window, 3); // SW_MAXIMIZE, after the normal client rect is restored
                _alt_enter_maximized = false;
            }
            _logger.Info($"Alt+Enter: screen mode {previous} -> {next}, requested {requested}");
            if (next == AltEnterPolicy.Fullscreen) { log_fullscreen_mode(requested, haveMonitor ? monitor.DeviceName : null); }
        }
        catch { mode = previous; throw; }
        finally { _alt_enter_size = SizeI.Zero; _alt_enter_switching = false; }
        return true;
    }

    // applyScreenMode is void and ignores the ChangeDisplaySettingsA result, so observe the current mode
    // rather than reporting that the OS accepted it. DEVMODEA offsets are the Windows SDK layout.
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoEx {
        public MonitorInfo Info;
        public fixed byte DeviceName[32]; // MONITORINFOEXA.szDevice[CCHDEVICENAME]
    }

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoA", ExactSpelling = true)]
    private static extern bool GetMonitorInfoExA(nint monitor, MonitorInfoEx* info);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool EnumDisplaySettingsA(byte* deviceName, uint mode, byte* devMode);

    private static SizeI read_display_mode(byte* deviceName) {
        const int devModeSize = 156;
        byte* mode = stackalloc byte[devModeSize];
        new Span<byte>(mode, devModeSize).Clear();
        *(ushort*)(mode + 36) = devModeSize;
        return EnumDisplaySettingsA(deviceName, uint.MaxValue, mode) // ENUM_CURRENT_SETTINGS
            ? new(*(int*)(mode + 108), *(int*)(mode + 112)) : default;
    }

    private void log_fullscreen_mode(SizeI requested, byte* deviceName) {
        SizeI observed = read_display_mode(deviceName);
        string display = deviceName == null ? "primary display" : "target display";
        if (observed.IsEmpty) {
            _logger.Warning("Alt+Enter: the game discards the fullscreen result and the current display mode could not be read");
        }
        else if (observed != requested) {
            _logger.Warning($"Alt+Enter: fullscreen requested {requested}; {display} reports {observed}. The game does not report mode-change failures.");
        }
        else { _logger.Info($"Alt+Enter: {display} reports fullscreen size {observed}"); }
    }

    // Keyboard_Update fills the raw Phyre key array, then calls updateMappings to generate edge events.
    // Only filter that keyboard-owned call, before any consumer sees a Confirm mapping.
    private const nint OFF_KEYBOARD_UPDATE = 0x22D5C0, OFF_UPDATE_MAPPINGS = 0x22D550;
    private const int KeyState = 0x218, ReturnKey = 49, KeypadReturn = 87, LeftAlt = 91, RightAlt = 94;
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void InputDeviceFn(nint device);
    private InputDeviceFn? _keyboard_next, _mapping_next;
    private nint _polling_keyboard;
    private AltEnterReturnMask _return_mask, _keypad_return_mask;
    private bool _alt_enter_input_hooks;

    private void init_alt_enter_input() {
        _alt_enter_input_hooks = at<InputDeviceFn>(OFF_KEYBOARD_UPDATE).hook(this, h_keyboard_update)
                             && at<InputDeviceFn>(OFF_UPDATE_MAPPINGS).hook(this, h_input_mappings);
        if (!_alt_enter_input_hooks) { _logger.Error("could not queue Alt+Enter keyboard hooks; shortcut is off"); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_keyboard_update(nint device) {
        InputDeviceFn next = _keyboard_next ??= at<InputDeviceFn>(OFF_KEYBOARD_UPDATE).chain_from(h_keyboard_update).fnptr!;
        nint previous = _polling_keyboard;
        _polling_keyboard = device;
        try { next(device); }
        finally { _polling_keyboard = previous; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_input_mappings(nint device) {
        InputDeviceFn next = _mapping_next ??= at<InputDeviceFn>(OFF_UPDATE_MAPPINGS).chain_from(h_input_mappings).fnptr!;
        if (device != 0 && device == _polling_keyboard && _window_thread == GetCurrentThreadId()) {
            byte* keys = (byte*)device + KeyState;
            bool alt = keys[LeftAlt] != 0 || keys[RightAlt] != 0;
            bool mask = alt_enter_enabled && _frame_ready;
            if (_return_mask.Update(keys[ReturnKey] != 0, alt, mask)) { keys[ReturnKey] = 0; }
            if (_keypad_return_mask.Update(keys[KeypadReturn] != 0, alt, mask)) { keys[KeypadReturn] = 0; }
        }
        next(device);
    }
}
