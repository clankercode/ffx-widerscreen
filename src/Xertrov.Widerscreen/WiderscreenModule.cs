// xertrov.widerscreen: the game side of the step-2 skeleton.
//
// - Settings through Fahrenheit's provider (WiderscreenSettings below).
// - Resolution override (fix group "resolution"): the game starts at render.width x render.height instead of its
//   Resolution setting. Three hooks, all chaining to the original:
//     PWindowWin32Base_createWindow 0x00626cb0: before the window exists, the window description (application
//       +0x26c/+0x270) gets the override or non-windowed monitor size; the window, its client rect and from it the D3D11 swap chain
//       (PRendererD3D11_initWindow 0x00595750 -> createDeviceAndSwapChain 0x00595800) and the scene and post-process
//       targets (PhyreScene_initPostProcess 0x006656e0 -> setResolutionScale 0x00652910) follow.
//     PWindowWin32Base_applyScreenMode 0x0062bf00 (Video page, screen-mode change): it sizes the window from the
//       game's Resolution setting (g_Settings +4/+6); substitute the return size, override or monitor size for
//       this call only, skipping the monitor tier for a pending Video Resolution pick. GameSetting.ini is untouched.
//     Renderer_SetDisplayMode 0x0058df00 (Video page, resolution change): its w, h become the override.
//   No DXGI hook: widerscreen does not touch IDXGISwapChain::ResizeBuffers or Present, so the Fahrenheit runtime's
//   own hooks there (loaded last since 1.0.0) are unaffected.
// - Wide 3D (fix group "wide3d", step 3), under the policy (Policy.Pure.cs) and only while it says wide:
//     PhyreScene_setResolutionScale 0x00652910 (hook, always chains; while wide it then overwrites the result): the
//       scene target is the window (or the custom-aspect box) instead of the largest 16:9 box; the output aspect
//       slot f32 0x00c34154 (its only reader is PostProcessManager_setNon16By9Viewport 0x00698750) is set to the
//       target's aspect, so the final copy fills the window instead of pillarboxing.
//     PhyreScene_setCameraAspectRatio 0x0066cbe0 (hook, chains, then corrects): in a 3D scene the main camera (+0xdc)
//       gets a * 3/4 * target aspect instead of a * 3/4 * 16/9 (Hor+: the vertical field of view is untouched). The
//       minimap camera (+0x654) keeps the stock 16/9 value (step 3 review M4) unless the step 4 UI fix is active:
//       then it gets the target aspect too, with a clip translation that puts its content over the centred panel
//       (WiderscreenModule.Ui.cs). Split-screen (+0x10d8c == 1) is left alone.
//     IggyMenuManager_setViewportRect 0x00a26bd0 (hook): while the copy fills the window, the Iggy menus still get
//       the stock centred 16:9 rectangle (the same maths the game uses for a pillarbox).
//     Re-fit on every applied policy change, and while wide on a change of the wanted target (render.aspect or the
//       custom aspect changed live: WideRefit), from the game thread (PreUpdate, inside Sg_MainLoop): syncRender
//       0x005bc3f0 then graphicResize 0x00642cd0 (PhyreScene_resize: target, post-process targets, effects), the
//       order PApplication_frame uses for its own resize; then the camera is set again with the last frustum aspect.
// - Unstretched UI (fix group "ui", step 4): WiderscreenModule.Ui.cs.
// - UI anchoring, ui.spread and the layout layer (step 5, part of fix group "ui"): WiderscreenModule.Anchor.cs.
// - Resizable window (fix group "resize", step 5c), WiderscreenModule.Resize.cs, full mode only: after createWindow
//     and after applyScreenMode the game's owned windowed window gets WS_THICKFRAME | WS_MAXIMIZEBOX (never a
//     hosted, supplied, borderless or fullscreen window) and a 640x360 minimum client size (WM_GETMINMAXINFO, 8192
//     at most). The game's WndProc stages each WM_SIZE and PApplication_frame 0x00627940 commits the latest one
//     before animate: submit, syncRender, FFXApplication_resize 0x0042f9a0, then the cameras and UI. So the render
//     size follows at the next frame after each resize message, not live during a held drag. A dragged size lasts
//     for the session (a screen-mode change returns to it); a Video-page Resolution pick (Renderer_SetDisplayMode)
//     replaces it and lets the game's own resize path run. An error in the resize path stops resizing for the
//     session with one log line, and the game's own resize takes over. fix.resize (default on) applies at the next
//     start.
// - State readout: every game update reads the window, back buffer and scene-target sizes and the policy inputs,
//   publishes an immutable WiderscreenState when anything changed, logs one line, and raises the API events.
// - Hook check (review M1): Fahrenheit only queues hooks at init and installs them after every module's init
//   (FhEnvironment.boot -> chain_finalize, whose result nobody sees), so a MinHook failure there is invisible to
//   hook()'s return value. The first game update therefore asks each hook's chain whether it was installed
//   (chain_from(hook).fnptr is null for a hook that never was) and whether createWindow ran, and logs an error that
//   names the hook when the override needed it.
//
// - Video-page guard (fix group "videopage", crash409): FFEscMenu_initializeVideoSettingPage 0x006fcca0 (hook, always
//   chains). The game's own bug: when its Resolution setting is not one of the display's modes (any size the Video
//   page does not list, which is what this mod is for), FFEscMenu_buildResolutionList leaves the selected index
//   (menu +0xd8) at -1, and the page then sprintf's "%dx%d" of list[-1] (heap junk) into a 12-byte stack buffer;
//   long junk overruns the /GS cookie and the game exits with 0xC0000409 (STATUS_STACK_BUFFER_OVERRUN) as the title
//   loads. Before the original runs, an out-of-range index is set to the listed mode nearest the Resolution
//   (VideoPage.Pure.cs). Only the page's initial selection changes: g_Settings, GameSetting.ini and the render size
//   are untouched, and FFEscMenu_applyVideoSettings 0x006ff290 changes the resolution only when the player picks a
//   different entry. So picking the substituted size that the page shows applies nothing (chosen == +0xd8); to switch
//   to it, pick another size first. The page tests only +0xdc != 0, never the count, and the list is allocated even
//   for 0 modes: with no mode safe to format (none, or an entry too long for the game's buffers), the page gets a
//   one-entry stand-in list (the game's Resolution) for the call, and the game's list and count are put back after.
//   This is a crash guard, not a look change, so it runs in every mode including dependency-only; fix.videopage
//   (default on) turns it off and applies at the next start: the page is built once, when FFEscMenu_ctor 0x0068dfd0
//   runs at the title (the other rebuild, 0x0068f3c0, has no caller in FFX.exe). ff33
//   research/ffx/2026-12-02-widerscreen-crash409.md.
//
// In dependency-only mode (and for wide 3D, with fix.wide3d off) the hooks only chain: nothing is changed (except the
// Video-page crash guard above, which runs in every mode). Every address: ff33
// research/ffx/2026-12-02-widerscreen-step2.md (FFX.exe build 25501027, verified in Ghidra).

using System.Numerics;
using Hexa.NET.ImGui;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

[FhLoad(FhGameId.FFX | FhGameId.FFX2 | FhGameId.FFX2LM)]
public sealed unsafe partial class WiderscreenModule : FhModule, IWiderscreen {

    // ---- settings ----
    private sealed class WiderscreenSettings : FhSettingProvider<WiderscreenModule> {
        // Fahrenheit 1.1.0: a choice is stored as the enum member's name (SNAKE_CASE), a number as a double. Numbers are clamped to
        // min..max when set or loaded; WsConfig.From still normalises (0 or a minimum size, NaN).
        public readonly FhSettingEnumChoice<WiderscreenMode> mode = new("mode", WiderscreenMode.Full);
        // the menu has arrows only, so a step of 1 could never reach a real size; 40 divides 1920/2560/3440/3840 and 1080/1440/2160.
        // Any other size goes in the config file (README, "Exact render size"); a loaded value is not rounded to the step.
        public readonly FhSettingNumber render_width  = new("render.width", 0, 0, WsConfig.SIZE_MAX, 40, integers_only: true);
        public readonly FhSettingNumber render_height = new("render.height", 0, 0, WsConfig.SIZE_MAX, 40, integers_only: true);
        public readonly FhSettingEnumChoice<AspectSetting> aspect = new("render.aspect", AspectSetting.Window);
        public readonly FhSettingNumber aspect_w      = new("render.aspect_w", 21, WsConfig.ASPECT_PART_MIN, WsConfig.ASPECT_PART_MAX, 1, integers_only: true);
        public readonly FhSettingNumber aspect_h      = new("render.aspect_h", 9, WsConfig.ASPECT_PART_MIN, WsConfig.ASPECT_PART_MAX, 1, integers_only: true);
        public readonly FhSettingEnumChoice<UiAnchorMode> anchor = new("ui.anchor", UiAnchorMode.Edges);
        public readonly FhSettingToggle      spread_auto   = new("ui.spread.auto", true);
        public readonly FhSettingNumber spread_21x9 = new("ui.spread.21x9", 0.75, 0, 1, 0.05, precision: 2);
        public readonly FhSettingNumber spread_32x9 = new("ui.spread.32x9", 0.5, 0, 1, 0.05, precision: 2);
        public readonly FhSettingNumber spread      = new("ui.spread", 1, 0, 1, 0.05, precision: 2);
        public readonly FhSettingToggle      fix_resolution = new("fix.resolution", true);
        public readonly FhSettingToggle      fix_wide3d     = new("fix.wide3d", true);
        public readonly FhSettingToggle      fix_ui         = new("fix.ui", true);
        public readonly FhSettingToggle      fix_fills      = new("fix.fills", true);
        public readonly FhSettingToggle      fix_videopage  = new("fix.videopage", true);
        public readonly FhSettingToggle      readout_imgui  = new("readout.imgui", false);
        public readonly FhSettingNumber dev_hook_timing = new("dev.hook_timing", 0, 0, 2, 1, integers_only: true);
        public readonly FhSettingNumber dev_probe_movie_dy = new("dev.probe.movie_text_dy", 0, -540, 540, 10);
        // the menu background's look (dev, applies live): blur step in texels, and a transform over the fill scaling
        public readonly FhSettingNumber menubg_blur    = new("fills.menubg.blur", MenuBg.DEFAULT_BLUR, 0, MenuBg.MAX_BLUR, 1);
        public readonly FhSettingNumber menubg_scale_x = new("fills.menubg.scale_x", 1, 0.25, 4, 0.05, precision: 2);
        public readonly FhSettingNumber menubg_scale_y = new("fills.menubg.scale_y", 1, 0.25, 4, 0.05, precision: 2);
        public readonly FhSettingNumber menubg_rotate  = new("fills.menubg.rotate", 0, -180, 180, 1);
        public readonly FhSettingNumber menubg_offset_x = new("fills.menubg.offset_x", 0, -1920, 1920, 10);
        public readonly FhSettingNumber menubg_offset_y = new("fills.menubg.offset_y", 0, -1080, 1080, 10);

        public readonly FhSettingNumber dev_spread_sweep = new("dev.spread_sweep", 0, 0, 60, 1);

        public readonly FhSettingToggle fix_resize_remember = new("fix.resize.remember", true);

        public readonly FhSettingToggle fix_altenter = new("fix.altenter", true);
        public readonly FhSettingEnumChoice<LogMode> log_mode = new("log.mode", LogMode.Quiet);
        public readonly FhSettingNumber dev_aspect_sweep = new("dev.aspect_sweep", 0, 0, 60, 1);
        public readonly FhSettingToggle dev_ui_extents = new("dev.ui_extents", false);
        public readonly FhSettingNumber dev_spread_curve = new("dev.spread_curve", 0, 0, 2, 1, integers_only: true);

        public MenuBgLook menubg() => new(double.IsFinite(menubg_blur.get()) ? Math.Clamp((float)menubg_blur.get(), 0f, MenuBg.MAX_BLUR) : MenuBg.DEFAULT_BLUR,
            new MenuBgTransform((float)menubg_scale_x.get(), (float)menubg_scale_y.get(), (float)menubg_rotate.get(),
                                (float)menubg_offset_x.get(), (float)menubg_offset_y.get()).Sane());

        public readonly FhSettingToggle      fix_resize     = new("fix.resize", true);

        protected override IEnumerable<FhSetting> get() =>
            [mode, render_width, render_height, aspect, aspect_w, aspect_h, anchor, spread_auto, spread_21x9, spread_32x9, spread, dev_hook_timing, dev_probe_movie_dy, fix_resolution,
             fix_wide3d, fix_ui, fix_fills, fix_videopage, fix_resize, readout_imgui, log_mode, menubg_blur, menubg_scale_x, menubg_scale_y,
             menubg_rotate, menubg_offset_x, menubg_offset_y, dev_spread_sweep, fix_resize_remember, fix_altenter, dev_aspect_sweep, dev_spread_curve, dev_ui_extents];

        public WsConfig read() => WsConfig.From((int)mode.get(), (int)render_width.get(), (int)render_height.get(), (int)aspect.get(),
                                                (int)aspect_w.get(), (int)aspect_h.get(), (int)anchor.get(),
                                                fix_resolution.get(), readout_imgui.get(), fix_wide3d.get(),
                                                fix_ui.get(), fix_fills.get(), fix_videopage.get(), (float)spread.get(),
                                                spread_auto.get(), (float)spread_21x9.get(), (float)spread_32x9.get()) with {
            FixResize = fix_resize.get(), RememberResize = fix_resize_remember.get(), LogVerbose = log_mode.get() == LogMode.Verbose,
            UiSpreadSweepSeconds = (float)dev_spread_sweep.get(), AspectSweepSeconds = (float)dev_aspect_sweep.get(),
            UiSpreadCurve = (int)dev_spread_curve.get() };
    }

    // ---- game addresses (offsets = VA - 0x400000) ----
    private const nint OFF_CREATE_WINDOW     = 0x226CB0; // 0x00626cb0 thiscall(window, title suffix) ret 4 -> 0 / <0
    private const nint OFF_APPLY_SCREEN_MODE = 0x22BF00; // 0x0062bf00 cdecl()
    private const nint OFF_SET_DISPLAY_MODE  = 0x18DF00; // 0x0058df00 thiscall(renderer, w, h) ret 8 -> 0 / 0x13
    private const nint OFF_SET_RES_SCALE     = 0x252910; // 0x00652910 thiscall(scene), no stack args
    // 0x0066cda0 thiscall(scene, f32 radians), ret 4; caller and camera +0x154 verified in Ghidra (25501027).
    private const nint OFF_MAGIC_LOAD = 0x5DA430; // 0x009da430 cdecl(): int status
    private const nint OFF_GET_CAM_FOV = 0x239570; // 0x00639570 cdecl(): float in ST(0)
    private const nint OFF_SET_CAM_FOV = 0x26CDA0;
    private const nint OFF_SET_CAM_ASPECT    = 0x26CBE0; // 0x0066cbe0 thiscall(scene, f32 a) ret 4
    private const nint OFF_IGGY_VIEWPORT     = 0x626BD0; // 0x00a26bd0 thiscall(iggy, x, y, w, h, full_w, full_h) ret 0x18
    private const nint OFF_SYNC_RENDER       = 0x1BC3F0; // 0x005bc3f0 cdecl(): PRenderThread sync (ecx unused)
    private const nint OFF_GRAPHIC_RESIZE    = 0x242CD0; // 0x00642cd0 cdecl(): PhyreScene_resize on g_PhyreScene
    private const nint OFF_OUTPUT_ASPECT     = 0x834154; // 0x00c34154 f32 output aspect (.data), only reader 0x006987c0
    private const nint OFF_VIDEO_PAGE_INIT   = 0x2FCCA0; // 0x006fcca0 FFEscMenu_initializeVideoSettingPage thiscall(menu)

    private const nint OFF_G_APPLICATION  = 0x8C9CD8;  // 0x00cc9cd8 g_PhyreApplication (pointer)
    private const nint OFF_G_SETTINGS     = 0x1EFB504; // 0x022fb504 g_Settings (pointer)
    private const nint OFF_G_SCENE        = 0x8CB9D8;  // 0x00ccb9d8 g_PhyreScene (pointer)
    private const nint OFF_G_SCENE_3D     = 0x8CB9C0;  // 0x00ccb9c0 g_PhyreScene3D (byte)
    private const nint OFF_G_RENDERER     = 0x894F00;  // 0x00c94f00 the D3D11 render interface (object)
    private const nint OFF_G_FMV_MANAGER  = 0x8DED3C;  // 0x00cded3c g_FMVPlayerManager (pointer)
    private const nint OFF_G_MOVIE_PIC_ON = 0xD2A00C;  // 0x0112a00c g_MoviePictureOn (dword)
    private const nint OFF_G_MOVIE_FADING = 0xF40824;  // 0x01340824 g_MovieFading (dword; 1 while the Tk menu loop runs: TkMenuMainLoop 0x008a9ca0)
    private const nint OFF_G_ABMAP        = 0x8CC838;  // 0x00ccc838 g_GraphicAbmap (pointer)

    private const int APP_WIDTH = 0x26C, APP_HEIGHT = 0x270, APP_FULLSCREEN = 0x298, APP_LOADING = 0x3A0;
    private const int SETTINGS_RES_H = 0x4, SETTINGS_RES_W = 0x6;          // shorts: Resolution = W << 16 | H
    private const int RENDERER_BB_W = 0x78, RENDERER_BB_H = 0x7C;          // swap-chain desc BufferDesc.Width/Height
    private const int SCENE_TARGET_W = 0x10DD0, SCENE_TARGET_H = 0x10DD4;  // setResolutionScale's result
    private const int SCENE_POSTPROCESS = 0x10CC;                          // PostProcessManager*
    private const int SCENE_CAMERA_MAIN = 0xDC, SCENE_CAMERA_MINIMAP = 0x654;  // PCameraPerspective*
    private const int SCENE_SPLIT_SCREEN = 0x10D8C;                        // == 1: split-screen cameras
    private const int SCENE_CLUSTERS_3D = 0x10D8, SCENE_CLUSTERS_2D = 0x112C;  // loaded map cluster counts
    private const int CAMERA_FOV_OR_HALF_HEIGHT = 0x154;
    private const int CAMERA_ASPECT = 0x150;                               // f32; vtable slot 1 rebuilds the projection
    private const int FMV_PLAYING = 0x6D0;                                 // graphicIsVideoPlaying's byte
    private const int ABMAP_STATE = 0x4;                                   // graphicGetAbmap: up while < 2
    // FFEscMenu Video page (FFEscMenu_buildResolutionList 0x006fedf0): modes are 0x1c-byte entries, w and h first
    private const int MENU_MODE_COUNT = 0xD4, MENU_MODE_SELECTED = 0xD8, MENU_MODE_LIST = 0xDC, MODE_ENTRY = 0x1C;
    // PostProcessManager_resizeTargets 0x00697f20: the ten targets it resizes to the scene-target size
    private static readonly int[] PP_TARGETS = [0x8C, 0x90, 0x94, 0x98, 0x9C, 0xA4, 0xA8, 0x122C0, 0x1232C, 0x12330];

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int CreateWindowFn(nint window, nint suffix);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void ApplyScreenModeFn();
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int SetDisplayModeFn(nint renderer, int w, int h);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void SetResScaleFn(nint scene);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void SetCamAspectFn(nint scene, float a);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    private delegate void IggyViewportFn(nint iggy, int x, int y, int w, int h, int full_w, int full_h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void VoidFn();
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void VideoPageInitFn(nint menu);

    /// <summary>Game updates a "no map loaded" pillarbox waits for the next map (PolicyDebouncer): 10 s at 30 fps. A
    ///     2D room ends the wait as soon as its clusters arrive; the cap only matters when no map follows.</summary>
    private const int MAP_TRANSIT_HOLD_FRAMES = 300;

    private static FhCallHandle<T> at<T>(nint off) where T : Delegate =>
        new(new FhCallLocation(is_ffx2 ? "FFX-2.exe" : "FFX.exe", off));

    // ---- state ----
    private readonly WiderscreenSettings? _settings;
    private readonly string? _settings_error;
    private volatile WsConfig _cfg = WsConfig.Default;     // game thread writes (init, then per update); render thread reads
    private WsConfig _start_cfg = WsConfig.Default;        // the config the window was created with
    private SizeI _override = SizeI.Zero;                  // the size createWindow applied; zero = none
    private SizeI _monitor_size;                           // selected by the non-windowed size tier
    private SizeI _requested = SizeI.Zero;                 // the size the config asks for (set by createWindow or the hook check)
    private volatile bool _create_window_ran;
    private bool _hooks_checked;
    private ResolutionSource _last_source = ResolutionSource.Game;
    private volatile WiderscreenState _state = WiderscreenState.Initial;
    private volatile string _readout = "";
    private string _logged_readout = "";
    private bool _update_failed;
    private string _pp_sizes = "";
    // wide 3D (game thread only, except expands_scene which the hooks read; all hooks run on the game thread)
    private bool _wide3d_hooks;                            // the scene framing hooks are installed
    private bool _videopage_hook;                          // the Video-page guard hook was queued
    private volatile PolicyKind _policy_kind;                // the kind currently applied by the hooks
    private bool expands_scene => Wide3DMath.Expands(_policy_kind);
    private volatile bool _slot_written;                   // 0x00c34154 holds our value, not 16/9
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MagicLoadFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float GetCamFovFn();
    private MagicLoadFn? _magic_load_next;
    private GetCamFovFn? _get_cam_fov_next;
    // step 6c: the other hooks' next links and the direct callees of the update path, resolved once on first use (a
    // chain never changes after init and a callee's entry never moves; see WiderscreenModule.Ui.cs)
    private SetResScaleFn? _set_res_scale_next;
    private SetCamAspectFn? _set_cam_aspect_next, _set_cam_aspect_entry, _set_cam_fov_entry;
    private IggyViewportFn? _iggy_viewport_next;
    private CreateWindowFn? _create_window_next;
    private ApplyScreenModeFn? _apply_screen_mode_next;
    private SetDisplayModeFn? _set_display_mode_next;
    private VideoPageInitFn? _video_page_init_next;
    private VoidFn? _sync_render, _graphic_resize;
    private int _magic_load_depth;
    private nint _last_fov_camera;
    private CameraFovSample _last_fov_sample;
    private nint _last_fov_scene;
    private float _last_fov_input;
    private float _last_frustum_aspect = float.NaN;        // the last a passed to setCameraAspectRatio
    private readonly PolicyDebouncer _debounce = new(MAP_TRANSIT_HOLD_FRAMES);
    private long _refits;
    private SizeI _camera_target = SizeI.Zero;             // the scene target the cameras were last widened for
    private SizeI _refit_want = SizeI.Zero;                // the wide target the last re-fit asked for (WideRefit)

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
        _logger.Info($"xertrov.widerscreen {mod_context.Manifest.Version} (API {ApiVersion.Text}, game {FhGlobal.game_id}): mode {WsState.Name(_cfg.Mode)}, " +
                     $"render {(_cfg.RenderWidth == 0 && _cfg.RenderHeight == 0 ? "game" : $"{_cfg.RenderWidth}x{_cfg.RenderHeight}")}, " +
                     $"aspect {WsState.Name(_cfg.Aspect)} ({_cfg.AspectW}:{_cfg.AspectH}), anchor {(_cfg.AnchorMode == UiAnchorMode.Edges ? "edges" : "centre16x9")}, spread {(_cfg.UiSpreadAuto ? $"auto ({_cfg.UiSpread21x9:0.##} at 64:27-43:18 .. {_cfg.UiSpread32x9:0.##} at 32:9)" : $"{_cfg.UiSpread:0.###}")}, " +
                     $"fix.resolution {_cfg.FixResolution}, fix.wide3d {_cfg.FixWide3D}, fix.ui {_cfg.FixUi}, fix.fills {_cfg.FixFills}, fix.videopage {_cfg.FixVideoPage}, fix.resize {_cfg.FixResize}, log {(_cfg.LogVerbose ? "verbose" : "quiet")}" + (_settings_error != null ? $"; settings unavailable: {_settings_error}" : ""));

        // hook() only queues here; a failed install shows up in check_hooks on the first update.
        bool ok = at<CreateWindowFn>(off_create_window).hook(this, h_create_window)
               && at<ApplyScreenModeFn>(off_apply_screen_mode).hook(this, h_apply_screen_mode)
               && at<SetDisplayModeFn>(off_set_display_mode).hook(this, h_set_display_mode);
        if (!ok) { _logger.Error("could not queue the resolution hooks (game executable not resolved?); the resolution override is off"); }
        // wide 3D: queued here too; check_hooks confirms the install on the first update (_wide3d_hooks)
        _wide3d_hooks = is_ffx2
            ? init_wide3d_x2()
            : at<SetResScaleFn>(off_set_res_scale).hook(this, h_set_resolution_scale)
              && at<SetCamAspectFn>(off_set_cam_aspect).hook(this, h_set_camera_aspect)
              && at<SetCamAspectFn>(off_set_cam_fov).hook(this, h_set_camera_fov)
              && at<MagicLoadFn>(off_magic_load).hook(this, h_magic_load)
              && at<GetCamFovFn>(off_get_cam_fov).hook(this, h_get_camera_fov)
              && at<IggyViewportFn>(off_iggy_viewport).hook(this, h_iggy_viewport);
        if (!_wide3d_hooks) { _logger.Error("could not queue the wide-3D hooks; every scene stays 16:9"); }
        init_patches();                                      // step 7: the patch registry, before any hook can run
        init_resize();
        load_window_state(global_state_file);
        if (is_ffx2) { init_ui_x2(); } else { init_ui(); }  // step 4 (WiderscreenModule.Ui.cs / .Ffx2.cs)
        // Video-page crash guard: queued in every mode (see the header); check_hooks confirms the install
        _videopage_hook = at<VideoPageInitFn>(off_video_page_init).hook(this, h_video_page_init);
        if (!_videopage_hook) { _logger.Error("could not queue the Video-page guard hook; the game's own Video-page crash can happen"); }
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
        bool owned = window != 0 && *(byte**)window is var desc && desc != null
            && *(nint*)(desc + 0x28) == 0 && *FhUtil.ptr_at<byte>(off_g_window_hosted) == 0;
        int mode = AltEnterPolicy.Windowed;
        MonitorInfoEx monitor = default;
        bool haveMonitor = false;
        SizeI startSize = default;
        try {
            byte* app = app_ptr();
            if (app != null) {
                SizeI game = app_client(app);
                ResolutionPlan plan = ResolutionPlan.For(_start_cfg, game);
                if (plan.Apply) { _override = _requested = plan.Size; }
                // These are the live flags after Game_Main reads the INI and parses the command line.
                mode = app[APP_FULLSCREEN] != 0 ? AltEnterPolicy.Fullscreen
                    : *FhUtil.ptr_at<byte>(off_g_window_borderless) != 0 ? AltEnterPolicy.Borderless : AltEnterPolicy.Windowed;
                haveMonitor = owned && _start_cfg.Mode == WiderscreenMode.Full && AltEnterPolicy.IsNonwindowed(mode)
                    && screen_monitor(mode, 0, 0, out monitor);
                SizeI nativeSize = haveMonitor ? monitor_size(mode, &monitor) : default;
                startSize = AltEnterPolicy.RequestedSize(mode, default, _override, nativeSize, game);
                _monitor_size = !plan.Apply && WindowResizePolicy.Valid(nativeSize) ? nativeSize : default;
                if (plan.Apply || startSize != game) { set_app_client(app, startSize); }
                _logger.Info($"resolution: startup window {startSize} (game's Resolution {game}; " +
                             (plan.Apply ? plan.Why : startSize != game ? "primary monitor" : plan.Why) + ")");
            }
        }
        catch (Exception e) { _logger.Error($"create_window: {e.Message}"); }
        int result = (_create_window_next ??= at<CreateWindowFn>(off_create_window).chain_from(h_create_window).fnptr!)(window, suffix);
        if (result >= 0 && owned) {
            nint hwnd = *FhUtil.ptr_at<nint>(off_g_hwnd);
            if (haveMonitor && hwnd != 0) {
                place_mode_window(hwnd, mode, true, monitor.Info.Bounds, startSize);
                if (mode == AltEnterPolicy.Fullscreen) { log_fullscreen_mode(startSize, monitor.DeviceName); }
            }
            if (_window_hooks) {
                _resize_window = hwnd;
                _window_thread = GetCurrentThreadId();
                make_window_resizable();
            }
        }
        return result;
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_apply_screen_mode() {
        byte* settings = settings_ptr();
        int target = settings == null ? -1 : *(int*)(settings + SettingsScreenMode);
        nint hwnd = _resize_window;
        bool owned = hwnd != 0 && _start_cfg.Mode == WiderscreenMode.Full;
        bool wasWindowed = owned && WindowResizePolicy.IsWindowed(unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE)));
        if (wasWindowed && AltEnterPolicy.IsNonwindowed(target)) {
            capture_windowed_placement(hwnd);
        }
        MonitorInfoEx monitor = default;
        bool haveMonitor = owned && AltEnterPolicy.IsNonwindowed(target)
            && screen_monitor(target, hwnd, _windowed_placement.Monitor, out monitor);
        // The Video page sets +0x17 before applyScreenMode (0x006ff30a). Let a pending pick reach the native
        // ChangeDisplaySettingsA call; the later DXGI ResizeTarget only resizes this windowed swap chain.
        byte* app = app_ptr();
        bool pendingPick = app != null && app[AppDisplayModePending] != 0;
        SizeI nativeSize = haveMonitor && !pendingPick ? monitor_size(target, &monitor) : default;
        SizeI restore = _windowed_placement.Client.IsEmpty ? _session_size : _windowed_placement.Client;
        bool restoreRemembered = false;
        if (owned && target == AltEnterPolicy.Windowed && !wasWindowed
            && !pendingPick && restore.IsEmpty && _windowed_placement == default) {
            // No windowed leg in this session: use the same saved-size/work-area checks as windowed startup.
            restoreRemembered = true;
        }
        short* res = settings == null ? null : (short*)(settings + SETTINGS_RES_H);
        short old_h = res == null ? (short)0 : res[0], old_w = res == null ? (short)0 : res[1];
        SizeI game = new(old_w, old_h);
        SizeI want = AltEnterPolicy.RequestedSize(target, restore, _override, nativeSize, game);
        _monitor_size = !override_active && WindowResizePolicy.Valid(nativeSize) ? nativeSize : default;
        bool substitute = res != null && !want.IsEmpty && want != game;
        if (substitute) { res[0] = (short)want.H; res[1] = (short)want.W; }
        try {
            (_apply_screen_mode_next ??= at<ApplyScreenModeFn>(off_apply_screen_mode).chain_from(h_apply_screen_mode).fnptr!)();
        }
        finally {
            if (substitute) { res[0] = old_h; res[1] = old_w; }
        }
        if (_window_hooks) { make_window_resizable(); }
        if (restoreRemembered) { restore_window_size(); }
        if (owned) { place_mode_window(hwnd, target, haveMonitor, monitor.Info.Bounds, want); }
        if (settings != null && _start_cfg.Mode == WiderscreenMode.Full) { remember_nonwindowed_mode(target); }
        // A native mode change is not a manual resize and must not become the session size.
        _game_sized = true;
        if (substitute || haveMonitor) {
            string display = haveMonitor ? Marshal.PtrToStringAnsi((nint)monitor.DeviceName) ?? "unknown" : "none";
            _logger.Info($"resolution: screen mode {target} requested {want}, monitor {display} " +
                         $"at ({monitor.Info.Bounds.Left},{monitor.Info.Bounds.Top}); the game's Resolution stays {game}");
        }
        if (owned && target == AltEnterPolicy.Fullscreen) {
            log_fullscreen_mode(want, haveMonitor ? monitor.DeviceName : null);
        }
    }

    /// <summary>Renderer_SetDisplayMode is the Video page's Resolution pick: the page sets application +0x17 and the
    ///     next frame's post-animate block calls it with g_Settings' Resolution (0x00627c32, its only caller). The
    ///     pick is an explicit size request and is never dropped (review M1): a manual window size ends here and the
    ///     game's own path runs as without the resize fix (windowed: ResizeTarget, WM_SIZE, the next frame's commit).
    ///     With a render override the game gets the override, as since step 2.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_set_display_mode(nint renderer, int w, int h) {
        _monitor_size = default;
        var pick = new SizeI(w, h);
        DisplayModePlan plan = DisplayModePolicy.Decide(pick, _override, _session_size);
        _logger.Info(DisplayModePolicy.Log(plan, pick, _session_size));
        _session_size = plan.DropsSession ? SizeI.Zero : _session_size;
        _windowed_placement = _windowed_placement with { Client = SizeI.Zero };
        save_window_state(_remembered_window.AfterResolutionPick());
        _game_sized = true;
        return (_set_display_mode_next ??= at<SetDisplayModeFn>(off_set_display_mode).chain_from(h_set_display_mode).fnptr!)(renderer, plan.Size.W, plan.Size.H);
    }

    /// <summary>Video-page crash guard (header, VideoPage.Pure.cs): before the page is built, an out-of-range selected
    ///     index becomes the listed mode nearest the game's Resolution, or, with nothing safe to format, the page gets a
    ///     one-entry stand-in list for this call. Runs in every mode; fix.videopage turns it off.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_video_page_init(nint menu) {
        byte* m = (byte*)menu;
        byte* stand_in = stackalloc byte[MODE_ENTRY];   // read by the original only; it copies the text it formats
        nint game_list = 0;
        int game_count = 0;
        try {
            if (_cfg.FixVideoPage && menu != 0 && guard_video_page(m, stand_in)) {
                game_list = *(nint*)(m + menu_mode_list);
                game_count = *(int*)(m + menu_mode_count);
                *(nint*)(m + menu_mode_list) = (nint)stand_in;
                *(int*)(m + menu_mode_count) = 1;
                *(int*)(m + menu_mode_selected) = 0;
            }
        }
        catch (Exception e) { _logger.Error($"video page guard: {e.Message}"); }
        try {
            (_video_page_init_next ??= at<VideoPageInitFn>(off_video_page_init).chain_from(h_video_page_init).fnptr!)(menu);
        }
        finally {
            // the stand-in was for this call only: the game gets its own list and count back (it frees the list on a
            // rebuild). The index stays 0: Flash knows one entry, so the page always hands back 0, and
            // FFEscMenu_applyVideoSettings 0x006ff290 reads the list only when that differs from +0xd8.
            if (game_list != 0) {
                *(nint*)(m + menu_mode_list) = game_list;
                *(int*)(m + menu_mode_count) = game_count;
            }
        }
    }

    /// <summary>Makes the page's Resolution row safe before the original runs: fixes an out-of-range index in place, or
    ///     returns true after writing a one-entry stand-in (the game's Resolution) to <paramref name="stand_in"/> when
    ///     no entry is safe to format; the caller swaps it in for the call.</summary>
    private bool guard_video_page(byte* menu, byte* stand_in) {
        int count = *(int*)(menu + menu_mode_count);
        int selected = *(int*)(menu + menu_mode_selected);
        byte* list = *(byte**)(menu + menu_mode_list);
        // the original tests only +0xdc != 0 (JZ 0x006fcfcf), never the count, and FFEscMenu_buildResolutionList
        // allocates the list even for 0 modes: an empty list with index -1 would still format list[-1]. A null list is
        // skipped by the game itself.
        if (list == null) { return false; }
        var modes = new ModeSize[Math.Max(count, 0)];
        for (int i = 0; i < modes.Length; i++) {
            byte* e = list + (nint)i * MODE_ENTRY;
            modes[i] = new ModeSize(*(int*)e, *(int*)(e + 4));
        }
        byte* settings = settings_ptr();
        (int w, int h) = settings != null ? VideoPage.SplitResolution(*(int*)(settings + SETTINGS_RES_H)) : (0, 0);
        int pick = VideoPage.SafeIndex(selected, modes, w, h);
        if (pick < 0) {
            // nothing safe to format: no modes, or an entry whose text overruns the game's buffers (the unfilled
            // 0xCDCDCDCD list of a failed re-enumeration). Hiding the list (+0xdc = 0) would skip the row, but then the
            // page hands back an index the game's empty list does not have, and applyVideoSettings would write
            // list[index] (heap junk) into the Resolution. A one-entry list of the current Resolution shows the real
            // size, and every apply compares 0 with 0 and writes nothing.
            ModeSize s = VideoPage.StandIn(w, h);
            new Span<byte>(stand_in, MODE_ENTRY).Clear();
            *(int*)stand_in = s.Width;
            *(int*)(stand_in + 4) = s.Height;
            _logger.Warning($"video page: no display mode is safe to show ({count} modes, selected index {selected}); the " +
                            $"Resolution row lists only {VideoPage.Text(s)} to avoid the game's 0xC0000409 crash. The " +
                            "Resolution can't be changed on the page this session (GameSetting.ini still can)");
            return true;
        }
        if (pick == selected) { return false; }
        *(int*)(menu + menu_mode_selected) = pick;
        _logger.Info($"video page: the game's Resolution {w}x{h} is not one of the {count} display modes (selected index " +
                     $"{selected}); the page selects {modes[pick].Width}x{modes[pick].Height} instead (the game's own " +
                     "out-of-range read, a 0xC0000409 crash; GameSetting.ini and the render size are unchanged; " +
                     "picking that shown size applies nothing, pick another size first to switch to it)");
        return false;
    }

    /// <summary>Review M1: once, on the first game update (after Fahrenheit installed the hooks), logs an error for each
    ///     resolution hook the override needed that is not installed, and one if createWindow never ran.</summary>
    private void check_hooks(SizeI window) {
        _hooks_checked = true;
        bool create_in   = at<CreateWindowFn>(off_create_window).chain_from(h_create_window).fnptr != null;
        bool apply_in    = at<ApplyScreenModeFn>(off_apply_screen_mode).chain_from(h_apply_screen_mode).fnptr != null;
        bool display_in  = at<SetDisplayModeFn>(off_set_display_mode).chain_from(h_set_display_mode).fnptr != null;
        if (!_create_window_ran) {
            ResolutionPlan plan = ResolutionPlan.For(_start_cfg, window);
            if (plan.Apply) { _requested = plan.Size; }
            string why = create_in
                ? "its hook is installed but did not run before the first game update"
                : "its hook is not installed (look for \"MH_CreateHook() failed\" or \"MH_EnableHook() failed\" in the Fahrenheit log)";
            if (plan.Apply) {
                _logger.Error($"resolution override {plan.Size} NOT applied: PWindowWin32Base_createWindow {why}; " +
                              $"the game runs at its own {window}");
            } else {
                _logger.Warning($"PWindowWin32Base_createWindow: {why} (no override asked for: {plan.Why})");
            }
        }
        if (_window_hooks && !resize_hooks_installed()) {
            _logger.Error("window resize hooks were not installed; retaining the game's window style");
        }
        if (is_ffx2) { check_wide3d_hooks_x2(); check_ui_hooks_x2(); }
        else { check_wide3d_hooks(); check_ui_hooks(); }
        if (_videopage_hook && at<VideoPageInitFn>(off_video_page_init).chain_from(h_video_page_init).fnptr == null) {
            _logger.Error("Video-page guard hook FFEscMenu_initializeVideoSettingPage not installed; the game's " +
                          "own Video-page crash (0xC0000409 at sizes the page does not list) is not guarded (see the Fahrenheit log)");
        }
        string missing = (apply_in ? "" : " PWindowWin32Base_applyScreenMode")
                       + (display_in ? "" : " Renderer_SetDisplayMode");
        if (missing.Length == 0) { return; }
        if (override_active) {
            _logger.Error($"resolution hooks not installed:{missing}; a Video-page screen-mode or resolution change will " +
                          $"resize the window to the game's Resolution instead of {_override} (see the Fahrenheit log)");
        } else {
            _logger.Warning($"resolution hooks not installed:{missing} (no override in force, so nothing changes)");
        }
    }

    // ---- wide 3D hooks ----

    /// <summary>PhyreScene_setResolutionScale: the game's own 16:9 fit runs first (so other mods' hooks on it still
    ///     run); while wide, its result is then replaced by the window (or the custom-aspect box) and the output aspect
    ///     slot follows it; otherwise the slot goes back to 16/9.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_set_resolution_scale(nint scene) {
        (_set_res_scale_next ??= at<SetResScaleFn>(off_set_res_scale).chain_from(h_set_resolution_scale).fnptr!)(scene);
        if (expands_scene && scene != 0) {
            try {
                byte* app = app_ptr();
                SizeI target = app == null ? SizeI.Zero
                    : Wide3DMath.WideTarget(_cfg, new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT)));
                if (!target.IsEmpty) {
                    *(int*)((byte*)scene + scene_target_w) = target.W;
                    *(int*)((byte*)scene + scene_target_h) = target.H;
                    if (!is_ffx2) { set_output_aspect(Wide3DMath.Ratio(target)); }
                    return;
                }
            }
            catch (Exception e) { _logger.Error($"set_resolution_scale: {e.Message}"); }
        }
        if (!is_ffx2) { restore_output_aspect(); }
    }

    /// <summary>PhyreScene_setCameraAspectRatio: the game's own work first, then, while wide in a 3D scene, the main
    ///     camera gets the target's aspect in place of 16:9 (the minimap camera only while the UI fix is active).</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_set_camera_aspect(nint scene, float a) {
        _last_frustum_aspect = a;
        (_set_cam_aspect_next ??= at<SetCamAspectFn>(off_set_cam_aspect).chain_from(h_set_camera_aspect).fnptr!)(scene, a);
        _minimap_widened = false;                           // the original just stored the stock aspect
        if (!expands_scene || scene == 0) { return; }
        try { widen_cameras((byte*)scene, a); }
        catch (Exception e) {
            // step 4 re-review L3: latch, or update_ui would reapply (and log) every update
            if (!_camera_failed) { _logger.Error($"set_camera_aspect: {e.Message} (the minimap camera stays stock until the next camera set)"); }
            _camera_failed = true;
            _minimap_widened = ui_active_now((byte*)scene, new SizeI(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h)));
        }
    }

    private void widen_cameras(byte* scene, float a) {
        var target = new SizeI(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h));
        _camera_target = target;                            // seen, widened or not: no re-apply loop in on_update
        if (*FhUtil.ptr_at<byte>(off_g_scene_3d) == 0 || is_split_screen(scene)) { return; }
        if (target.IsEmpty || Wide3DMath.Ratio(target) == Wide3DMath.SIXTEEN_BY_NINE_F32) { return; }
        float aspect = Wide3DMath.CameraAspect(a, Wide3DMath.Ratio(target));
        set_camera_aspect(*(byte**)(scene + scene_camera_main), aspect);
        // Minimap camera (review M1): the target aspect plus the clip translation only while the UI fix is active
        // (decided here from the same inputs as update_ui, so it never lags an update); otherwise the stock value
        // the chained original stored (step 3 review M4).
        bool ui = ui_active_now(scene, target);
        // step 4 re-review L1: the pure function decides (stock = what the chained original just stored)
        byte* mm = *(byte**)(scene + scene_camera_minimap);
        if (mm != null) {
            float stock = *(float*)(mm + CAMERA_ASPECT);
            float want = MinimapContent.CameraAspect(ui, stock, aspect);
            if (want != stock) { set_camera_aspect(mm, want); }
            if (ui) { update_minimap_fov(scene, target); }
        }
        _minimap_widened = ui;
    }

    private SetCamAspectFn? _set_cam_fov_next;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_set_camera_fov(nint scene, float radians) {
        _last_fov_scene = scene;
        _last_fov_input = radians;
        _last_fov_camera = 0;
        (_set_cam_fov_next ??= at<SetCamAspectFn>(off_set_cam_fov).chain_from(h_set_camera_fov).fnptr!)(scene, radians);
        if (scene == 0 || !expands_scene || *FhUtil.ptr_at<byte>(off_g_scene_3d) == 0
            || is_split_screen((byte*)scene)) { return; }
        SizeI target = new(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h));
        byte* main = *(byte**)(scene + scene_camera_main);
        if (main != null) {
            // The original can override the incoming FOV by level. Scale its final main value, never the minimap's.
            float* fov = (float*)(main + CAMERA_FOV_OR_HALF_HEIGHT);
            float want = Wide3DMath.VerticalFov(*fov, Wide3DMath.TallScale(target));
            if (want != *fov) {
                _last_fov_sample = new(*fov, want);
                _last_fov_camera = (nint)main;
                *fov = want;
                rebuild_projection(main);
            }
        }
        if (_minimap_widened) { update_minimap_fov((byte*)scene, target); }
    }

    // MagicFile_Load saves a FOV for the stock setter to replay later. Only its snapshot needs stock units;
    // other callers of the getter (e.g. wave effects) still see the actual camera projection.
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_magic_load() {
        _magic_load_depth++;
        try { return (_magic_load_next ??= at<MagicLoadFn>(off_magic_load).chain_from(h_magic_load).fnptr!)(); }
        finally { _magic_load_depth--; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private float h_get_camera_fov() {
        float live = (_get_cam_fov_next ??= at<GetCamFovFn>(off_get_cam_fov).chain_from(h_get_camera_fov).fnptr!)();
        if (_magic_load_depth == 0 || _last_fov_camera == 0) { return live; }
        byte* scene = *(byte**)FhUtil.ptr_at<nint>(off_g_scene);
        return _last_fov_sample.ForMagicSave(live, (nint)scene == _last_fov_scene
            && *(nint*)(scene + scene_camera_main) == _last_fov_camera);
    }

    private void update_minimap_fov(byte* scene, SizeI target) {
        byte* mm = *(byte**)(scene + scene_camera_minimap);
        if (mm == null) { return; }
        // Leave the game's room-specific FOV field alone. Scale the rebuilt matrix, not the stored FOV.
        float* proj = (float*)(mm + CAMERA_PROJ);
        double ky = Wide3DMath.TallScale(target);
        proj[5] = (float)(proj[5] / ky);
        proj[0] = (float)(proj[0] / ky);
        if (is_ffx2) { apply_minimap_offset_x2(scene, target); }
        else { apply_minimap_offset(scene, target); }
    }

    /// <summary>Sets the cameras again through the game's own function (and so through the hook above) with the last
    ///     frustum aspect the game used.</summary>
    private void reapply_camera(byte* scene) {
        if (scene == null || float.IsNaN(_last_frustum_aspect)) { return; }
        (_set_cam_aspect_entry ??= at<SetCamAspectFn>(off_set_cam_aspect).fnptr!)((nint)scene, _last_frustum_aspect);
        if ((nint)scene == _last_fov_scene && _wide3d_hooks) {
            (_set_cam_fov_entry ??= at<SetCamAspectFn>(off_set_cam_fov).fnptr!)((nint)scene, _last_fov_input);
        }
    }

    private static void set_camera_aspect(byte* camera, float aspect) {
        if (camera == null) { return; }
        *(float*)(camera + CAMERA_ASPECT) = aspect;
        rebuild_projection(camera);
    }

    private static void rebuild_projection(byte* camera) {
        nint update = (*(nint**)camera)[1];                 // PCameraPerspective_updateProjection 0x00456d10
        ((delegate* unmanaged[Thiscall]<byte*, void>)update)(camera);
    }

    /// <summary>IggyMenuManager_setViewportRect: while the output copy fills the window, the menus keep the stock
    ///     centred 16:9 rectangle.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_iggy_viewport(nint iggy, int x, int y, int w, int h, int full_w, int full_h) {
        if (_slot_written || (is_ffx2 && expands_scene)) {
            RectI r = _policy_kind == PolicyKind.Tall
                ? WsState.UiBox(_cfg, new SizeI(full_w, full_h), _policy_kind)
                : Coordinates.OutputViewport(new SizeI(full_w, full_h));
            if (!r.Size.IsEmpty) { x = r.X; y = r.Y; w = r.W; h = r.H; }
        }
        (_iggy_viewport_next ??= at<IggyViewportFn>(off_iggy_viewport).chain_from(h_iggy_viewport).fnptr!)(iggy, x, y, w, h, full_w, full_h);
    }

    private void set_output_aspect(float aspect) {
        // through its patch site (step 7: listed in the registry); the flag says what the slot holds
        _slot_written = aspect != Wide3DMath.SIXTEEN_BY_NINE_F32 && _cp_slot.WriteSingle(aspect);
    }

    private void restore_output_aspect() {
        if (!_slot_written) { return; }
        if (_cp_slot.Write(WsPatches.OutputAspect.Original)) { _slot_written = false; }
    }

    /// <summary>Applies a policy change now, on the game thread: the render thread is synced, the scene re-fitted
    ///     (graphicResize: target, post-process and effect targets) and the cameras set again.</summary>
    private void refit(byte* scene, PolicyDecision applied) {
        _policy_kind = applied.Kind;
        if (scene == null || *(byte**)(scene + scene_postprocess) == null) {
            if (!expands_scene && !is_ffx2) { restore_output_aspect(); }
            return;                                         // no scene yet: setResolutionScale applies it at init
        }
        (_sync_render ??= at<VoidFn>(off_sync_render).fnptr!)();
        (_graphic_resize ??= at<VoidFn>(off_graphic_resize).fnptr!)();
        if (is_ffx2) { resize_x2_target_a8(scene); }
        reapply_camera(scene);
        _refits++;
        string aspect_text = is_ffx2 ? $"viewport {(expands_scene ? "expanded" : "16:9")}"
            : $"output aspect {*FhUtil.ptr_at<float>(OFF_OUTPUT_ASPECT):0.######}";
        _logger.Info($"re-fit #{_refits}: {WsState.Name(applied.Kind)} ({WsState.Name(applied.Reason)}), scene target " +
                     $"{*(int*)(scene + scene_target_w)}x{*(int*)(scene + scene_target_h)}, {aspect_text}");
    }

    /// <summary>The wide-3D half of the hook check: all three must be installed, else wide 3D stays off
    ///     (WideNotAvailable) so the output slot is never widened without the hooks that undo it.</summary>
    private void check_wide3d_hooks() {
        if (!_wide3d_hooks) { return; }
        string missing =
            (at<SetResScaleFn>(off_set_res_scale).chain_from(h_set_resolution_scale).fnptr != null ? "" : " PhyreScene_setResolutionScale 0x00652910")
          + (at<SetCamAspectFn>(off_set_cam_aspect).chain_from(h_set_camera_aspect).fnptr != null ? "" : " PhyreScene_setCameraAspectRatio 0x0066cbe0")
          + (at<SetCamAspectFn>(off_set_cam_fov).chain_from(h_set_camera_fov).fnptr != null ? "" : " PhyreScene_setCameraFOVy 0x0066cda0")
          + (at<MagicLoadFn>(off_magic_load).chain_from(h_magic_load).fnptr != null ? "" : " MagicFile_Load 0x009da430")
          + (at<GetCamFovFn>(off_get_cam_fov).chain_from(h_get_camera_fov).fnptr != null ? "" : " graphicCameraGetFOVy 0x00639570")
          + (at<IggyViewportFn>(off_iggy_viewport).chain_from(h_iggy_viewport).fnptr != null ? "" : " IggyMenuManager_setViewportRect 0x00a26bd0");
        if (missing.Length == 0) { return; }
        _wide3d_hooks = false;
        _logger.Error($"wide-3D hooks not installed:{missing}; every scene stays 16:9 (see the Fahrenheit log)");
    }

    // ---- game thread: readout ----

    private ResolutionSource resolution_source(SizeI window, SizeI render) =>
        manual_size_in_force(_resize_window) && window == _session_size ? ResolutionSource.Window
        : WsState.Source(_requested, window, render == window ? _monitor_size : default);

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
            if (!_hooks_checked) { check_hooks(window); log_patches_once(); }
            SizeI render = back_buffer();
            ResolutionSource source = resolution_source(window, render);
            if (source != _last_source) {
                if (source == ResolutionSource.OverrideNotApplied) {
                    _logger.Warning($"resolution: the window is {window}, not the override's {_requested}");
                }
                _last_source = source;
            }
            byte* scene = *(byte**)FhUtil.ptr_at<nint>(off_g_scene);
            SizeI target = scene == null ? SizeI.Zero : new SizeI(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h));
            var inp = policy_inputs(app, scene);
            PolicyDecision desired = decide_policy(cfg, render, inp);   // the rule, then consumer requests (WiderscreenModule.Policy.cs)
            _debounce.Step(desired, inp);
            bool kind_changed = _policy_kind != _debounce.Applied.Kind;
            SizeI want = Wide3DMath.WideTarget(cfg, window);
            // review M2: still wide, but the aspect settings now ask for another target (window <-> custom, custom w:h)
            if (kind_changed || WideRefit.Needed(_debounce.Applied.Kind, want, target, _refit_want)) {
                _refit_want = Wide3DMath.Expands(_debounce.Applied.Kind) ? want : SizeI.Zero;
                refit(scene, _debounce.Applied);
                target = scene == null ? SizeI.Zero : new SizeI(*(int*)(scene + scene_target_w), *(int*)(scene + scene_target_h));
            } else if (expands_scene && target != _camera_target && !target.IsEmpty && inp.Scene == SceneKind.Scene3D) {
                // the game re-fitted by itself (a window resize: WM_SIZE -> FFXApplication_resize -> graphicResize ->
                // the hook above): the cameras still have the old aspect until the game next sets them
                reapply_camera(scene);
            }
            WiderscreenState old = _state;
            WiderscreenState next = WsState.Build(old.Sequence, cfg, window, render, target, inp, _debounce.Applied, source);
            // review L2: the layout callbacks see this update's layout, not the last published one
            var layout = new ScreenLayout {
                Render = next.Render, Box16x9 = next.Box16x9, UiRegion = next.UiRegion, AnchorMode = cfg.AnchorMode,
            };
            if (is_ffx2) { update_ui_x2(scene, cfg, target, layout); }
            else { update_ui(scene, cfg, target, layout); } // step 4: UI cameras, cull, fills (WiderscreenModule.Ui.cs / .Ffx2.cs)
            update_hook_timing((int)(_settings?.dev_hook_timing.get() ?? 0), inp, next.Render, next.Window);   // dev: frame time (step 6c)
            update_probe((float)(_settings?.dev_probe_movie_dy.get() ?? 0));   // dev: a layout callback on msg.movie_text (re-review M2)
            MenuBgLook look = _settings?.menubg() ?? MenuBgLook.Default;
            if (look != _menubg) {
                _menubg = look;
                _logger.Info($"menu background: blur {look.Blur:0.#} texels, transform {look.Transform}");
            }
            publish_state(next, scene);
        }
        catch (Exception e) {
            _update_failed = true;
            _logger.Error($"readout stopped: {e}");
        }
    }

    // Only on the game thread, after the update or the frame hook's resize. Both share the same snapshot.
    private void publish_state(WiderscreenState next, byte* scene) {
        if (WsState.Change(_state, next) is not { } change) { return; }
        _state = change.New;
        _readout = WsState.Readout(change.New, _cfg);
        if (!suppress_drag_log) {
            if (_readout != _logged_readout) {
                _logged_readout = _readout;
                _logger.Info(_readout);
            }
            if (change.Resized) { log_post_targets(scene); }
        }
        raise(StateChanged, change);
        if (change.Resized) { raise(Resized, change); }
        if (change.PolicyChanged) { raise(PolicyChanged, change); }
        if (change.SceneChanged) { raise(SceneChanged, change); }
    }

    /// <summary>Subscribers that have thrown: each is logged once (game thread only).</summary>
    private readonly HashSet<Action<StateChange>> _loud_subscribers = [];

    /// <summary>Raises <paramref name="ev"/> on the game thread. A subscriber that throws is logged once per
    ///     subscriber and skipped: the others still run, and Widerscreen goes on. While nobody has thrown the
    ///     subscribers run as one delegate call (nothing is allocated: a state can change every frame while the
    ///     window is dragged); the first time one throws, the ones before it in the list run a second time with the
    ///     same change, then it is one call per subscriber from then on.</summary>
    private void raise(Action<StateChange>? ev, StateChange change) {
        if (ev == null) { return; }
        if (_loud_subscribers.Count == 0) {
            try { ev(change); return; }
            catch (Exception) { /* one of them threw: once more, one subscriber at a time */ }
        }
        foreach (Action<StateChange> h in ev.GetInvocationList().Cast<Action<StateChange>>()) {
            try { h(change); }
            catch (Exception e) { log_loud(h, e); }
        }
    }

    private void log_loud(Action<StateChange> subscriber, Exception e) {
        if (_loud_subscribers.Add(subscriber)) {
            _logger.Error($"a subscriber of a widerscreen event threw (logged once per subscriber; it is skipped " +
                          $"each time it throws): {e.GetType().Name}: {e.Message}");
        }
    }

    private void log_config_change(WsConfig old, WsConfig cfg) {
        _logger.Info($"settings changed: mode {WsState.Name(cfg.Mode)}, render {cfg.RenderWidth}x{cfg.RenderHeight}, " +
                     $"aspect {WsState.Name(cfg.Aspect)} ({cfg.AspectW}:{cfg.AspectH}), anchor {cfg.AnchorMode}, " +
                     (cfg.UiSpreadAuto ? $"spread auto ({cfg.UiSpread21x9:0.##} at 64:27-43:18 .. {cfg.UiSpread32x9:0.##} at 32:9), "
                                       : $"spread {cfg.UiSpread:0.###} (auto off), ") +
                     $"fix.resolution {cfg.FixResolution}, fix.wide3d {cfg.FixWide3D}, fix.ui {cfg.FixUi}, fix.fills {cfg.FixFills}, " +
                     $"fix.videopage {cfg.FixVideoPage}, readout.imgui {cfg.ReadoutImgui}, log {(cfg.LogVerbose ? "verbose" : "quiet")}");
        if (old.Mode != cfg.Mode || old.RenderWidth != cfg.RenderWidth || old.RenderHeight != cfg.RenderHeight
            || old.FixResolution != cfg.FixResolution || old.FixVideoPage != cfg.FixVideoPage
            || old.FixResize != cfg.FixResize) {
            _logger.Info("the render size, mode, fix.resolution, fix.videopage and fix.resize apply at the next game start");
        }
    }

    /// <summary>Census open question 11: the ten post-process targets' sizes (PostProcessManager_resizeTargets
    ///     0x00697f20; a target's texture is [t] unless byte [t+4] is set, size at texture +0x1c/+0x20).</summary>
    private void log_post_targets(byte* scene) {
        if (scene == null) { return; }
        byte* pm = *(byte**)(scene + scene_postprocess);
        if (pm == null) { return; }
        var sb = new StringBuilder();
        foreach (int off in pp_targets) {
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

    private static PolicyInputs policy_inputs(byte* app, byte* scene) => new(
        scene == null ? SceneKind.Unknown : (*FhUtil.ptr_at<byte>(off_g_scene_3d) != 0 ? SceneKind.Scene3D : SceneKind.PreRendered),
        movie_playing(), sphere_grid_up(), *(app + APP_LOADING) != 0,
        scene != null && (*(int*)(scene + scene_clusters_3d) != 0 || *(int*)(scene + scene_clusters_2d) != 0));

    private static byte* app_ptr() => *(byte**)FhUtil.ptr_at<nint>(off_g_application);
    private static byte* settings_ptr() => *(byte**)FhUtil.ptr_at<nint>(off_g_settings);

    /// <summary>graphicIsVideoPlaying 0x00641cf0 without its "not created yet" print, or g_MoviePictureOn (FFX).</summary>
    private static bool movie_playing() {
        byte* fmv = *(byte**)FhUtil.ptr_at<nint>(off_g_fmv_manager);
        if (fmv != null && *(fmv + fmv_playing_off) != 0) { return true; }
        return !is_ffx2 && *FhUtil.ptr_at<int>(OFF_G_MOVIE_PIC_ON) != 0;
    }

    /// <summary>graphicGetAbmap 0x00641060: the grid object exists and its state is below 2 (FFX only).</summary>
    private static bool sphere_grid_up() {
        if (is_ffx2) { return false; }
        byte* ab = *(byte**)FhUtil.ptr_at<nint>(OFF_G_ABMAP);
        return ab != null && *(int*)(ab + ABMAP_STATE) < 2;
    }

    // ---- render thread: optional ImGui line ----

    public override void render_imgui() {
        render_esc_strips();                                // step 4: the Esc backdrop beside the Iggy rect
        // dependency-only: nothing on screen, not even the readout or hotkey notice (the log line still records every change)
        if (_cfg.Mode == WiderscreenMode.DependencyOnly) { return; }
        render_screen_mode_toast();
        if (!_cfg.ReadoutImgui) { return; }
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
