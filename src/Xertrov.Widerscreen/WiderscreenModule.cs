// xertrov.widerscreen: the game side of the step-2 skeleton.
//
// - Settings through Fahrenheit's provider (WiderscreenSettings below).
// - Resolution override (fix group "resolution"): the game starts at render.width x render.height instead of its
//   Resolution setting. Three hooks, all chaining to the original:
//     PWindowWin32Base_createWindow 0x00626cb0: before the window exists, the window description (application
//       +0x26c/+0x270) gets the override size; the window, its client rect and from it the D3D11 swap chain
//       (PRendererD3D11_initWindow 0x00595750 -> createDeviceAndSwapChain 0x00595800) and the scene and post-process
//       targets (PhyreScene_initPostProcess 0x006656e0 -> setResolutionScale 0x00652910) follow.
//     PWindowWin32Base_applyScreenMode 0x0062bf00 (Video page, screen-mode change): it sizes the window from the
//       game's Resolution setting (g_Settings +4/+6); while it runs that setting reads as the override, then the
//       player's own value is put back (GameSetting.ini is never changed by this mod).
//     Renderer_SetDisplayMode 0x0058df00 (Video page, resolution change): its w, h become the override.
//   No DXGI hook: widerscreen does not touch IDXGISwapChain::ResizeBuffers or Present, so the Fahrenheit runtime's
//   own hooks there (alpha12: loaded first; alpha13: loaded last, CallConvMemberFunction) are unaffected either way.
// - State readout: every game update reads the window, back buffer and scene-target sizes and the policy inputs,
//   publishes an immutable WiderscreenState when anything changed, logs one line, and raises the API events.
// - Hook check (review M1): Fahrenheit alpha12 only queues hooks at init and installs them after every module's init
//   (FhEnvironment.boot -> chain_finalize, whose result nobody sees), so a MinHook failure there is invisible to
//   hook()'s return value. The first game update therefore asks each hook's chain whether it was installed
//   (chain_from(hook).fnptr is null for a hook that never was) and whether createWindow ran, and logs an error that
//   names the hook when the override needed it.
//
// In dependency-only mode the hooks only chain: nothing is changed. Every address: ff33
// research/ffx/2026-12-02-widerscreen-step2.md (FFX.exe build 25501027, verified in Ghidra).

using System.Numerics;
using Hexa.NET.ImGui;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

[FhLoad(FhGameId.FFX)]
public sealed unsafe class WiderscreenModule : FhModule, IWiderscreen {

    // ---- settings ----
    private sealed class WiderscreenSettings : FhSettingProvider<WiderscreenModule> {
        // alpha12 has no enum-choice setting (FhSettingEnumChoice arrives with the settings rework); the three
        // choices are integer numbers until then. Fahrenheit does not clamp on load: WsConfig.From normalises.
        public readonly FhSettingNumber<int> mode          = new("mode", 0, 0, 1, 1);
        public readonly FhSettingNumber<int> render_width  = new("render.width", 0, 0, WsConfig.SIZE_MAX, 1);
        public readonly FhSettingNumber<int> render_height = new("render.height", 0, 0, WsConfig.SIZE_MAX, 1);
        public readonly FhSettingNumber<int> aspect        = new("render.aspect", 1, 0, 2, 1);
        public readonly FhSettingNumber<int> aspect_w      = new("render.aspect_w", 21, WsConfig.ASPECT_PART_MIN, WsConfig.ASPECT_PART_MAX, 1);
        public readonly FhSettingNumber<int> aspect_h      = new("render.aspect_h", 9, WsConfig.ASPECT_PART_MIN, WsConfig.ASPECT_PART_MAX, 1);
        public readonly FhSettingNumber<int> anchor        = new("ui.anchor", 0, 0, 1, 1);
        public readonly FhSettingToggle      fix_resolution = new("fix.resolution", true);
        public readonly FhSettingToggle      readout_imgui  = new("readout.imgui", false);

        protected override IEnumerable<FhSetting> get() =>
            [mode, render_width, render_height, aspect, aspect_w, aspect_h, anchor, fix_resolution, readout_imgui];

        public WsConfig read() => WsConfig.From(mode.get(), render_width.get(), render_height.get(), aspect.get(),
                                                aspect_w.get(), aspect_h.get(), anchor.get(),
                                                fix_resolution.get(), readout_imgui.get());
    }

    // ---- game addresses (offsets = VA - 0x400000) ----
    private const nint OFF_CREATE_WINDOW     = 0x226CB0; // 0x00626cb0 thiscall(window, title suffix) ret 4 -> 0 / <0
    private const nint OFF_APPLY_SCREEN_MODE = 0x22BF00; // 0x0062bf00 cdecl()
    private const nint OFF_SET_DISPLAY_MODE  = 0x18DF00; // 0x0058df00 thiscall(renderer, w, h) ret 8 -> 0 / 0x13

    private const nint OFF_G_APPLICATION  = 0x8C9CD8;  // 0x00cc9cd8 g_PhyreApplication (pointer)
    private const nint OFF_G_SETTINGS     = 0x1EFB504; // 0x022fb504 g_Settings (pointer)
    private const nint OFF_G_SCENE        = 0x8CB9D8;  // 0x00ccb9d8 g_PhyreScene (pointer)
    private const nint OFF_G_SCENE_3D     = 0x8CB9C0;  // 0x00ccb9c0 g_PhyreScene3D (byte)
    private const nint OFF_G_RENDERER     = 0x894F00;  // 0x00c94f00 the D3D11 render interface (object)
    private const nint OFF_G_FMV_MANAGER  = 0x8DED3C;  // 0x00cded3c g_FMVPlayerManager (pointer)
    private const nint OFF_G_MOVIE_PIC_ON = 0xD2A00C;  // 0x0112a00c g_MoviePictureOn (dword)
    private const nint OFF_G_ABMAP        = 0x8CC838;  // 0x00ccc838 g_GraphicAbmap (pointer)

    private const int APP_WIDTH = 0x26C, APP_HEIGHT = 0x270, APP_FULLSCREEN = 0x298, APP_LOADING = 0x3A0;
    private const int SETTINGS_RES_H = 0x4, SETTINGS_RES_W = 0x6;          // shorts: Resolution = W << 16 | H
    private const int RENDERER_BB_W = 0x78, RENDERER_BB_H = 0x7C;          // swap-chain desc BufferDesc.Width/Height
    private const int SCENE_TARGET_W = 0x10DD0, SCENE_TARGET_H = 0x10DD4;  // setResolutionScale's result
    private const int SCENE_POSTPROCESS = 0x10CC;                          // PostProcessManager*
    private const int FMV_PLAYING = 0x6D0;                                 // graphicIsVideoPlaying's byte
    private const int ABMAP_STATE = 0x4;                                   // graphicGetAbmap: up while < 2
    // PostProcessManager_resizeTargets 0x00697f20: the ten targets it resizes to the scene-target size
    private static readonly int[] PP_TARGETS = [0x8C, 0x90, 0x94, 0x98, 0x9C, 0xA4, 0xA8, 0x122C0, 0x1232C, 0x12330];

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int CreateWindowFn(nint window, nint suffix);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void ApplyScreenModeFn();
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int SetDisplayModeFn(nint renderer, int w, int h);

    private static FhCallHandle<T> at<T>(nint off) where T : Delegate => new(new FhCallLocation("FFX.exe", off));

    // ---- state ----
    private readonly WiderscreenSettings? _settings;
    private readonly string? _settings_error;
    private volatile WsConfig _cfg = WsConfig.Default;     // game thread writes (init, then per update); render thread reads
    private WsConfig _start_cfg = WsConfig.Default;        // the config the window was created with
    private SizeI _override = SizeI.Zero;                  // the size createWindow applied; zero = none
    private SizeI _requested = SizeI.Zero;                 // the size the config asks for (set by createWindow or the hook check)
    private volatile bool _create_window_ran;
    private bool _hooks_checked;
    private ResolutionSource _last_source = ResolutionSource.Game;
    private volatile WiderscreenState _state = WiderscreenState.Initial;
    private volatile string _readout = "";
    private long _seq;
    private bool _update_failed;
    private string _pp_sizes = "";

    public WiderscreenModule() {
        try { _settings = new WiderscreenSettings(); }
        catch (Exception e) { _settings_error = e.Message; }
    }

    // ---- IWiderscreen ----
    public int ApiMajor => ApiVersion.Major;
    public int ApiMinor => ApiVersion.Minor;
    public WiderscreenState State => _state;
    public event Action<StateChange>? StateChanged;
    public event Action<StateChange>? Resized;
    public event Action<StateChange>? PolicyChanged;
    public event Action<StateChange>? SceneChanged;

    public override bool init(FhModContext mod_context, FileStream global_state_file) {
        // Fahrenheit loads settings (FhSettings.initialize) before any module's init, so this is the saved config.
        _cfg = _start_cfg = _settings?.read() ?? WsConfig.Default;
        _logger.Info($"xertrov.widerscreen {mod_context.Manifest.Version} (API {ApiVersion.Text}): mode {WsState.Name(_cfg.Mode)}, " +
                     $"render {(_cfg.RenderWidth == 0 && _cfg.RenderHeight == 0 ? "game" : $"{_cfg.RenderWidth}x{_cfg.RenderHeight}")}, " +
                     $"aspect {WsState.Name(_cfg.Aspect)} ({_cfg.AspectW}:{_cfg.AspectH}), anchor {(_cfg.AnchorMode == UiAnchorMode.Edges ? "edges" : "centre16x9")}, " +
                     $"fix.resolution {_cfg.FixResolution}" + (_settings_error != null ? $"; settings unavailable: {_settings_error}" : ""));

        // hook() only queues here (alpha12); a failed install shows up in check_hooks on the first update.
        bool ok = at<CreateWindowFn>(OFF_CREATE_WINDOW).hook(this, h_create_window)
               && at<ApplyScreenModeFn>(OFF_APPLY_SCREEN_MODE).hook(this, h_apply_screen_mode)
               && at<SetDisplayModeFn>(OFF_SET_DISPLAY_MODE).hook(this, h_set_display_mode);
        if (!ok) { _logger.Error("could not queue the resolution hooks (FFX.exe not resolved?); the resolution override is off"); }
        FhApi.Events.Common.GameLoop.PreUpdate.subscribe(_ => on_update());
        return ok;
    }

    // ---- hooks ----

    /// <summary>Whether the resolution hooks keep the override: createWindow applied one at start. The config is not
    ///     consulted again on purpose: a mode, size or fix.resolution change takes effect at the next start.</summary>
    private bool override_active => !_override.IsEmpty;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_create_window(nint window, nint suffix) {
        _create_window_ran = true;
        try {
            byte* app = app_ptr();
            if (app != null) {
                var game = new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT));
                ResolutionPlan plan = ResolutionPlan.For(_start_cfg, game);
                if (plan.Apply) {
                    *(int*)(app + APP_WIDTH) = plan.Size.W;
                    *(int*)(app + APP_HEIGHT) = plan.Size.H;
                    _override = _requested = plan.Size;
                    bool fullscreen = *(app + APP_FULLSCREEN) != 0;
                    _logger.Info($"resolution: window {plan.Size} (game's Resolution {game}; {plan.Why})" +
                                 (fullscreen ? "; ScreenMode is SM_FULLSCREEN: a size the monitor has no mode for may fail, use SM_WINDOW or SM_BORDERLESS" : ""));
                } else {
                    _logger.Info($"resolution: game's {game} ({plan.Why})");
                }
            }
        }
        catch (Exception e) { _logger.Error($"create_window: {e.Message}"); }
        return at<CreateWindowFn>(OFF_CREATE_WINDOW).chain_from(h_create_window).fnptr!(window, suffix);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_apply_screen_mode() {
        short* res = null;
        short old_w = 0, old_h = 0;
        if (override_active) {
            byte* settings = settings_ptr();
            if (settings != null) {
                res = (short*)(settings + SETTINGS_RES_H);
                old_h = res[0]; old_w = res[1];
                res[0] = (short)_override.H; res[1] = (short)_override.W;
            }
        }
        try {
            at<ApplyScreenModeFn>(OFF_APPLY_SCREEN_MODE).chain_from(h_apply_screen_mode).fnptr!();
        }
        finally {
            if (res != null) {
                res[0] = old_h; res[1] = old_w;
                _logger.Info($"resolution: screen-mode change kept {_override} (game's Resolution stays {old_w}x{old_h})");
            }
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_set_display_mode(nint renderer, int w, int h) {
        if (override_active && (w != _override.W || h != _override.H)) {
            _logger.Info($"resolution: Video page asked for {w}x{h}; keeping {_override}");
            w = _override.W; h = _override.H;
        }
        return at<SetDisplayModeFn>(OFF_SET_DISPLAY_MODE).chain_from(h_set_display_mode).fnptr!(renderer, w, h);
    }

    /// <summary>Review M1: once, on the first game update (after Fahrenheit installed the hooks), logs an error for each
    ///     resolution hook the override needed that is not installed, and one if createWindow never ran.</summary>
    private void check_hooks(SizeI window) {
        _hooks_checked = true;
        bool create_in   = at<CreateWindowFn>(OFF_CREATE_WINDOW).chain_from(h_create_window).fnptr != null;
        bool apply_in    = at<ApplyScreenModeFn>(OFF_APPLY_SCREEN_MODE).chain_from(h_apply_screen_mode).fnptr != null;
        bool display_in  = at<SetDisplayModeFn>(OFF_SET_DISPLAY_MODE).chain_from(h_set_display_mode).fnptr != null;
        if (!_create_window_ran) {
            ResolutionPlan plan = ResolutionPlan.For(_start_cfg, window);
            if (plan.Apply) { _requested = plan.Size; }
            string why = create_in
                ? "its hook is installed but did not run before the first game update"
                : "its hook is not installed (look for \"MH_CreateHook() failed\" or \"MH_EnableHook() failed\" in the Fahrenheit log)";
            if (plan.Apply) {
                _logger.Error($"resolution override {plan.Size} NOT applied: PWindowWin32Base_createWindow 0x00626cb0 {why}; " +
                              $"the game runs at its own {window}");
            } else {
                _logger.Warning($"PWindowWin32Base_createWindow 0x00626cb0: {why} (no override asked for: {plan.Why})");
            }
        }
        string missing = (apply_in ? "" : " PWindowWin32Base_applyScreenMode 0x0062bf00")
                       + (display_in ? "" : " Renderer_SetDisplayMode 0x0058df00");
        if (missing.Length == 0) { return; }
        if (override_active) {
            _logger.Error($"resolution hooks not installed:{missing}; a Video-page screen-mode or resolution change will " +
                          $"resize the window to the game's Resolution instead of {_override} (see the Fahrenheit log)");
        } else {
            _logger.Warning($"resolution hooks not installed:{missing} (no override in force, so nothing changes)");
        }
    }

    // ---- game thread: readout ----

    private void on_update() {
        if (_update_failed) { return; }
        try {
            WsConfig cfg = _settings?.read() ?? WsConfig.Default;
            if (cfg != _cfg) {
                log_config_change(_cfg, cfg);
                _cfg = cfg;
            }
            byte* app = app_ptr();
            if (app == null) { return; }
            var window = new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT));
            if (!_hooks_checked) { check_hooks(window); }
            ResolutionSource source = WsState.Source(_requested, window);
            if (source != _last_source) {
                if (source == ResolutionSource.OverrideNotApplied) {
                    _logger.Warning($"resolution: the window is {window}, not the override's {_requested}");
                }
                _last_source = source;
            }
            byte* rnd = FhUtil.ptr_at<byte>(OFF_G_RENDERER);
            var render = new SizeI(*(int*)(rnd + RENDERER_BB_W), *(int*)(rnd + RENDERER_BB_H));
            byte* scene = *(byte**)FhUtil.ptr_at<nint>(OFF_G_SCENE);
            SizeI target = scene == null ? SizeI.Zero : new SizeI(*(int*)(scene + SCENE_TARGET_W), *(int*)(scene + SCENE_TARGET_H));
            var inp = new PolicyInputs(
                scene == null ? SceneKind.Unknown : (*FhUtil.ptr_at<byte>(OFF_G_SCENE_3D) != 0 ? SceneKind.Scene3D : SceneKind.PreRendered),
                movie_playing(),
                sphere_grid_up(),
                *(app + APP_LOADING) != 0);
            WiderscreenState old = _state;
            WiderscreenState next = WsState.Build(old.Sequence, cfg, window, render, target, inp, wide3d_available: false,
                                                  source);
            if (WsState.SameContent(old, next)) { return; }
            next = next with { Sequence = ++_seq };
            _state = next;
            var change = new StateChange { Old = old, New = next };
            _readout = WsState.Readout(next, cfg);
            _logger.Info(_readout);
            if (change.Resized) { log_post_targets(scene); }
            raise(StateChanged, change);
            if (change.Resized) { raise(Resized, change); }
            if (change.PolicyChanged) { raise(PolicyChanged, change); }
            if (change.SceneChanged) { raise(SceneChanged, change); }
        }
        catch (Exception e) {
            _update_failed = true;
            _logger.Error($"readout stopped: {e}");
        }
    }

    private void raise(Action<StateChange>? ev, StateChange change) {
        if (ev == null) { return; }
        foreach (Action<StateChange> h in ev.GetInvocationList().Cast<Action<StateChange>>()) {
            try { h(change); }
            catch (Exception e) { _logger.Error($"a widerscreen event subscriber threw: {e.Message}"); }
        }
    }

    private void log_config_change(WsConfig old, WsConfig cfg) {
        _logger.Info($"settings changed: mode {WsState.Name(cfg.Mode)}, render {cfg.RenderWidth}x{cfg.RenderHeight}, " +
                     $"aspect {WsState.Name(cfg.Aspect)} ({cfg.AspectW}:{cfg.AspectH}), anchor {cfg.AnchorMode}, " +
                     $"fix.resolution {cfg.FixResolution}, readout.imgui {cfg.ReadoutImgui}");
        if (old.Mode != cfg.Mode || old.RenderWidth != cfg.RenderWidth || old.RenderHeight != cfg.RenderHeight
            || old.FixResolution != cfg.FixResolution) {
            _logger.Info("the render size, mode and fix.resolution apply at the next game start");
        }
    }

    /// <summary>Census open question 11: the ten post-process targets' sizes (PostProcessManager_resizeTargets
    ///     0x00697f20; a target's texture is [t] unless byte [t+4] is set, size at texture +0x1c/+0x20).</summary>
    private void log_post_targets(byte* scene) {
        if (scene == null) { return; }
        byte* pm = *(byte**)(scene + SCENE_POSTPROCESS);
        if (pm == null) { return; }
        var sb = new StringBuilder();
        foreach (int off in PP_TARGETS) {
            byte* t = *(byte**)(pm + off);
            if (t == null) { sb.Append($" +{off:X}=null"); continue; }
            byte* tex = *(t + 4) == 0 ? *(byte**)t : null;
            if (tex == null) { sb.Append($" +{off:X}=?"); continue; }
            sb.Append($" +{off:X}={*(int*)(tex + 0x1C)}x{*(int*)(tex + 0x20)}");
        }
        string s = sb.ToString();
        if (s == _pp_sizes) { return; }
        _pp_sizes = s;
        _logger.Info($"post-process targets:{s}");
    }

    private static byte* app_ptr() => *(byte**)FhUtil.ptr_at<nint>(OFF_G_APPLICATION);
    private static byte* settings_ptr() => *(byte**)FhUtil.ptr_at<nint>(OFF_G_SETTINGS);

    /// <summary>graphicIsVideoPlaying 0x00641cf0 without its "not created yet" print, or g_MoviePictureOn.</summary>
    private static bool movie_playing() {
        byte* fmv = *(byte**)FhUtil.ptr_at<nint>(OFF_G_FMV_MANAGER);
        return (fmv != null && *(fmv + FMV_PLAYING) != 0) || *FhUtil.ptr_at<int>(OFF_G_MOVIE_PIC_ON) != 0;
    }

    /// <summary>graphicGetAbmap 0x00641060: the grid object exists and its state is below 2.</summary>
    private static bool sphere_grid_up() {
        byte* ab = *(byte**)FhUtil.ptr_at<nint>(OFF_G_ABMAP);
        return ab != null && *(int*)(ab + ABMAP_STATE) < 2;
    }

    // ---- render thread: optional ImGui line ----

    public override void render_imgui() {
        // dependency-only: nothing on screen, not even the readout (the log line still records every change)
        if (!_cfg.ReadoutImgui || _cfg.Mode == WiderscreenMode.DependencyOnly) { return; }
        string line = _readout;
        if (line.Length == 0) { return; }
        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        Vector2 size = ImGui.CalcTextSize(line);
        Vector2 disp = ImGui.GetIO().DisplaySize;
        var pos = new Vector2(8, disp.Y - size.Y - 8);
        dl.AddRectFilled(pos - new Vector2(4, 2), pos + size + new Vector2(4, 2), 0xA0000000);
        dl.AddText(pos, 0xFFFFFFFF, line);
    }
}
