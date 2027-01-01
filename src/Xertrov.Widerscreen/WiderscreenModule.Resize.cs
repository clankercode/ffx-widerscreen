using System.Diagnostics;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    // FFX 25501027 (0537b2a1…686d), Ghidra: WNDCLASS callback at 0x00626cee, RET 0x10 at 0x0062532c.
    private const nint OFF_WND_PROC = 0x225130;
    // FFXApplication_resize(app): ECX -> ESI, graphicResize, then tail jump to PApplication_resize.
    private const nint OFF_APP_RESIZE = 0x2F9A0;
    private const int APP_RESIZE_PENDING = 0x14, APP_QUITTING = 0x39;
    private const uint SIZE_MINIMIZED = 1;
    private const nint OFF_G_HWND = 0x8C9CE8, OFF_G_WINDOW_HOSTED = 0x8C9CD2;
    private const uint WM_GETMINMAXINFO = 0x24, WM_SIZE = 5, WM_EXITSIZEMOVE = 0x0232;
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate nint WndProcFn(nint hwnd, uint msg, nuint wparam, nint lparam);

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int AppResizeFn(PApplication* app);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect {
        public int Left, Top, Right, Bottom;
        public readonly SizeI Size => new(Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo {
        public int ReservedX, ReservedY, MaxSizeX, MaxSizeY, MaxPositionX, MaxPositionY;
        public int MinTrackX, MinTrackY, MaxTrackX, MaxTrackY;
    }

    [DllImport("user32.dll", ExactSpelling = true)] private static extern int GetWindowLongA(nint hwnd, int index);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int SetWindowLongA(nint hwnd, int index, int value);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetClientRect(nint hwnd, out WinRect rect);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetWindowRect(nint hwnd, out WinRect rect);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool AdjustWindowRectEx(ref WinRect rect, uint style, bool menu, uint exstyle);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetMenu(nint hwnd);
    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern uint GetCurrentThreadId();

    private nint _resize_window;
    private uint _window_thread;
    // _frame_ready: the first frame has returned 0; _in_frame: the re-entry guard. _game_sized: a screen-mode change
    // or a Video-page pick ran since the last commit, so the size the window takes next is the game's choice, not a
    // drag's, and does not become the manual (session) size.
    private bool _frame_ready, _in_frame, _game_sized;
    // The resize path threw once (review L2): no more commits or staging this session, and the game's own WM_SIZE
    // resize does the work. Nothing is thrown into the game.
    private bool _resize_failed;
    private bool _limits_logged;                             // the track limits were logged once (review L5)
    private PendingWindowSize _pending_size;
    private ResizeDragLog _drag_log;
    private bool _in_quiet_drag_commit, _drag_exit_seen;
    private SizeI _session_size;

    private bool log_verbose => _cfg.LogVerbose;
    private bool suppress_drag_log => !log_verbose && (_in_quiet_drag_commit || _drag_log.Active);

    private void emit_drag_ended(DragLogSummary summary, byte* scene) {
        _logger.Info($"resize: drag ended {summary.StartSize} -> {summary.EndSize} " +
                     $"({summary.Steps} {(summary.Steps == 1 ? "step" : "steps")}, avg {summary.AvgResizeMs:0.00} ms, max {summary.MaxResizeMs:0.00} ms)");
        if (_readout.Length > 0 && _readout != _logged_readout) {
            _logged_readout = _readout;
            _logger.Info(_readout);
        }
        log_post_targets(scene);
    }

    private void flush_drag_log_now(byte* scene) {
        _drag_exit_seen = false;
        if (_drag_log.Finish(out DragLogSummary summary)) { emit_drag_ended(summary, scene); }
    }
    private SizeI _failed_resize;
    private long _last_frame_start, _window_frames;
    private bool _window_hooks;
    private bool _window_start_pending = true, _last_zoomed;
    private SizeI _normal_client;
    // step 6c: the window-procedure and frame hooks' next links and the commit path's callees, resolved once (every
    // window message, mouse moves included, goes through the first)
    private WndProcFn? _wnd_proc_next;
    private FhCall.d_Phyre_PFramework_PApplication_frame? _frame_next;
    private SubmitRendererFn? _submit_render;
    private AppResizeFn? _app_resize;

    private void init_resize() {
        bool frame_hook = FhCall.Phyre_PFramework_PApplication_frame.hook(this, h_window_frame);
        if (!frame_hook) { _logger.Error("could not queue the frame hook; state may lag while the Esc menu is open"); }
        if (_start_cfg.Mode != WiderscreenMode.Full) { return; }
        _window_hooks = frame_hook && at<WndProcFn>(off_wnd_proc).hook(this, h_resize_wnd_proc);
        if (!_window_hooks) { _logger.Error("could not queue the window resize hooks; resize is off"); }
        else { init_alt_enter_input(); }
    }

    private bool resize_windowed(nint hwnd, uint style) => _window_hooks && hwnd != 0 && hwnd == _resize_window
        && WindowResizePolicy.Enabled(_start_cfg.Mode == WiderscreenMode.Full, _start_cfg.FixResize,
            *FhUtil.ptr_at<byte>(off_g_window_hosted) != 0, style);

    private void make_window_resizable() {
        nint hwnd = _resize_window;
        if (hwnd == 0 || !resize_hooks_installed()) { return; }
        uint style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
        uint new_style = style | WindowResizePolicy.ResizeStyle;
        if (!resize_windowed(hwnd, style) || new_style == style) { return; }
        if (!GetWindowRect(hwnd, out WinRect outer) || !GetClientRect(hwnd, out WinRect client)
            || !adjust_rect(hwnd, new_style, ref client)) { return; }
        if (SetWindowLongA(hwnd, GWL_STYLE, unchecked((int)new_style)) == 0 && Marshal.GetLastPInvokeError() != 0) {
            _logger.Warning("resize: Windows rejected the resizable style");
            return;
        }
        if (!SetWindowPos(hwnd, 0, outer.Left, outer.Top, client.Size.W, client.Size.H,
                          SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED)) {
            _logger.Warning("resize: Windows could not refresh the resizable frame");
        }
    }

    private bool resize_hooks_installed() => at<WndProcFn>(off_wnd_proc).chain_from(h_resize_wnd_proc).fnptr != null
        && FhCall.Phyre_PFramework_PApplication_frame.chain_from(h_window_frame).fnptr != null;

    /// <summary>Whether a manual window size is in force: the resizable windowed game window has one. The style is
    ///     read again on each game update (once per frame, not per window message).</summary>
    private bool manual_size_in_force(nint hwnd) => !_session_size.IsEmpty && hwnd != 0
        && resize_windowed(hwnd, unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE)));

    /// <summary>Review L2: the first error in the resize path ends resizing for this session with one log line;
    ///     nothing is thrown into the game. The window keeps its frame: WM_SIZE is left to the game's own handler,
    ///     whose post-animate resize then applies it, as without the fix.</summary>
    private void resize_failed(string what) {
        if (_resize_failed) { return; }
        _resize_failed = true;
        _pending_size = default;
        _session_size = SizeI.Zero;
        _game_sized = false;
        _logger.Error($"resize stopped for this session ({what}); the game's own window resize takes over from here");
    }

    /// <summary>After a commit threw: hands the window's client size to the game's own post-animate resize, so this
    ///     frame does not draw the old render size into the resized window.</summary>
    private void settle_stock(byte* app) {
        try {
            if (GetClientRect(_resize_window, out WinRect rect) && WindowResizePolicy.Valid(rect.Size)) {
                set_app_client(app, rect.Size);
                app[APP_RESIZE_PENDING] = 1;
            }
        }
        catch { /* nothing more to try: the next WM_SIZE reaches the game's handler anyway */ }
    }

    private static SizeI app_client(byte* app) => new(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT));

    private static void set_app_client(byte* app, SizeI size) {
        *(int*)(app + APP_WIDTH) = size.W;
        *(int*)(app + APP_HEIGHT) = size.H;
    }

    private static SizeI back_buffer() {
        byte* rnd = FhUtil.ptr_at<byte>(off_g_renderer);
        return new(*(int*)(rnd + RENDERER_BB_W), *(int*)(rnd + RENDERER_BB_H));
    }

    private static bool adjust_rect(nint hwnd, uint style, ref WinRect rect) =>
        AdjustWindowRectEx(ref rect, style, GetMenu(hwnd) != 0, unchecked((uint)GetWindowLongA(hwnd, GWL_EXSTYLE)));

    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private nint h_resize_wnd_proc(nint hwnd, uint msg, nuint wparam, nint lparam) {
        WndProcFn next = _wnd_proc_next ??= at<WndProcFn>(off_wnd_proc).chain_from(h_resize_wnd_proc).fnptr!;
        if (hwnd != 0 && hwnd == _resize_window && match_screen_mode_key(msg, (uint)wparam, (uint)lparam, out string shortcut)
            && GetCurrentThreadId() == _window_thread && try_queue_alt_enter(hwnd, (uint)lparam, shortcut)) { return 0; }
        // Swallow the chord's WM_SYSCHAR too, or DefWindowProc beeps for the missing menu item (windowed has WS_SYSMENU).
        if (hwnd != 0 && hwnd == _resize_window && AltEnterPolicy.IsChordChar(msg, (uint)wparam, (uint)lparam)
            && GetCurrentThreadId() == _window_thread && consume_alt_enter_char(hwnd)) { return 0; }
        if (hwnd != 0 && hwnd == _resize_window && msg == WM_EXITSIZEMOVE && GetCurrentThreadId() == _window_thread) {
            _drag_exit_seen = true;
        }
        // Only resize messages need to query the window style.
        if (hwnd == 0 || hwnd != _resize_window || (msg != WM_SIZE && msg != WM_GETMINMAXINFO)
            || GetCurrentThreadId() != _window_thread) {
            return next(hwnd, msg, wparam, lparam);
        }

        // Everything the fix adds around the game's handler is in try/catch (review L2): the first error ends
        // resizing for this session with one log line (resize_failed), and from then on the game's handler works
        // alone, as without the fix. The chain itself is outside both blocks: what it throws is the game's own.
        uint style = 0;
        bool windowed = false, stage = false;
        byte* app = null;
        SizeI current = SizeI.Zero;
        byte old_pending = 0;
        try {
            style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
            windowed = resize_windowed(hwnd, style);
            app = app_ptr();
            // Stock WM_SIZE writes the application dimensions immediately, even if sent synchronously from a resize.
            // Chain first, then stage its result and leave the current frame's inputs unchanged until the next frame.
            bool can_stage = msg == WM_SIZE && wparam != SIZE_MINIMIZED && windowed && !_resize_failed && _frame_ready && app != null;
            current = can_stage ? app_client(app) : SizeI.Zero;
            old_pending = can_stage ? app[APP_RESIZE_PENDING] : (byte)0;
            stage = can_stage;
        }
        catch (Exception e) { resize_failed($"window message {msg}, before the game's handler: {e.Message}"); }
        nint result = next(hwnd, msg, wparam, lparam);
        try {
            if (stage) {
                SizeI size = app_client(app);
                set_app_client(app, current);
                app[APP_RESIZE_PENDING] = old_pending;
                _pending_size.Offer(size);
            }
            if (msg == WM_GETMINMAXINFO && lparam != 0) { apply_track_limits(hwnd, style, windowed, lparam); }
        }
        catch (Exception e) { resize_failed($"window message {msg}, after the game's handler: {e.Message}"); }
        return result;
    }

    /// <summary>WM_GETMINMAXINFO, after the game's handler (DefWindowProc, then both maximum track axes set to
    ///     0x10000): while windowed with the resizable style, the window cannot be dragged below a 640x360 client
    ///     size or above 8192x8192, frame included. The limits are logged once per session (review L5), so a live
    ///     check can read them from the log.</summary>
    private void apply_track_limits(nint hwnd, uint style, bool windowed, nint lparam) {
        if (!windowed || (style & WindowResizePolicy.ResizeStyle) != WindowResizePolicy.ResizeStyle) { return; }
        WinRect chrome = default;
        if (!adjust_rect(hwnd, style, ref chrome)) { return; }
        var info = (MinMaxInfo*)lparam;
        SizeI min = WindowResizePolicy.TrackSize(WindowResizePolicy.MinClient, chrome.Size);
        SizeI max = WindowResizePolicy.TrackSize(WindowResizePolicy.MaxClient, chrome.Size);
        if (!_limits_logged) {
            _limits_logged = true;
            _logger.Info($"resize: track limits {info->MinTrackX}x{info->MinTrackY} to {info->MaxTrackX}x{info->MaxTrackY} " +
                         $"become {min.W}x{min.H} to {max.W}x{max.H} (client {WindowResizePolicy.MinClient} to " +
                         $"{WindowResizePolicy.MaxClient}, frame {chrome.Size.W}x{chrome.Size.H})");
        }
        info->MinTrackX = Math.Max(info->MinTrackX, min.W);
        info->MinTrackY = Math.Max(info->MinTrackY, min.H);
        info->MaxTrackX = Math.Min(info->MaxTrackX, max.W);
        info->MaxTrackY = Math.Min(info->MaxTrackY, max.H);
        info->MaxSizeX = Math.Min(info->MaxSizeX, max.W);
        info->MaxSizeY = Math.Min(info->MaxSizeY, max.H);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private uint h_window_frame(PApplication* instance) {
        var next = _frame_next ??= FhCall.Phyre_PFramework_PApplication_frame.chain_from(h_window_frame).fnptr!;
        if (_in_frame || !_window_hooks || _resize_window == 0 || GetCurrentThreadId() != _window_thread) {
            return next(instance);
        }
        _in_frame = true;
        try {
            byte* app = (byte*)instance;
            long start = Stopwatch.GetTimestamp();
            long previous = _last_frame_start;
            _last_frame_start = start;
            _window_frames++;
            int resize_result = 0;
            WiderscreenState? resized = null;
            if (_drag_log.Active && app[APP_QUITTING] != 0) {
                flush_drag_log_now(*(byte**)FhUtil.ptr_at<nint>(off_g_scene));
            }
            if (!_resize_failed && _frame_ready && app[APP_QUITTING] == 0) {
                // review L2: an error is logged once and ends resizing for the session; the stock frame still runs
                try {
                    if (_window_start_pending) {
                        _window_start_pending = false;
                        byte* settings = settings_ptr();
                        if (settings != null) { remember_nonwindowed_mode(*(int*)(settings + SettingsScreenMode)); }
                        restore_window_size();
                    }
                    if (_drag_log.Active && (log_verbose || _alt_enter_queued != null || _game_sized)) {
                        flush_drag_log_now(*(byte**)FhUtil.ptr_at<nint>(off_g_scene));
                    }
                    bool mode_switched = apply_queued_alt_enter(app);
                    if (_start_cfg.FixResize && !mode_switched && (_cfg.AspectSweepSeconds > 0f || _aspect_sweep_period > 0f)) {
                        update_aspect_sweep(start);
                    }
                    if (_start_cfg.FixResize || mode_switched) {
                        resize_result = commit_window_size(app, start, previous, out resized, mode_switched);
                    }
                    if (resized != null) { _drag_exit_seen = false; }
                    else if (_drag_log.Active) {
                        if (_drag_exit_seen) {
                            flush_drag_log_now(*(byte**)FhUtil.ptr_at<nint>(off_g_scene));
                        } else if (_drag_log.TrySettle(start, Stopwatch.Frequency, out DragLogSummary settled)) {
                            emit_drag_ended(settled, *(byte**)FhUtil.ptr_at<nint>(off_g_scene));
                        }
                    }
                }
                catch (Exception e) { resize_failed($"frame {_window_frames}: {e.Message}"); settle_stock(app); }
            }
            if (resize_result != 0) { return unchecked((uint)resize_result); }
            if (resized != null && !_update_failed) {
                try { publish_state(resized, *(byte**)FhUtil.ptr_at<nint>(off_g_scene)); }
                catch (Exception e) { _update_failed = true; _logger.Error($"readout stopped: {e}"); }
            }
            uint result = next(instance);
            _frame_ready = result == 0;
            if (_frame_ready && _settings?.dev_hook_timing.get() == 2) {
                byte* scene = *(byte**)FhUtil.ptr_at<nint>(off_g_scene);
                string vp_text = is_ffx2 ? $"viewport {(expands_scene ? "expanded" : "16:9")}"
                    : $"output aspect {*FhUtil.ptr_at<float>(OFF_OUTPUT_ASPECT):0.######}";
                _logger.Info($"frame policy {_window_frames}: room {current_room_id()}, scene {policy_inputs(app, scene).Scene}, " +
                             $"applied {_policy_kind}, {vp_text}");
            }
            return result;
        }
        finally { _in_frame = false; }
    }

    private int commit_window_size(byte* app, long frame_start, long previous_start, out WiderscreenState? resized, bool mode_switch = false) {
        resized = null;
        // A size the game asked for since the last commit (a screen-mode change, a Video-page pick) is no manual
        // size. The flag lasts until here, whatever this commit then does.
        bool game_asked = _game_sized;
        _game_sized = false;
        uint style = unchecked((uint)GetWindowLongA(_resize_window, GWL_STYLE));
        if (!mode_switch && !resize_windowed(_resize_window, style)) {
            _pending_size = default;
            _failed_resize = SizeI.Zero;
            return 0;
        }
        // Re-poll the client boundary as a fallback (e.g. Wine can deliver a ConfigureNotify before
        // WM_SIZE); never touch targets for zero or minimized sizes, or for same-size notifications.
        if (IsIconic(_resize_window) || !GetClientRect(_resize_window, out WinRect rect)
            || !WindowResizePolicy.Valid(rect.Size)) {
            if (mode_switch) { _pending_size = default; }
            return 0;
        }
        // SW_RESTORE can stage the old normal rect before applyScreenMode changes the window style and size.
        _pending_size.Reconcile(mode_switch, rect.Size, app_client(app));
        SizeI old = back_buffer();
        bool zoomed = IsZoomed(_resize_window), zoom_changed = _last_zoomed != zoomed;
        _last_zoomed = zoomed;
        if (!_pending_size.TryTake(old, out SizeI size)) {
            _failed_resize = SizeI.Zero;
            // A zoom change without a resize commit can still save the current size during a sweep.
            if (zoom_changed) { remember_window_size(rect.Size, zoomed, game_asked); }
            _normal_client = WindowResizePolicy.NormalAfterCommit(_normal_client, rect.Size, style, zoomed);
            return 0;
        }
        if (size == _failed_resize) { return 0; }  // don't hammer D3D with the same failed size
        byte* scene = *(byte**)FhUtil.ptr_at<nint>(off_g_scene);
        if (scene == null || *(byte**)(scene + scene_postprocess) == null) { return 0; }
        long resize_start = Stopwatch.GetTimestamp();
        int submit = (_submit_render ??= at<SubmitRendererFn>(off_submit_render).fnptr!)(app + APP_RENDERER);
        if (submit != 0) { return submit; }
        (_sync_render ??= at<VoidFn>(off_sync_render).fnptr!)();
        SizeI previous_client = app_client(app);
        PolicyKind previous_kind = _policy_kind;
        set_app_client(app, size);
        app[APP_RESIZE_PENDING] = 0;                      // don't let the post-animate path resize a second time
        PolicyInputs inputs = policy_inputs(app, scene);
        PolicyDecision desired = decide_policy(_cfg, WindowResizePolicy.PolicySize(old, size), inputs);   // the rule, then consumer requests
        if (!PolicyDebouncer.IsTransit(desired, inputs)) { _policy_kind = desired.Kind; }
        int result = (_app_resize ??= at<AppResizeFn>(off_app_resize).fnptr!)((PApplication*)app);
        SizeI actual = back_buffer();
        if (result != 0 || actual != size) {
            _failed_resize = size;
            if (result == 0 && WindowResizePolicy.Valid(old)) {
                // ResizeBuffers can fail without propagating its HRESULT to FFXApplication_resize.
                // Rebuild scene-dependent state at the last committed size rather than drawing into mismatched targets.
                set_app_client(app, old);
                _policy_kind = previous_kind;
                result = (_app_resize ??= at<AppResizeFn>(off_app_resize).fnptr!)((PApplication*)app);
            }
            _logger.Error($"resize: asked for {size} but back buffer is {actual} (FFX resize result {result})");
            return result;
        }
        _failed_resize = SizeI.Zero;
        _session_size = DisplayModePolicy.SessionAfterCommit(_session_size, size, previous_client, game_asked);
        if (_aspect_sweep_period <= 0f && (!_session_size.IsEmpty || zoom_changed)) {
            remember_window_size(size, zoomed, game_asked);
        }
        // Track the normal size for restore even during a sweep, when the resize commit skips saving.
        _normal_client = WindowResizePolicy.NormalAfterCommit(_normal_client, size, style, zoomed);
        SizeI target = new(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h));
        if (is_ffx2) { resize_x2_target_a8(scene); }
        _refit_want = expands_scene ? Wide3DMath.WideTarget(_cfg, size) : SizeI.Zero;
        reapply_camera(scene);
        PolicyKind kind = _policy_kind;
        var layout = new ScreenLayout {           // this commit's sizes (step 5 review L2), not the last published state
            Render = actual, Box16x9 = WsState.UiBox(_cfg, actual, kind), UiRegion = WsState.UiRegion(_cfg, actual, kind),
            AnchorMode = _cfg.AnchorMode,
        };
        bool quiet_drag = !log_verbose && !mode_switch && !game_asked;
        _in_quiet_drag_commit = quiet_drag;
        try {
            if (is_ffx2) { update_ui_x2(scene, _cfg, target, layout); }
            else { update_ui(scene, _cfg, target, layout); }  // Iggy may be active, which skips Sg_MainLoop
        }
        finally { _in_quiet_drag_commit = false; }
        PolicyDecision applied = PolicyDebouncer.IsTransit(desired, inputs) ? _debounce.Applied : desired;
        ResolutionSource source = resolution_source(size, actual);
        resized = WsState.Build(_state.Sequence, _cfg, size, actual, target, inputs, applied, source);
        double resize_ms = Stopwatch.GetElapsedTime(resize_start).TotalMilliseconds;
        double frame_ms = previous_start == 0 ? 0 : Stopwatch.GetElapsedTime(previous_start, frame_start).TotalMilliseconds;
        if (quiet_drag) {
            if (_drag_log.Record(old, size, resize_ms, frame_start)) {
                _logger.Info($"resize: drag started from {old} (frame {_window_frames})");
            }
        } else {
            _logger.Info($"resize frame {_window_frames}: client {size}, back buffer {actual}, scene {target}, " +
                         $"thread {_window_thread}, resize {resize_ms:0.00} ms, interval {frame_ms:0.00} ms");
        }
        return 0;
    }

    private const nint OFF_SUBMIT_RENDER = 0x1B6C50;
    private const int APP_RENDERER = 0x124;
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int SubmitRendererFn(byte* renderer);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool IsIconic(nint hwnd);
}
