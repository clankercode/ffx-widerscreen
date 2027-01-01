using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private const int SettingsScreenMode = 8, AppDisplayModePending = 0x17;
    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLWin = 0x5B, VkRWin = 0x5C;

    private sealed record ScreenModeToast(string Text, long StartTimestamp);

    private string? _alt_enter_queued;
    private ScreenModeToast? _screen_mode_toast;
    private ApplyScreenModeFn? _screen_mode_entry;
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll", ExactSpelling = true)] private static extern short GetKeyState(int nVirtKey);

    private bool alt_enter_enabled => _alt_enter_input_hooks && _start_cfg.Mode == WiderscreenMode.Full && (_settings?.fix_altenter.get() ?? true);

    private static bool f11_modifiers_down() =>
        GetKeyState(VkShift) < 0 || GetKeyState(VkControl) < 0 || GetKeyState(VkMenu) < 0
        || GetKeyState(VkLWin) < 0 || GetKeyState(VkRWin) < 0;

    private static bool match_screen_mode_key(uint msg, uint key, uint flags, out string shortcut) {
        if (AltEnterPolicy.IsChord(msg, key, flags)) { shortcut = "Alt+Enter"; return true; }
        if (msg == AltEnterPolicy.WmKeyDown && key == AltEnterPolicy.VkF11
            && AltEnterPolicy.IsF11(msg, key, f11_modifiers_down())) {
            shortcut = "F11";
            return true;
        }
        shortcut = "";
        return false;
    }

    // Skip the entire native Esc settings menu: the Video page and its asynchronous confirmation callbacks live
    // there. Also check the renderer's pending Video-pick flag before applying a deferred shortcut.
    private ScreenModeBlockReason screen_mode_block_reason(byte* app, bool inFrame = false) {
        if (app == null || app[APP_QUITTING] != 0 || IsIconic(_resize_window)) {
            return ScreenModeBlockReason.Silent;
        }
        return ScreenModeNotice.Reason(
            appMissing: false,
            quitting: false,
            iconic: false,
            escMenu: (_is_esc_menu ??= at<IntFn>(off_is_esc_menu).fnptr!)() != 0,
            movie: movie_playing(),
            loading: app[APP_LOADING] != 0,
            displayModePending: app[AppDisplayModePending] != 0,
            inFrame: inFrame);
    }

    private void show_screen_mode_block(string shortcut, ScreenModeBlockReason reason) {
        if (ScreenModeNotice.Message(shortcut, reason) is string text) {
            Volatile.Write(ref _screen_mode_toast, new ScreenModeToast(text, Stopwatch.GetTimestamp()));
        }
    }

    private bool try_queue_alt_enter(nint hwnd, uint flags, string shortcut) {
        if (!alt_enter_enabled || !_frame_ready || hwnd != GetForegroundWindow()) { return false; }
        // Consume repeated window messages without queuing another switch. DirectInput is filtered separately.
        if (AltEnterPolicy.IsFirstPress(flags)) {
            ScreenModeBlockReason blocked = screen_mode_block_reason(app_ptr(), _in_frame);
            if (blocked == ScreenModeBlockReason.None) { _alt_enter_queued = shortcut; }
            else { show_screen_mode_block(shortcut, blocked); }
        }
        return true;
    }

    private bool consume_alt_enter_char(nint hwnd) => alt_enter_enabled && _frame_ready && hwnd == GetForegroundWindow();

    private bool apply_queued_alt_enter(byte* app) {
        if (_alt_enter_queued is not string shortcut) { return false; }
        _alt_enter_queued = null;
        byte* settings = settings_ptr();
        if (settings == null || _resize_window != GetForegroundWindow()) { return false; }
        ref int mode = ref *(int*)(settings + SettingsScreenMode);
        int previous = mode;
        ScreenModeBlockReason blocked = screen_mode_block_reason(app);
        if (AltEnterPolicy.Next(previous, _last_nonwindowed, alt_enter_enabled, blocked != ScreenModeBlockReason.None) is not int next) {
            if (alt_enter_enabled && blocked != ScreenModeBlockReason.None) { show_screen_mode_block(shortcut, blocked); }
            return false;
        }
        ApplyScreenModeFn? entry = _screen_mode_entry ??= at<ApplyScreenModeFn>(off_apply_screen_mode).fnptr;
        if (entry == null) { return false; }
        Volatile.Write(ref _screen_mode_toast, null);
        remember_nonwindowed_mode(previous);
        mode = next;
        try {
            entry();
            _logger.Info($"{shortcut}: screen mode {previous} -> {next}");
        }
        catch { mode = previous; throw; }
        return true;
    }

    // Render thread: brief top-centre notice when Alt+Enter or F11 is pressed while blocked (movie, loading, Esc menu).
    private void render_screen_mode_toast() {
        ScreenModeToast? toast = Volatile.Read(ref _screen_mode_toast);
        if (toast == null) { return; }
        double elapsed = (double)(Stopwatch.GetTimestamp() - toast.StartTimestamp) / Stopwatch.Frequency;
        float alpha = ScreenModeNotice.Alpha(elapsed);
        if (alpha <= 0f) {
            if (elapsed >= ScreenModeNotice.TotalSeconds) {
                Interlocked.CompareExchange(ref _screen_mode_toast, null, toast);
            }
            return;
        }
        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        Vector2 size = ImGui.CalcTextSize(toast.Text);
        Vector2 disp = ImGui.GetIO().DisplaySize;
        if (disp.X <= 0f || disp.Y <= 0f) { return; }
        const float padX = 12f, padY = 6f, marginTop = 16f, rounding = 6f;
        var pos = new Vector2(MathF.Floor((disp.X - size.X) * 0.5f), marginTop + padY);
        var min = pos - new Vector2(padX, padY);
        var max = pos + size + new Vector2(padX, padY);
        dl.AddRectFilled(min, max, ScreenModeNotice.PackAbgr(0x101010, 0xC8, alpha), rounding);
        dl.AddRect(min, max, ScreenModeNotice.PackAbgr(0xFFFFFF, 0x48, alpha), rounding);
        dl.AddText(pos, ScreenModeNotice.PackAbgr(0xF5F5F5, 0xFF, alpha), toast.Text);
    }

    // Keyboard_Update fills the raw Phyre key array, then calls updateMappings to generate edge events.
    // Only filter that keyboard-owned call, before any consumer sees a Confirm or F11 mapping.
    private const nint OFF_KEYBOARD_UPDATE = 0x22D5C0, OFF_UPDATE_MAPPINGS = 0x22D550;
    private const int KeyState = 0x218, F11Key = 47, ReturnKey = 49, KeypadReturn = 87;
    private const int LeftCtrl = 89, LeftShift = 90, LeftAlt = 91, RightCtrl = 92, RightShift = 93, RightAlt = 94;
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void InputDeviceFn(nint device);
    private InputDeviceFn? _keyboard_next, _mapping_next;
    private nint _polling_keyboard;
    private AltEnterReturnMask _return_mask, _keypad_return_mask, _f11_mask;
    private bool _alt_enter_input_hooks;

    private void init_alt_enter_input() {
        _alt_enter_input_hooks = at<InputDeviceFn>(off_keyboard_update).hook(this, h_keyboard_update)
                             && at<InputDeviceFn>(off_update_mappings).hook(this, h_input_mappings);
        if (!_alt_enter_input_hooks) { _logger.Error("could not queue Alt+Enter/F11 keyboard hooks; shortcut is off"); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_keyboard_update(nint device) {
        InputDeviceFn next = _keyboard_next ??= at<InputDeviceFn>(off_keyboard_update).chain_from(h_keyboard_update).fnptr!;
        nint previous = _polling_keyboard;
        _polling_keyboard = device;
        try { next(device); }
        finally { _polling_keyboard = previous; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_input_mappings(nint device) {
        InputDeviceFn next = _mapping_next ??= at<InputDeviceFn>(off_update_mappings).chain_from(h_input_mappings).fnptr!;
        if (device != 0 && device == _polling_keyboard && _window_thread == GetCurrentThreadId()) {
            byte* keys = (byte*)device + KeyState;
            bool alt = keys[LeftAlt] != 0 || keys[RightAlt] != 0;
            bool ctrlOrShift = keys[LeftCtrl] != 0 || keys[RightCtrl] != 0 || keys[LeftShift] != 0 || keys[RightShift] != 0;
            bool mask = alt_enter_enabled && _frame_ready;
            if (_return_mask.Update(keys[ReturnKey] != 0, alt, mask)) { keys[ReturnKey] = 0; }
            if (_keypad_return_mask.Update(keys[KeypadReturn] != 0, alt, mask)) { keys[KeypadReturn] = 0; }
            if (_f11_mask.Update(keys[F11Key] != 0, !alt && !ctrlOrShift, mask)) { keys[F11Key] = 0; }
        }
        next(device);
    }
}
