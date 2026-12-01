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
// - Wide 3D (fix group "wide3d", step 3), under the policy (Policy.Pure.cs) and only while it says wide:
//     PhyreScene_setResolutionScale 0x00652910 (hook, replaces it while wide): the scene target is the window (or the
//       custom-aspect box) instead of the largest 16:9 box; the output aspect slot f32 0x00c34154 (its only reader is
//       PostProcessManager_setNon16By9Viewport 0x00698750) is set to the target's aspect, so the final copy fills
//       the window instead of pillarboxing.
//     PhyreScene_setCameraAspectRatio 0x0066cbe0 (hook, chains, then corrects): in a 3D scene the main camera (+0xdc)
//       and the minimap camera (+0x654) get a * 3/4 * target aspect instead of a * 3/4 * 16/9 (Hor+: the vertical
//       field of view is untouched). Split-screen (+0x10d8c == 1) is left alone.
//     IggyMenuManager_setViewportRect 0x00a26bd0 (hook): while the copy fills the window, the Iggy menus still get
//       the stock centred 16:9 rectangle (the same maths the game uses for a pillarbox).
//     Re-fit on every applied policy change from the game thread (PreUpdate, inside Sg_MainLoop): syncRender
//       0x005bc3f0 then graphicResize 0x00642cd0 (PhyreScene_resize: target, post-process targets, effects), the
//       order PApplication_frame uses for its own resize; then the camera is set again with the last frustum aspect.
//     The UI cameras stay at 16:9 (step 4), so the 2D UI is stretched in wide scenes for now.
// - State readout: every game update reads the window, back buffer and scene-target sizes and the policy inputs,
//   publishes an immutable WiderscreenState when anything changed, logs one line, and raises the API events.
// - Census open question 7: a call counter on FUN_00644850 (graphicUiElementRemap setter, no static callers).
//
// In dependency-only mode (and for wide 3D, with fix.wide3d off) the hooks only chain: nothing is changed. Every address: ff33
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
        public readonly FhSettingToggle      fix_wide3d     = new("fix.wide3d", true);
        public readonly FhSettingToggle      readout_imgui  = new("readout.imgui", false);

        protected override IEnumerable<FhSetting> get() =>
            [mode, render_width, render_height, aspect, aspect_w, aspect_h, anchor, fix_resolution, fix_wide3d, readout_imgui];

        public WsConfig read() => WsConfig.From(mode.get(), render_width.get(), render_height.get(), aspect.get(),
                                                aspect_w.get(), aspect_h.get(), anchor.get(),
                                                fix_resolution.get(), readout_imgui.get(), fix_wide3d.get());
    }

    // ---- game addresses (offsets = VA - 0x400000) ----
    private const nint OFF_CREATE_WINDOW     = 0x226CB0; // 0x00626cb0 thiscall(window, title suffix) ret 4 -> 0 / <0
    private const nint OFF_APPLY_SCREEN_MODE = 0x22BF00; // 0x0062bf00 cdecl()
    private const nint OFF_SET_DISPLAY_MODE  = 0x18DF00; // 0x0058df00 thiscall(renderer, w, h) ret 8 -> 0 / 0x13
    private const nint OFF_UI_ELEMENT_REMAP  = 0x244850; // 0x00644850 cdecl, 9 dwords (census U7, open question 7)
    private const nint OFF_SET_RES_SCALE     = 0x252910; // 0x00652910 thiscall(scene), no stack args
    private const nint OFF_SET_CAM_ASPECT    = 0x26CBE0; // 0x0066cbe0 thiscall(scene, f32 a) ret 4
    private const nint OFF_IGGY_VIEWPORT     = 0x626BD0; // 0x00a26bd0 thiscall(iggy, x, y, w, h, full_w, full_h) ret 0x18
    private const nint OFF_SYNC_RENDER       = 0x1BC3F0; // 0x005bc3f0 cdecl(): PRenderThread sync (ecx unused)
    private const nint OFF_GRAPHIC_RESIZE    = 0x242CD0; // 0x00642cd0 cdecl(): PhyreScene_resize on g_PhyreScene
    private const nint OFF_OUTPUT_ASPECT     = 0x834154; // 0x00c34154 f32 output aspect (.data), only reader 0x006987c0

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
    private const int SCENE_CAMERA_MAIN = 0xDC, SCENE_CAMERA_MINIMAP = 0x654;  // PCameraPerspective*
    private const int SCENE_SPLIT_SCREEN = 0x10D8C;                        // == 1: split-screen cameras
    private const int SCENE_CLUSTERS_3D = 0x10D8, SCENE_CLUSTERS_2D = 0x112C;  // loaded map cluster counts
    private const int CAMERA_ASPECT = 0x150;                               // f32; vtable slot 1 rebuilds the projection
    private const int FMV_PLAYING = 0x6D0;                                 // graphicIsVideoPlaying's byte
    private const int ABMAP_STATE = 0x4;                                   // graphicGetAbmap: up while < 2
    // PostProcessManager_resizeTargets 0x00697f20: the ten targets it resizes to the scene-target size
    private static readonly int[] PP_TARGETS = [0x8C, 0x90, 0x94, 0x98, 0x9C, 0xA4, 0xA8, 0x122C0, 0x1232C, 0x12330];

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int CreateWindowFn(nint window, nint suffix);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void ApplyScreenModeFn();
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int SetDisplayModeFn(nint renderer, int w, int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void UiElementRemapFn(uint a1, uint a2, uint a3, uint a4, uint a5, uint a6, uint a7, uint a8, uint a9);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void SetResScaleFn(nint scene);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void SetCamAspectFn(nint scene, float a);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    private delegate void IggyViewportFn(nint iggy, int x, int y, int w, int h, int full_w, int full_h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void VoidFn();

    /// <summary>Game updates a "no map loaded" pillarbox waits for the next map (PolicyDebouncer): 10 s at 30 fps. A
    ///     2D room ends the wait as soon as its clusters arrive; the cap only matters when no map follows.</summary>
    private const int MAP_TRANSIT_HOLD_FRAMES = 300;

    private static FhCallHandle<T> at<T>(nint off) where T : Delegate => new(new FhCallLocation("FFX.exe", off));

    // ---- state ----
    private readonly WiderscreenSettings? _settings;
    private readonly string? _settings_error;
    private volatile WsConfig _cfg = WsConfig.Default;     // game thread writes (init, then per update); render thread reads
    private WsConfig _start_cfg = WsConfig.Default;        // the config the window was created with
    private SizeI _override = SizeI.Zero;                  // the size createWindow applied; zero = none
    private volatile WiderscreenState _state = WiderscreenState.Initial;
    private volatile string _readout = "";
    private long _seq;
    private bool _update_failed;
    private long _remap_calls;
    private string _pp_sizes = "";
    // wide 3D (game thread only, except _wide which the hooks read; all hooks run on the game thread)
    private bool _wide3d_hooks;                            // the three wide-3D hooks are installed
    private volatile bool _wide;                           // the applied policy is wide: hooks widen
    private volatile bool _slot_written;                   // 0x00c34154 holds our value, not 16/9
    private float _last_frustum_aspect = float.NaN;        // the last a passed to setCameraAspectRatio
    private readonly PolicyDebouncer _debounce = new(MAP_TRANSIT_HOLD_FRAMES);
    private long _refits;
    private SizeI _camera_target = SizeI.Zero;             // the scene target the cameras were last widened for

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
                     $"fix.resolution {_cfg.FixResolution}, fix.wide3d {_cfg.FixWide3D}" + (_settings_error != null ? $"; settings unavailable: {_settings_error}" : ""));

        bool ok = at<CreateWindowFn>(OFF_CREATE_WINDOW).hook(this, h_create_window)
               && at<ApplyScreenModeFn>(OFF_APPLY_SCREEN_MODE).hook(this, h_apply_screen_mode)
               && at<SetDisplayModeFn>(OFF_SET_DISPLAY_MODE).hook(this, h_set_display_mode);
        if (!ok) { _logger.Error("could not hook the resolution functions; the resolution override is off"); }
        if (!at<UiElementRemapFn>(OFF_UI_ELEMENT_REMAP).hook(this, h_ui_element_remap)) {
            _logger.Warning("could not hook FUN_00644850 (call counter only)");
        }
        _wide3d_hooks = at<SetResScaleFn>(OFF_SET_RES_SCALE).hook(this, h_set_resolution_scale)
                     && at<SetCamAspectFn>(OFF_SET_CAM_ASPECT).hook(this, h_set_camera_aspect)
                     && at<IggyViewportFn>(OFF_IGGY_VIEWPORT).hook(this, h_iggy_viewport);
        if (!_wide3d_hooks) { _logger.Error("could not hook the wide-3D functions; every scene stays 16:9"); }
        FhApi.Events.Common.GameLoop.PreUpdate.subscribe(_ => on_update());
        return ok;
    }

    // ---- hooks ----

    /// <summary>Whether the override is in force now: the window was created with one and the config still allows it.
    ///     A mode or fix.resolution change takes effect at the next start, like a size change.</summary>
    private bool override_active => !_override.IsEmpty;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_create_window(nint window, nint suffix) {
        try {
            byte* app = app_ptr();
            if (app != null) {
                var game = new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT));
                ResolutionPlan plan = ResolutionPlan.For(_start_cfg, game);
                if (plan.Apply) {
                    *(int*)(app + APP_WIDTH) = plan.Size.W;
                    *(int*)(app + APP_HEIGHT) = plan.Size.H;
                    _override = plan.Size;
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

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_ui_element_remap(uint a1, uint a2, uint a3, uint a4, uint a5, uint a6, uint a7, uint a8, uint a9) {
        long n = Interlocked.Increment(ref _remap_calls);
        if (n == 1 || n == 10 || n == 100 || n == 1000 || n % 100000 == 0) {
            _logger.Info($"census Q7: FUN_00644850 called ({n} so far); args {a1:X8} {a2:X8} {a3:X8} {a4:X8} " +
                         $"{BitConverter.UInt32BitsToSingle(a5)} {BitConverter.UInt32BitsToSingle(a6)} " +
                         $"{BitConverter.UInt32BitsToSingle(a7)} {BitConverter.UInt32BitsToSingle(a8)} {a9:X8}");
        }
        at<UiElementRemapFn>(OFF_UI_ELEMENT_REMAP).chain_from(h_ui_element_remap).fnptr!(a1, a2, a3, a4, a5, a6, a7, a8, a9);
    }

    // ---- wide 3D hooks ----

    /// <summary>PhyreScene_setResolutionScale: the game's own 16:9 fit runs first (so other mods' hooks on it still
    ///     run); while wide, its result is then replaced by the window (or the custom-aspect box) and the output aspect
    ///     slot follows it; otherwise the slot goes back to 16/9.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_set_resolution_scale(nint scene) {
        at<SetResScaleFn>(OFF_SET_RES_SCALE).chain_from(h_set_resolution_scale).fnptr!(scene);
        if (_wide && scene != 0) {
            try {
                byte* app = app_ptr();
                SizeI target = app == null ? SizeI.Zero
                    : Wide3DMath.WideTarget(_cfg, new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT)));
                if (!target.IsEmpty) {
                    *(int*)((byte*)scene + SCENE_TARGET_W) = target.W;
                    *(int*)((byte*)scene + SCENE_TARGET_H) = target.H;
                    set_output_aspect(Wide3DMath.Ratio(target));
                    return;
                }
            }
            catch (Exception e) { _logger.Error($"set_resolution_scale: {e.Message}"); }
        }
        restore_output_aspect();
    }

    /// <summary>PhyreScene_setCameraAspectRatio: the game's own work first, then, while wide in a 3D scene, the main
    ///     and minimap cameras get the target's aspect in place of 16:9.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_set_camera_aspect(nint scene, float a) {
        _last_frustum_aspect = a;
        at<SetCamAspectFn>(OFF_SET_CAM_ASPECT).chain_from(h_set_camera_aspect).fnptr!(scene, a);
        if (!_wide || scene == 0) { return; }
        try { widen_cameras((byte*)scene, a); }
        catch (Exception e) { _logger.Error($"set_camera_aspect: {e.Message}"); }
    }

    private void widen_cameras(byte* scene, float a) {
        var target = new SizeI(*(int*)(scene + SCENE_TARGET_W), *(int*)(scene + SCENE_TARGET_H));
        _camera_target = target;                            // seen, widened or not: no re-apply loop in on_update
        if (*FhUtil.ptr_at<byte>(OFF_G_SCENE_3D) == 0 || *(int*)(scene + SCENE_SPLIT_SCREEN) == 1) { return; }
        if (!Coordinates.WiderThan16x9(target)) { return; }
        float aspect = Wide3DMath.CameraAspect(a, Wide3DMath.Ratio(target));
        // The minimap camera draws into a viewport the size of the whole target (scissored to the minimap box), so
        // its content keeps its shape only with the target's aspect too (uiwide, aspect note 8.2; census C5 revised).
        set_camera_aspect(*(byte**)(scene + SCENE_CAMERA_MAIN), aspect);
        set_camera_aspect(*(byte**)(scene + SCENE_CAMERA_MINIMAP), aspect);
    }

    /// <summary>Sets the cameras again through the game's own function (and so through the hook above) with the last
    ///     frustum aspect the game used.</summary>
    private void reapply_camera(byte* scene) {
        if (scene == null || float.IsNaN(_last_frustum_aspect)) { return; }
        at<SetCamAspectFn>(OFF_SET_CAM_ASPECT).fnptr!((nint)scene, _last_frustum_aspect);
    }

    private static void set_camera_aspect(byte* camera, float aspect) {
        if (camera == null) { return; }
        *(float*)(camera + CAMERA_ASPECT) = aspect;
        nint update = (*(nint**)camera)[1];                 // PCameraPerspective_updateProjection 0x00456d10
        ((delegate* unmanaged[Thiscall]<byte*, void>)update)(camera);
    }

    /// <summary>IggyMenuManager_setViewportRect: while the output copy fills the window, the menus keep the stock
    ///     centred 16:9 rectangle.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_iggy_viewport(nint iggy, int x, int y, int w, int h, int full_w, int full_h) {
        if (_slot_written) {
            RectI r = Wide3DMath.StockOutputRect(new SizeI(full_w, full_h));
            if (!r.Size.IsEmpty) { x = r.X; y = r.Y; w = r.W; h = r.H; }
        }
        at<IggyViewportFn>(OFF_IGGY_VIEWPORT).chain_from(h_iggy_viewport).fnptr!(iggy, x, y, w, h, full_w, full_h);
    }

    private void set_output_aspect(float aspect) {
        *FhUtil.ptr_at<float>(OFF_OUTPUT_ASPECT) = aspect;
        _slot_written = aspect != Wide3DMath.SIXTEEN_BY_NINE_F32;
    }

    private void restore_output_aspect() {
        if (!_slot_written) { return; }
        *FhUtil.ptr_at<float>(OFF_OUTPUT_ASPECT) = Wide3DMath.SIXTEEN_BY_NINE_F32;
        _slot_written = false;
    }

    /// <summary>Applies a policy change now, on the game thread: the render thread is synced, the scene re-fitted
    ///     (graphicResize: target, post-process and effect targets) and the cameras set again.</summary>
    private void refit(byte* scene, PolicyDecision applied) {
        _wide = applied.Kind == PolicyKind.Wide;
        if (scene == null || *(byte**)(scene + SCENE_POSTPROCESS) == null) {
            if (!_wide) { restore_output_aspect(); }
            return;                                         // no scene yet: setResolutionScale applies it at init
        }
        at<VoidFn>(OFF_SYNC_RENDER).fnptr!();
        at<VoidFn>(OFF_GRAPHIC_RESIZE).fnptr!();
        reapply_camera(scene);
        _refits++;
        _logger.Info($"re-fit #{_refits}: {WsState.Name(applied.Kind)} ({WsState.Name(applied.Reason)}), scene target " +
                     $"{*(int*)(scene + SCENE_TARGET_W)}x{*(int*)(scene + SCENE_TARGET_H)}, output aspect " +
                     $"{*FhUtil.ptr_at<float>(OFF_OUTPUT_ASPECT):0.######}");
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
            byte* rnd = FhUtil.ptr_at<byte>(OFF_G_RENDERER);
            var render = new SizeI(*(int*)(rnd + RENDERER_BB_W), *(int*)(rnd + RENDERER_BB_H));
            byte* scene = *(byte**)FhUtil.ptr_at<nint>(OFF_G_SCENE);
            SizeI target = scene == null ? SizeI.Zero : new SizeI(*(int*)(scene + SCENE_TARGET_W), *(int*)(scene + SCENE_TARGET_H));
            var inp = new PolicyInputs(
                scene == null ? SceneKind.Unknown : (*FhUtil.ptr_at<byte>(OFF_G_SCENE_3D) != 0 ? SceneKind.Scene3D : SceneKind.PreRendered),
                movie_playing(),
                sphere_grid_up(),
                *(app + APP_LOADING) != 0,
                scene != null && (*(int*)(scene + SCENE_CLUSTERS_3D) != 0 || *(int*)(scene + SCENE_CLUSTERS_2D) != 0));
            PolicyDecision desired = PolicyDecision.Decide(cfg, render, inp, _wide3d_hooks);
            if (_debounce.Step(desired, inp)) {
                refit(scene, _debounce.Applied);
                target = scene == null ? SizeI.Zero : new SizeI(*(int*)(scene + SCENE_TARGET_W), *(int*)(scene + SCENE_TARGET_H));
            } else if (_wide && target != _camera_target && !target.IsEmpty && inp.Scene == SceneKind.Scene3D) {
                // the game re-fitted by itself (a window resize: WM_SIZE -> FFXApplication_resize -> graphicResize ->
                // the hook above): the cameras still have the old aspect until the game next sets them
                reapply_camera(scene);
            }
            WiderscreenState old = _state;
            WiderscreenState next = WsState.Build(old.Sequence, cfg, window, render, target, inp, _debounce.Applied,
                                                  override_active ? ResolutionSource.Override : ResolutionSource.Game);
            if (WsState.SameContent(old, next)) { return; }
            next = next with { Sequence = ++_seq };
            _state = next;
            var change = new StateChange(old, next);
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
                     $"fix.resolution {cfg.FixResolution}, fix.wide3d {cfg.FixWide3D}, readout.imgui {cfg.ReadoutImgui}");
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
        long q7 = Interlocked.Read(ref _remap_calls);
        if (q7 > 0) { line += $" | Q7 calls {q7}"; }
        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        Vector2 size = ImGui.CalcTextSize(line);
        Vector2 disp = ImGui.GetIO().DisplaySize;
        var pos = new Vector2(8, disp.Y - size.Y - 8);
        dl.AddRectFilled(pos - new Vector2(4, 2), pos + size + new Vector2(4, 2), 0xA0000000);
        dl.AddText(pos, 0xFFFFFFFF, line);
    }
}
