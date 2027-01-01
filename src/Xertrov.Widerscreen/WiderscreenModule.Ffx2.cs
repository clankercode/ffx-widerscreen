// FINAL FANTASY X-2 HD Remaster (FFX-2.exe, including Last Mission / FFX2LM) addresses, hooks, UI scaling,
// anchoring, minimap, output viewport, and flashback filter.
// Pure maths: Ffx2.Pure.cs. Every address: ff33 research/ffx/2027-01-01-widerscreen-ffx2.md (verified in Ghidra).
//
// All FFX-2 offset constants use the X2_ prefix so PatchRegistryTests' OFF_* scan for FFX stays untouched.

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private static bool is_ffx2 => FhGlobal.game_id is FhGameId.FFX2 or FhGameId.FFX2LM;

    // ---- FFX-2 shared-subsystem offsets (VA - 0x400000) ----
    private const nint X2_CREATE_WINDOW     = 0x6B65D0; // 0x00ab65d0 PWindowWin32Base_createWindow thiscall(window, suffix) ret 4
    private const nint X2_APPLY_SCREEN_MODE = 0x6BB7E0; // 0x00abb7e0 applyScreenMode cdecl()
    private const nint X2_SET_DISPLAY_MODE  = 0x4B9670; // 0x008b9670 Renderer_SetDisplayMode thiscall(renderer, w, h) ret 8
    private const nint X2_WND_PROC          = 0x6B4A60; // 0x00ab4a60 WndProc stdcall(hwnd, msg, wparam, lparam) ret 0x10
    private const nint X2_APP_RESIZE        = 0x02F870; // 0x0042f870 FFX2Application_resize thiscall(app)
    private const nint X2_SUBMIT_RENDER     = 0x482550; // 0x00882550 PRenderer_submit thiscall(renderer)
    private const nint X2_SYNC_RENDER       = 0x488300; // 0x00888300 syncRender cdecl()
    private const nint X2_GRAPHIC_RESIZE    = 0x053900; // 0x00453900 graphicResize cdecl()
    private const nint X2_GRAPHIC_RESIZE_A8 = 0x053910; // 0x00453910 graphicResizeA8 cdecl() -> 0x00481c80 -> 0x004add40 (+0xA8 target)
    private const nint X2_KEYBOARD_UPDATE   = 0x6BCEA0; // 0x00abcea0 Keyboard_Update thiscall(device)
    private const nint X2_UPDATE_MAPPINGS   = 0x6BCE30; // 0x00abce30 PInputDevice_updateMappings thiscall(device)
    private const nint X2_VIDEO_PAGE_INIT   = 0x124DA0; // 0x00524da0 FFEscMenu_initializeVideoSettingPage thiscall(menu)
    private const nint X2_IS_ESC_MENU       = 0x04CD70; // 0x0044cd70 graphicIsEscMenuActive cdecl() -> int

    private const nint X2_SET_RES_SCALE     = 0x0614B0; // 0x004614b0 PhyreScene_setResolutionScale thiscall(scene)
    private const nint X2_SET_CAM_ASPECT    = 0x082240; // 0x00482240 PhyreScene_setCameraAspectRatio thiscall(scene, f32 a) ret 4
    private const nint X2_SET_CAM_FOV       = 0x0822B0; // 0x004822b0 PhyreScene_setCameraFOVy thiscall(scene, f32 rad) ret 4
    private const nint X2_GET_CAM_FOV       = 0x049660; // 0x00449660 graphicCameraGetFOVy cdecl() -> f32 ST0
    private const nint X2_MAGIC_LOAD        = 0x4572A0; // 0x008572a0 MagicFile_Load cdecl() -> int
    private const nint X2_NON16BY9_VP       = 0x0AE3D0; // 0x004ae3d0 PostProcessManager_setNon16By9Viewport thiscall(pm, renderer, flag) ret 8
    private const nint X2_RENDERER_SET_VP   = 0x487F70; // 0x00887f70 PRenderer_setViewport thiscall(renderer, x, y, w, h) ret 0x10
    private const nint X2_IGGY_VIEWPORT     = 0x5165A0; // 0x009165a0 IggyMenuManager_setViewportRect thiscall(...) ret 0x18
    private const nint X2_IGGY_MENU_VP      = 0x52AA50; // 0x0092aa50 IggyMenu_setViewport thiscall(menu, x, y, w, h) ret 0x10
    private const nint X2_IGGY_SET_FIELDS   = 0x63F2F0; // 0x00a3f2f0 Iggy SetFields thiscall(player, x, y, w, h) ret 0x10

    // ---- FFX-2 globals & struct offsets ----
    private const nint X2_G_APPLICATION     = 0x16631A8; // 0x01a631a8 g_PhyreApplication*
    private const nint X2_G_HWND            = 0x16631B8; // 0x01a631b8 g_Hwnd
    private const nint X2_G_WINDOW_HOSTED   = 0x16631A2; // 0x01a631a2 g_WindowHosted (byte)
    private const nint X2_G_WINDOW_BORDERLESS = 0x16631A1; // 0x01a631a1 g_WindowBorderless (byte)
    private const nint X2_G_SETTINGS        = 0x16BBEC0; // 0x01abbec0 g_Settings*
    private const nint X2_G_RENDERER        = 0x9CEE70;  // 0x00dcee70 g_Renderer (object)
    private const nint X2_G_SCENE           = 0x9CDA04;  // 0x00dcda04 g_PhyreScene*
    private const nint X2_G_SCENE_3D        = 0x9CD9DF;  // 0x00dcd9df g_PhyreScene3D (byte)
    private const nint X2_G_FMV_MANAGER     = 0x9C594C;  // 0x00dc594c g_FMVPlayerManager*
    private const nint X2_G_PAUSE_ON        = 0x12BC560; // 0x016bc560 g_PauseOn (i32)
    private const nint X2_G_MENU_OPEN       = 0x12BC55C; // 0x016bc55c g_MenuOpen (i32)
    private const nint X2_SAVE_DATA         = 0x9F8510;  // 0x00df8510 SaveData (current_room_id u16 at +0)

    private const int X2_SCENE_TARGET_W = 0xFFF8, X2_SCENE_TARGET_H = 0xFFFC;
    private const int X2_SCENE_POSTPROCESS = 0xE6C;
    private const int X2_SCENE_CAMERA_MAIN = 0xB4, X2_SCENE_CAMERA_MINIMAP = 0x628;
    private const int X2_SCENE_VFX2D_CAMERA = 0x4D0, X2_SCENE_UI_CAMERA = 0xBB8, X2_SCENE_UI_CAMERA2 = 0xD10;
    private const int X2_SCENE_CLUSTERS_3D = 0xE78, X2_SCENE_CLUSTERS_2D = 0xECC;
    private const int X2_SCENE_MINIMAP_FLAG = 0xE6C8, X2_SCENE_MINIMAP_TYPE = 0xE758;
    private const int X2_SCENE_AUTOSAVE_MENU = 0x10008;
    private const int X2_FMV_PLAYING = 0x6CC;
    private const int X2_MENU_MODE_COUNT = 0xD0, X2_MENU_MODE_SELECTED = 0xD4, X2_MENU_MODE_LIST = 0xD8;
    private const uint FFX2_IMAGE_SIZE = 0x1C13000;

    // PostProcessManager_resizeTargets 0x004adae0 + 0x004add40
    private static readonly int[] X2_PP_TARGETS = [0x88, 0x8C, 0x90, 0x94, 0x98, 0xA0, 0xA4, 0xA8, 0x122B8, 0x12320, 0x12324, 0x12328];

    // ---- FFX-2 UI, minimap, anchoring, dream, and full-screen effect offsets ----
    private const nint X2_MM_SIZE           = 0x06E410; // 0x0046e410 thiscall(scene, target_tex) ret 4
    private const nint X2_MM_X              = 0x06E780; // 0x0046e780 thiscall(scene, target_tex) ret 4
    private const nint X2_MM_TOP            = 0x06E890; // 0x0046e890 thiscall(scene, target_tex) ret 4
    private const nint X2_MM_Y              = 0x06E9A0; // 0x0046e9a0 thiscall(scene, target_tex) ret 4
    private const nint X2_G_MM_OFF_X        = 0x964E44; // 0x00d64e44 g_MinimapOffX (i32)
    private const nint X2_G_MM_OFF_Y        = 0x964E48; // 0x00d64e48 g_MinimapOffY (i32)
    private const nint X2_MM_GUIDE_DRAW     = 0x3C8FD0; // 0x007c8fd0 minimap 2D guide drawer cdecl(a, b, c, d)

    private const nint X2_GET_SCREEN_WH     = 0x051AE0; // 0x00451ae0 graphicGetScreenWH cdecl(int* w, int* h)
    private const nint X2_PROJECT_3D        = 0x0535A0; // 0x004535a0 graphicProject3D cdecl(int* out_xy, float* p) -> f32
    private const nint X2_DRAW_UI_ELEMENT   = 0x04E150; // 0x0044e150 graphicDrawUIElement cdecl(UiElemRec90, name, ps2, kind, vkind)
    private const nint X2_DRAW_UI_ALT1      = 0x04D8B0; // 0x0044d8b0 drawUIElement_alt1 cdecl(UiElemRec90, name, ps2, kind, vkind)
    private const nint X2_DRAW_UI_ALT2      = 0x04F0D0; // 0x0044f0d0 drawUIElement_alt2 cdecl(UiElemRec90, name, ps2, kind, UiElemRec90, vkind)
    private const nint X2_DRAW_UI_ALT0      = 0x04CFF0; // 0x0044cff0 cdecl(x, y, float* outX, float* outY)
    private const nint X2_FONT_DRAW         = 0x04FB60; // 0x0044fb60 graphicFontDraw cdecl(rec, name, x, y, slot)
    private const nint X2_FONT_DRAW2        = 0x04FDA0; // 0x0044fda0 graphicFontDraw2 cdecl(rec, name, xs, ys, slot, count)
    private const nint X2_DRAW_UI_500F0     = 0x0500F0; // 0x004500f0 cdecl(a1, a2, a3, a4, a5, a6, count)
    private const nint X2_DRAW_UI_50960     = 0x050960; // 0x00450960 cdecl(UiElemRec90, name, kind, mat)
    private const nint X2_MENU_VERTEX_INFO  = 0x0BF710; // 0x004bf710 thiscall(mgr, name, kind, flag, mat, count) ret 0x14
    private const nint X2_PAUSE_VERTEX_INFO = 0x0C02B0; // 0x004c02b0 thiscall(mgr, name, kind) ret 8

    // Full-screen "FrameBuffer" 3D effects that read graphicGetScreenWH and need true (targetW, targetH)
    private const nint X2_FX_REFRACT        = 0x461D40; // 0x00861d40 cdecl(10 args)
    private const nint X2_FX_SHATTER1       = 0x468FC0; // 0x00868fc0 cdecl(5 args)
    private const nint X2_FX_SHATTER2       = 0x469880; // 0x00869880 cdecl(4 args)
    private const nint X2_FX_RIPPLE         = 0x773080; // 0x00b73080 cdecl(9 args) -> int

    // Battle & Menu UI group hooks
    private const nint X2_BTL_TARGET_CUR    = 0x356670; // 0x00756670 cdecl(int target_idx) 3D-projected target arrow (called inside BTL_CMD_MENU; must stay unshifted)
    private const nint X2_BTL_PARTY_HP      = 0x358990; // 0x00758990 cdecl() battle party HP/MP/ATB/status (bottom-right)
    private const nint X2_BTL_CMD_MENU      = 0x3598A0; // 0x007598a0 cdecl() battle command menu stack (bottom-left)
    private const nint X2_BTL_CMD_HDR       = 0x358850; // 0x00758850 cdecl() battle active character name header (bottom-left)
    private const nint X2_BTL_INFO_BAR      = 0x357E40; // 0x00757e40 cdecl() battle top help/info bar (top-centre)
    private const nint X2_MENU_MAIN         = 0x3645E0; // 0x007645e0 cdecl(uint flags) main menu loop

    // Flashback / dream filter
    private const nint X2_DRAW_DREAM        = 0x04D2A0; // 0x0044d2a0 graphicDrawDream cdecl()
    private const nint X2_DREAM_ALPHAS      = 0x04D2C5; // 0x0044d2c5 imm32 0x50c8236e of mov [ebp-0x250], imm32
    private const nint X2_G_DREAM_LEVEL     = 0x950658; // 0x00d50658 i32
    private const nint X2_G_DREAM_FLAG      = 0xD6CBA0; // 0x0116cba0 i32
    private const nint X2_G_DREAM_FADE      = 0xD6CBAC; // 0x0116cbac f32
    private const nint X2_G_SPARK_COUNTER   = 0x9C923C; // 0x00dc923c u16
    private const nint X2_DREAM_REC_SPARK   = 0x9C9240; // 0x00dc9240 0x90 bytes
    private const nint X2_DREAM_REC_NOISE   = 0x9C92D0; // 0x00dc92d0 0x90 bytes
    private const nint X2_DREAM_REC_VIGN    = 0x9C9360; // 0x00dc9360 0x90 bytes
    private const nint X2_DREAM_REC_SEPIA   = 0x9C93F0; // 0x00dc93f0 0x90 bytes
    private const nint X2_DREAM_TEX_DIRT    = 0x93D850; // 0x00d3d850 char*[3]
    private const nint X2_DREAM_TEX_NOISE   = 0x93D85C; // 0x00d3d85c char*
    private const nint X2_DREAM_TEX_VIGN    = 0x93D860; // 0x00d3d860 char*

    // ---- shared dispatch offset properties (single identifiers for GameSideAddressTests) ----
    private static nint off_create_window     => is_ffx2 ? X2_CREATE_WINDOW : OFF_CREATE_WINDOW;
    private static nint off_apply_screen_mode => is_ffx2 ? X2_APPLY_SCREEN_MODE : OFF_APPLY_SCREEN_MODE;
    private static nint off_set_display_mode  => is_ffx2 ? X2_SET_DISPLAY_MODE : OFF_SET_DISPLAY_MODE;
    private static nint off_wnd_proc          => is_ffx2 ? X2_WND_PROC : OFF_WND_PROC;
    private static nint off_app_resize        => is_ffx2 ? X2_APP_RESIZE : OFF_APP_RESIZE;
    private static nint off_submit_render     => is_ffx2 ? X2_SUBMIT_RENDER : OFF_SUBMIT_RENDER;
    private static nint off_sync_render       => is_ffx2 ? X2_SYNC_RENDER : OFF_SYNC_RENDER;
    private static nint off_graphic_resize    => is_ffx2 ? X2_GRAPHIC_RESIZE : OFF_GRAPHIC_RESIZE;
    private static nint off_keyboard_update   => is_ffx2 ? X2_KEYBOARD_UPDATE : OFF_KEYBOARD_UPDATE;
    private static nint off_update_mappings   => is_ffx2 ? X2_UPDATE_MAPPINGS : OFF_UPDATE_MAPPINGS;
    private static nint off_video_page_init   => is_ffx2 ? X2_VIDEO_PAGE_INIT : OFF_VIDEO_PAGE_INIT;
    private static nint off_is_esc_menu       => is_ffx2 ? X2_IS_ESC_MENU : OFF_IS_ESC_MENU;
    private static nint off_set_res_scale     => is_ffx2 ? X2_SET_RES_SCALE : OFF_SET_RES_SCALE;
    private static nint off_set_cam_aspect    => is_ffx2 ? X2_SET_CAM_ASPECT : OFF_SET_CAM_ASPECT;
    private static nint off_set_cam_fov       => is_ffx2 ? X2_SET_CAM_FOV : OFF_SET_CAM_FOV;
    private static nint off_get_cam_fov       => is_ffx2 ? X2_GET_CAM_FOV : OFF_GET_CAM_FOV;
    private static nint off_magic_load        => is_ffx2 ? X2_MAGIC_LOAD : OFF_MAGIC_LOAD;
    private static nint off_iggy_viewport     => is_ffx2 ? X2_IGGY_VIEWPORT : OFF_IGGY_VIEWPORT;
    private static nint off_iggy_menu_vp      => is_ffx2 ? X2_IGGY_MENU_VP : OFF_IGGY_MENU_VIEWPORT;
    private static nint off_iggy_set_fields   => is_ffx2 ? X2_IGGY_SET_FIELDS : OFF_IGGY_SET_FIELDS;

    private static nint off_g_application     => is_ffx2 ? X2_G_APPLICATION : OFF_G_APPLICATION;
    private static nint off_g_hwnd            => is_ffx2 ? X2_G_HWND : OFF_G_HWND;
    private static nint off_g_window_hosted   => is_ffx2 ? X2_G_WINDOW_HOSTED : OFF_G_WINDOW_HOSTED;
    private static nint off_g_window_borderless => is_ffx2 ? X2_G_WINDOW_BORDERLESS : OFF_G_WINDOW_BORDERLESS;
    private static nint off_g_settings        => is_ffx2 ? X2_G_SETTINGS : OFF_G_SETTINGS;
    private static nint off_g_renderer        => is_ffx2 ? X2_G_RENDERER : OFF_G_RENDERER;
    private static nint off_g_scene           => is_ffx2 ? X2_G_SCENE : OFF_G_SCENE;
    private static nint off_g_scene_3d        => is_ffx2 ? X2_G_SCENE_3D : OFF_G_SCENE_3D;
    private static nint off_g_fmv_manager     => is_ffx2 ? X2_G_FMV_MANAGER : OFF_G_FMV_MANAGER;

    private static int scene_target_w      => is_ffx2 ? X2_SCENE_TARGET_W : SCENE_TARGET_W;
    private static int scene_target_h      => is_ffx2 ? X2_SCENE_TARGET_H : SCENE_TARGET_H;
    private static int scene_postprocess   => is_ffx2 ? X2_SCENE_POSTPROCESS : SCENE_POSTPROCESS;
    private static int scene_camera_main   => is_ffx2 ? X2_SCENE_CAMERA_MAIN : SCENE_CAMERA_MAIN;
    private static int scene_camera_minimap => is_ffx2 ? X2_SCENE_CAMERA_MINIMAP : SCENE_CAMERA_MINIMAP;
    private static int scene_clusters_3d   => is_ffx2 ? X2_SCENE_CLUSTERS_3D : SCENE_CLUSTERS_3D;
    private static int scene_clusters_2d   => is_ffx2 ? X2_SCENE_CLUSTERS_2D : SCENE_CLUSTERS_2D;
    private static int scene_autosave_menu => is_ffx2 ? X2_SCENE_AUTOSAVE_MENU : SCENE_AUTOSAVE_MENU;
    private static int scene_minimap_type  => is_ffx2 ? X2_SCENE_MINIMAP_TYPE : SCENE_MINIMAP_TYPE;
    private static int fmv_playing_off     => is_ffx2 ? X2_FMV_PLAYING : FMV_PLAYING;
    private static int menu_mode_count     => is_ffx2 ? X2_MENU_MODE_COUNT : MENU_MODE_COUNT;
    private static int menu_mode_selected  => is_ffx2 ? X2_MENU_MODE_SELECTED : MENU_MODE_SELECTED;
    private static int menu_mode_list      => is_ffx2 ? X2_MENU_MODE_LIST : MENU_MODE_LIST;
    private static int[] pp_targets        => is_ffx2 ? X2_PP_TARGETS : PP_TARGETS;

    private static bool is_split_screen(byte* scene) => !is_ffx2 && *(int*)(scene + SCENE_SPLIT_SCREEN) == 1;
    private static int x2_room_id() => *FhUtil.ptr_at<ushort>(X2_SAVE_DATA);

    // ---- FFX-2 structs & delegates ----

    /// <summary>0x90-byte UI element record passed BY VALUE on stack to FFX-2's 0x0044e150 / 0x0044d8b0 / 0x0044f0d0 / 0x00450960.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 0x90)]
    private struct UiElemRec90 {
        public float X0, Y0, U0, V0;
        public int R0, G0, B0, A0;
        public float X1, Y1, U1, V1;
        public int R1, G1, B1, A1;
        public float X2, Y2, U2, V2;
        public int R2, G2, B2, A2;
        public float X3, Y3, U3, V3;
        public int R3, G3, B3, A3;
        public int Extra0, Extra1, Extra2, Extra3;
    }

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void X2Non16By9VpFn(nint pm, nint renderer, int flag);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int X2SetViewportFn(nint renderer, int x, int y, int w, int h);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int X2MmIntFn(nint scene, nint target_tex);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2GetScreenWhFn(int* w, int* h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate float X2ProjectFn(int* out_xy, nint p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2DrawUiElemFn(UiElemRec90 rec, nint name, int ps2, int kind, int vkind);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2DrawUiAlt2Fn(UiElemRec90 rec1, nint name, int ps2, int kind, UiElemRec90 rec2, int vkind);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2DrawUiAlt0Fn(int x, int y, float* out_x, float* out_y);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2FontDraw2Fn(nint rec, nint name, nint xs, nint ys, int slot, int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2DrawUi500f0Fn(nint a1, nint a2, nint a3, nint a4, int a5, nint a6, int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2DrawUi50960Fn(UiElemRec90 rec, nint name, int kind, nint mat);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate nint X2VertexInfoFn(nint mgr, nint name, int kind, int flag, nint mat, int count);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate nint X2PauseVtxFn(nint mgr, nint name, int kind);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2MenuMainFn(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2MinimapGuideFn(int a, nint b, int c, nint d);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2BtlTargetCurFn(int target_idx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2FxRefractFn(nint a1, nint a2, nint a3, nint a4, nint a5, nint a6, nint a7, nint a8, nint a9, nint a10);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2FxShatter1Fn(int a1, int a2, int a3, nint a4, nint a5);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void X2FxShatter2Fn(int a1, nint a2, int a3, nint a4);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int X2FxRippleFn(int a1, int a2, int a3, int a4, int a5, int a6, nint a7, nint a8, nint a9);

    // ---- FFX-2 cached hook links & state ----
    private X2Non16By9VpFn? _x2_non16by9_vp_next;
    private X2SetViewportFn? _x2_renderer_set_vp;
    private VoidFn? _x2_graphic_resize_a8;
    private X2MmIntFn? _x2_mm_size_next, _x2_mm_x_next, _x2_mm_top_next, _x2_mm_y_next;
    private X2GetScreenWhFn? _x2_get_screen_wh_next;
    private X2ProjectFn? _x2_project_next;
    private X2DrawUiElemFn? _x2_draw_ui_next, _x2_draw_ui_alt1_next, _x2_draw_ui_entry;
    private X2DrawUiAlt2Fn? _x2_draw_ui_alt2_next;
    private X2DrawUiAlt0Fn? _x2_draw_ui_alt0_next;
    private FontDrawFn? _x2_font_draw_next;
    private X2FontDraw2Fn? _x2_font_draw2_next;
    private X2DrawUi500f0Fn? _x2_draw_ui_500f0_next;
    private X2DrawUi50960Fn? _x2_draw_ui_50960_next;
    private X2VertexInfoFn? _x2_vtx_info_next;
    private X2PauseVtxFn? _x2_pause_vtx_next;
    private VoidFn? _x2_dream_draw_next;
    private VoidFn? _x2_btl_party_next, _x2_btl_cmd_next, _x2_btl_hdr_next, _x2_btl_info_next;
    private X2BtlTargetCurFn? _x2_btl_target_cur_next;
    private X2MenuMainFn? _x2_menu_main_next;
    private X2MinimapGuideFn? _x2_mm_guide_next;
    private X2FxRefractFn? _x2_fx_refract_next;
    private X2FxShatter1Fn? _x2_fx_shatter1_next;
    private X2FxShatter2Fn? _x2_fx_shatter2_next;
    private X2FxRippleFn? _x2_fx_ripple_next;

    private int _x2_full_wh_depth;
    private SizeI _x2_box = SizeI.Zero;
    private float _x2_ppu = 1f;
    private Ffx2MinimapOffset? _x2_mm_offset_applied;
    private readonly Ffx2DreamStock _x2_dream_stock = new();
    private static readonly nint[] X2_DREAM_RECS = [X2_DREAM_REC_NOISE, X2_DREAM_REC_VIGN, X2_DREAM_REC_SEPIA, X2_DREAM_REC_SPARK];
    private int _gid_btl_party = -1, _gid_btl_info = -1, _gid_menu_main = -1;

    // ---- FFX-2 init & hook checks ----

    private bool init_wide3d_x2() =>
        at<SetResScaleFn>(off_set_res_scale).hook(this, h_set_resolution_scale)
        && at<SetCamAspectFn>(off_set_cam_aspect).hook(this, h_set_camera_aspect)
        && at<SetCamAspectFn>(off_set_cam_fov).hook(this, h_set_camera_fov)
        && at<MagicLoadFn>(off_magic_load).hook(this, h_magic_load)
        && at<GetCamFovFn>(off_get_cam_fov).hook(this, h_get_camera_fov)
        && at<IggyViewportFn>(off_iggy_viewport).hook(this, h_iggy_viewport)
        && at<X2Non16By9VpFn>(X2_NON16BY9_VP).hook(this, h_x2_non16by9_vp);

    private void check_wide3d_hooks_x2() {
        if (!_wide3d_hooks) { return; }
        string missing =
            (at<SetResScaleFn>(off_set_res_scale).chain_from(h_set_resolution_scale).fnptr != null ? "" : " PhyreScene_setResolutionScale 0x004614b0")
          + (at<SetCamAspectFn>(off_set_cam_aspect).chain_from(h_set_camera_aspect).fnptr != null ? "" : " PhyreScene_setCameraAspectRatio 0x00482240")
          + (at<SetCamAspectFn>(off_set_cam_fov).chain_from(h_set_camera_fov).fnptr != null ? "" : " PhyreScene_setCameraFOVy 0x004822b0")
          + (at<MagicLoadFn>(off_magic_load).chain_from(h_magic_load).fnptr != null ? "" : " MagicFile_Load 0x008572a0")
          + (at<GetCamFovFn>(off_get_cam_fov).chain_from(h_get_camera_fov).fnptr != null ? "" : " graphicCameraGetFOVy 0x00449660")
          + (at<IggyViewportFn>(off_iggy_viewport).chain_from(h_iggy_viewport).fnptr != null ? "" : " IggyMenuManager_setViewportRect 0x009165a0")
          + (at<X2Non16By9VpFn>(X2_NON16BY9_VP).chain_from(h_x2_non16by9_vp).fnptr != null ? "" : " PostProcessManager_setNon16By9Viewport 0x004ae3d0");
        if (missing.Length == 0) { return; }
        _wide3d_hooks = false;
        _logger.Error($"wide-3D hooks not installed:{missing}; every scene stays 16:9 (see the Fahrenheit log)");
    }

    private void init_ui_x2() {
        for (int i = 0; i < _shifts.Length; i++) { _shifts[i] = GroupShift.Identity; }
        _gid_command = gid(UiGroups.BattleCommand);
        _gid_limit = gid(UiGroups.BattleLimit);
        _gid_minimap = gid(UiGroups.FieldMinimap);
        _gid_btl_party = gid(UiGroups.BattlePartyHp);
        _gid_btl_info = gid(UiGroups.BattleInfo);
        _gid_menu_main = gid(UiGroups.MenuMain);

        _ui_hooks = at<X2MmIntFn>(X2_MM_SIZE).hook(this, h_x2_mm_size)
                 && at<X2MmIntFn>(X2_MM_X).hook(this, h_x2_mm_x)
                 && at<X2MmIntFn>(X2_MM_TOP).hook(this, h_x2_mm_top)
                 && at<X2MmIntFn>(X2_MM_Y).hook(this, h_x2_mm_y)
                 && at<X2GetScreenWhFn>(X2_GET_SCREEN_WH).hook(this, h_x2_get_screen_wh)
                 && at<X2ProjectFn>(X2_PROJECT_3D).hook(this, h_x2_project)
                 && at<X2DrawUiElemFn>(X2_DRAW_UI_ELEMENT).hook(this, h_x2_draw_ui)
                 && at<X2DrawUiElemFn>(X2_DRAW_UI_ALT1).hook(this, h_x2_draw_ui_alt1)
                 && at<X2DrawUiAlt2Fn>(X2_DRAW_UI_ALT2).hook(this, h_x2_draw_ui_alt2)
                 && at<X2DrawUiAlt0Fn>(X2_DRAW_UI_ALT0).hook(this, h_x2_draw_ui_alt0)
                 && at<FontDrawFn>(X2_FONT_DRAW).hook(this, h_x2_font_draw)
                 && at<X2FontDraw2Fn>(X2_FONT_DRAW2).hook(this, h_x2_font_draw2)
                 && at<X2DrawUi500f0Fn>(X2_DRAW_UI_500F0).hook(this, h_x2_draw_ui_500f0)
                 && at<X2DrawUi50960Fn>(X2_DRAW_UI_50960).hook(this, h_x2_draw_ui_50960)
                 && at<X2FxRefractFn>(X2_FX_REFRACT).hook(this, h_x2_fx_refract)
                 && at<X2FxShatter1Fn>(X2_FX_SHATTER1).hook(this, h_x2_fx_shatter1)
                 && at<X2FxShatter2Fn>(X2_FX_SHATTER2).hook(this, h_x2_fx_shatter2)
                 && at<X2FxRippleFn>(X2_FX_RIPPLE).hook(this, h_x2_fx_ripple);
        if (!_ui_hooks) { _logger.Error("could not queue the FFX-2 UI hooks; the UI stays stretched in wide scenes"); }

        _fill_hooks = at<VoidFn>(X2_DRAW_DREAM).hook(this, h_x2_draw_dream);
        if (!_fill_hooks) { _logger.Error("could not queue the FFX-2 fill hooks; the flashback filter stays inside the 16:9 box"); }

        _anchor_hooks = at<X2VertexInfoFn>(X2_MENU_VERTEX_INFO).hook(this, h_x2_vtx_info)
                     && at<X2PauseVtxFn>(X2_PAUSE_VERTEX_INFO).hook(this, h_x2_pause_vtx)
                     && at<IggyMenuViewportFn>(off_iggy_menu_vp).hook(this, h_iggy_menu_viewport)
                     && at<X2MinimapGuideFn>(X2_MM_GUIDE_DRAW).hook(this, h_x2_mm_guide)
                     && at<X2BtlTargetCurFn>(X2_BTL_TARGET_CUR).hook(this, h_x2_btl_target_cur)
                     && at<VoidFn>(X2_BTL_PARTY_HP).hook(this, h_x2_btl_party)
                     && at<VoidFn>(X2_BTL_CMD_MENU).hook(this, h_x2_btl_cmd)
                     && at<VoidFn>(X2_BTL_CMD_HDR).hook(this, h_x2_btl_hdr)
                     && at<VoidFn>(X2_BTL_INFO_BAR).hook(this, h_x2_btl_info)
                     && at<X2MenuMainFn>(X2_MENU_MAIN).hook(this, h_x2_menu_main);
        if (!_anchor_hooks) { _logger.Error("could not queue the FFX-2 anchoring hooks; UI groups stay in the centred 16:9 box"); }
    }

    private void check_ui_hooks_x2() {
        string missing =
            (at<X2MmIntFn>(X2_MM_SIZE).chain_from(h_x2_mm_size).fnptr != null ? "" : " getMinimapViewportSize 0x0046e410")
          + (at<X2MmIntFn>(X2_MM_X).chain_from(h_x2_mm_x).fnptr != null ? "" : " getMinimapViewportX 0x0046e780")
          + (at<X2MmIntFn>(X2_MM_TOP).chain_from(h_x2_mm_top).fnptr != null ? "" : " getMinimapViewportTop 0x0046e890")
          + (at<X2MmIntFn>(X2_MM_Y).chain_from(h_x2_mm_y).fnptr != null ? "" : " getMinimapViewportY 0x0046e9a0")
          + (at<X2GetScreenWhFn>(X2_GET_SCREEN_WH).chain_from(h_x2_get_screen_wh).fnptr != null ? "" : " graphicGetScreenWH 0x00451ae0")
          + (at<X2ProjectFn>(X2_PROJECT_3D).chain_from(h_x2_project).fnptr != null ? "" : " graphicProject3D 0x004535a0")
          + (at<X2DrawUiElemFn>(X2_DRAW_UI_ELEMENT).chain_from(h_x2_draw_ui).fnptr != null ? "" : " graphicDrawUIElement 0x0044e150")
          + (at<X2DrawUiElemFn>(X2_DRAW_UI_ALT1).chain_from(h_x2_draw_ui_alt1).fnptr != null ? "" : " drawUIElement_alt1 0x0044d8b0")
          + (at<X2DrawUiAlt2Fn>(X2_DRAW_UI_ALT2).chain_from(h_x2_draw_ui_alt2).fnptr != null ? "" : " drawUIElement_alt2 0x0044f0d0")
          + (at<X2DrawUiAlt0Fn>(X2_DRAW_UI_ALT0).chain_from(h_x2_draw_ui_alt0).fnptr != null ? "" : " drawUIElement_alt0 0x0044cff0")
          + (at<FontDrawFn>(X2_FONT_DRAW).chain_from(h_x2_font_draw).fnptr != null ? "" : " graphicFontDraw 0x0044fb60")
          + (at<X2FontDraw2Fn>(X2_FONT_DRAW2).chain_from(h_x2_font_draw2).fnptr != null ? "" : " graphicFontDraw2 0x0044fda0")
          + (at<X2DrawUi500f0Fn>(X2_DRAW_UI_500F0).chain_from(h_x2_draw_ui_500f0).fnptr != null ? "" : " drawUI_4500f0 0x004500f0")
          + (at<X2DrawUi50960Fn>(X2_DRAW_UI_50960).chain_from(h_x2_draw_ui_50960).fnptr != null ? "" : " drawUI_450960 0x00450960")
          + (at<X2FxRefractFn>(X2_FX_REFRACT).chain_from(h_x2_fx_refract).fnptr != null ? "" : " fx_refract 0x00861d40")
          + (at<X2FxShatter1Fn>(X2_FX_SHATTER1).chain_from(h_x2_fx_shatter1).fnptr != null ? "" : " fx_shatter1 0x00868fc0")
          + (at<X2FxShatter2Fn>(X2_FX_SHATTER2).chain_from(h_x2_fx_shatter2).fnptr != null ? "" : " fx_shatter2 0x00869880")
          + (at<X2FxRippleFn>(X2_FX_RIPPLE).chain_from(h_x2_fx_ripple).fnptr != null ? "" : " fx_ripple 0x00b73080");
        if (_ui_hooks && missing.Length != 0) {
            _ui_hooks = false;
            _logger.Error($"FFX-2 UI hooks not installed:{missing}; the UI stays stretched in wide scenes");
        }
        if (_fill_hooks && at<VoidFn>(X2_DRAW_DREAM).chain_from(h_x2_draw_dream).fnptr == null) {
            _fill_hooks = false;
            _logger.Error("FFX-2 fill hook graphicDrawDream 0x0044d2a0 not installed");
        }
        string anchor =
            (at<X2VertexInfoFn>(X2_MENU_VERTEX_INFO).chain_from(h_x2_vtx_info).fnptr != null ? "" : " MenuManager_GetMenuVertexInfo 0x004bf710")
          + (at<X2PauseVtxFn>(X2_PAUSE_VERTEX_INFO).chain_from(h_x2_pause_vtx).fnptr != null ? "" : " PauseVertexInfo 0x004c02b0")
          + (at<IggyMenuViewportFn>(off_iggy_menu_vp).chain_from(h_iggy_menu_viewport).fnptr != null ? "" : " IggyMenu_setViewport 0x0092aa50")
          + (at<X2MinimapGuideFn>(X2_MM_GUIDE_DRAW).chain_from(h_x2_mm_guide).fnptr != null ? "" : " minimapGuide 0x007c8fd0")
          + (at<X2BtlTargetCurFn>(X2_BTL_TARGET_CUR).chain_from(h_x2_btl_target_cur).fnptr != null ? "" : " battleTargetCursor 0x00756670")
          + (at<VoidFn>(X2_BTL_PARTY_HP).chain_from(h_x2_btl_party).fnptr != null ? "" : " battlePartyHp 0x00758990")
          + (at<VoidFn>(X2_BTL_CMD_MENU).chain_from(h_x2_btl_cmd).fnptr != null ? "" : " battleCommand 0x007598a0")
          + (at<VoidFn>(X2_BTL_CMD_HDR).chain_from(h_x2_btl_hdr).fnptr != null ? "" : " battleCommandHeader 0x00758850")
          + (at<VoidFn>(X2_BTL_INFO_BAR).chain_from(h_x2_btl_info).fnptr != null ? "" : " battleInfoBar 0x00757e40")
          + (at<X2MenuMainFn>(X2_MENU_MAIN).chain_from(h_x2_menu_main).fnptr != null ? "" : " menuMain 0x007645e0");
        if (_anchor_hooks && anchor.Length != 0) {
            _anchor_hooks = false;
            _logger.Error($"FFX-2 anchoring hooks not installed:{anchor}; UI groups stay in the centred 16:9 box");
        }
    }

    // ---- FFX-2 output viewport ----

    /// <summary>PostProcessManager_setNon16By9Viewport 0x004ae3d0: FFX-2 has no writable .data aspect slot; it reads
    ///     .rdata 16/9 and calls PRenderer_setViewport + IggyMenuManager_setViewportRect. Chain first (Iggy gets its
    ///     16:9 rect, adjusted by h_iggy_viewport for Tall), then set the renderer's viewport to our wide/tall output.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private void h_x2_non16by9_vp(nint pm, nint renderer, int flag) {
        (_x2_non16by9_vp_next ??= at<X2Non16By9VpFn>(X2_NON16BY9_VP).chain_from(h_x2_non16by9_vp).fnptr!)(pm, renderer, flag);
        if (flag != 0 || !expands_scene || renderer == 0) { return; }
        byte* app = app_ptr();
        if (app == null) { return; }
        RectI vp = WsState.OutputViewport(_cfg, app_client(app), _policy_kind);
        if (!vp.Size.IsEmpty) {
            (_x2_renderer_set_vp ??= at<X2SetViewportFn>(X2_RENDERER_SET_VP).fnptr!)(renderer, vp.X, vp.Y, vp.W, vp.H);
        }
    }

    // ---- FFX-2 per-update UI, ortho cameras, minimap & dream state ----

    private void update_ui_x2(byte* scene, WsConfig cfg, SizeI target, ScreenLayout layout) {
        bool active = _ui_hooks && scene != null && UiMath.Active(cfg, expands_scene, target);
        double k = UiMath.Widen(active, target);
        _ui_k = k;
        _ui_ky = active ? Wide3DMath.TallScale(target) : 1.0;
        _ui_target = target;
        _x2_box = target.IsEmpty ? SizeI.Zero : Coordinates.Box16x9(target).Size;
        _x2_ppu = SpreadMath.PixelsPerUnit(target);
        _ui_active = active;
        _fills_active = active && _fill_hooks && cfg.FixFills && !_fills_failed;
        if (scene != null) {
            // In FFX-2 all 3 ortho cameras match target pixels [-targetW/2..+targetW/2, -targetH/2..+targetH/2]
            // whenever the scene expands: with fix.ui on, UI writers emit into [-boxW/2..+boxW/2, -boxH/2..+boxH/2]
            // (centred, unstretched); with fix.ui off, they emit into [-targetW/2..+targetW/2] (stretched cleanly).
            bool expanded = expands_scene && !target.IsEmpty;
            float aspect = expanded ? Wide3DMath.Ratio(target) : Wide3DMath.SIXTEEN_BY_NINE_F32;
            float half_h = target.IsEmpty ? UiMath.STOCK_HALF_HEIGHT : target.H * 0.5f;
            set_ui_cameras_x2(scene, aspect, half_h);
            if (active != _minimap_widened && *FhUtil.ptr_at<byte>(X2_G_SCENE_3D) != 0) {
                reapply_camera(scene);
            }
        }
        update_anchor_x2(scene, cfg, target, active, layout);
        if (!_fills_active) { set_dream_alphas_x2(false); restore_dream_stock_x2(); }
        update_esc_strips();
    }

    private void set_ui_cameras_x2(byte* scene, float aspect, float half_height) {
        if (*(float*)(scene + X2_SCENE_UI_CAMERA + CAMERA_ASPECT) == aspect
            && *(float*)(scene + X2_SCENE_UI_CAMERA2 + CAMERA_ASPECT) == aspect
            && *(float*)(scene + X2_SCENE_VFX2D_CAMERA + CAMERA_ASPECT) == aspect
            && *(float*)(scene + X2_SCENE_UI_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) == half_height
            && *(float*)(scene + X2_SCENE_UI_CAMERA2 + CAMERA_FOV_OR_HALF_HEIGHT) == half_height
            && *(float*)(scene + X2_SCENE_VFX2D_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) == half_height) { return; }
        *(float*)(scene + X2_SCENE_UI_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) = half_height;
        *(float*)(scene + X2_SCENE_UI_CAMERA2 + CAMERA_FOV_OR_HALF_HEIGHT) = half_height;
        *(float*)(scene + X2_SCENE_VFX2D_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) = half_height;
        set_camera_aspect(scene + X2_SCENE_UI_CAMERA, aspect);
        set_camera_aspect(scene + X2_SCENE_UI_CAMERA2, aspect);
        set_camera_aspect(scene + X2_SCENE_VFX2D_CAMERA, aspect);
        if (aspect != _ui_cam_written && !suppress_drag_log) {
            _ui_cam_written = aspect;
            _logger.Info($"UI cameras (FFX-2): aspect {aspect:0.######}, half_height {half_height:0.#} ({(_ui_active ? $"centred 16:9 box {_x2_box}, k {_ui_k:0.####}" : "stock/stretched")})");
        }
    }

    private void update_anchor_x2(byte* scene, WsConfig cfg, SizeI target, bool active, ScreenLayout layout) {
        float period = active && float.IsFinite(cfg.UiSpreadSweepSeconds) ? cfg.UiSpreadSweepSeconds : 0f;
        long now = period > 0f ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        if (period != _spread_sweep_period) {
            _spread_sweep_period = period;
            _spread_sweep_start = now;
            _logger.Info(period > 0f ? $"dev spread sweep: {period:0.###} s per loop" : "dev spread sweep: off");
        }
        double elapsed = (double)(now - _spread_sweep_start) / System.Diagnostics.Stopwatch.Frequency;
        float spread = active ? SpreadMath.Effective(cfg, target, elapsed) : 0f;
        update_ui_extents(active, spread, target);
        _spread_in_force = spread;
        (float ex, float ey) = active ? SpreadMath.Extent(target) : (0f, 0f);
        float ppu = SpreadMath.PixelsPerUnit(target);
        int mm_type = x2_minimap_type(scene);
        bool callbacks = _layout.Count > 0;
        bool movie_text = _movie_text_on = GroupStack.Subtitle(fmv_playing(), x2_menu_open());
        var key = new AnchorKey(active, spread, ex, ey, ppu, mm_type, false, cfg.AnchorMode, _anchor_hooks, movie_text);
        if (!callbacks && key == _shift_key) { update_minimap_offset_x2(scene, target); return; }
        _shift_key = callbacks ? null : key;

        AnchorPlacer.Result r = AnchorPlacer.Compute(layout, _layout, callbacks, active, _anchor_hooks, spread, ex, ey, ppu, mm_type, false,
            (seq, id, e) => {
                if (_layout.FirstError(seq)) {
                    _logger.Error($"layout callback #{seq} threw for {id} (logged once per callback; it is skipped " +
                                  $"each time it throws): {e.GetType().Name}: {e.Message}");
                }
            });
        _placements = r.Placements;
        _shifts = r.Shifts;
        _any_shift = r.Any;
        GroupShift mm = r.Shift(UiGroups.FieldMinimap);
        _minimap_dx = mm.Hidden ? 0f : mm.Dx;
        _minimap_dy = mm.Hidden ? 0f : mm.Dy;
        GroupShift au = r.Shift(UiGroups.SystemAutosaveIcon);
        _autosave_dx_px = au.Hidden ? 0 : MinimapAnchor.UiPx(au.Dx, target);
        _autosave_dy_px = au.Hidden ? 0 : MinimapAnchor.UiPx(au.Dy, target);
        if (period <= 0f && key != _logged_anchor_key && !suppress_drag_log) {
            _logged_anchor_key = key;
            _logger.Info($"ui anchoring (FFX-2): spread {spread:0.###} (anchor {cfg.AnchorMode}), extent {ex:0.#}x{ey:0.#} UI units; " +
                         $"command {r.Shift(UiGroups.BattleCommand).Dx:0.#}, party_hp {r.Shift(UiGroups.BattlePartyHp).Dx:0.#}, " +
                         $"minimap (type {mm_type}) {_minimap_dx:0.#}" + (callbacks ? $"; {_layout.Count} layout callback(s)" : ""));
        }
        update_minimap_offset_x2(scene, target);
    }

    private static bool x2_menu_open() => *FhUtil.ptr_at<int>(X2_G_MENU_OPEN) != 0 || *FhUtil.ptr_at<int>(X2_G_PAUSE_ON) != 0;

    /// <summary>FFX-2 leaves scene+0xE758 uninitialised (0xCDCDCDCD) until the first field room sets minimap type 0..5.</summary>
    private static int x2_minimap_type(byte* scene) {
        if (scene == null) { return 0; }
        int t = *(int*)(scene + X2_SCENE_MINIMAP_TYPE);
        return (uint)t <= 5u ? t : 0;
    }

    /// <summary>graphicResize (0x00453900) leaves PostProcessManager+0xA8 (motion-blur / PreFrameBuffer target) at its
    ///     previous size; graphicResizeA8 (0x00453910) resizes it to SCENE_TARGET_W/H. Skipped while a menu is open so
    ///     the frozen PreFrameBuffer background is preserved.</summary>
    private void resize_x2_target_a8(byte* scene) {
        if (scene == null || *(byte**)(scene + X2_SCENE_POSTPROCESS) == null || x2_menu_open()) { return; }
        (_x2_graphic_resize_a8 ??= at<VoidFn>(X2_GRAPHIC_RESIZE_A8).fnptr!)();
    }

    // ---- FFX-2 minimap projection & scissor ----

    private Ffx2MinimapOffset minimap_offset_x2(byte* scene) => new(
        x2_minimap_type(scene),
        scene[X2_SCENE_MINIMAP_FLAG] != 0,
        *FhUtil.ptr_at<int>(X2_G_MM_OFF_X),
        *FhUtil.ptr_at<int>(X2_G_MM_OFF_Y),
        _minimap_dx, _minimap_dy);

    private void apply_minimap_offset_x2(byte* scene, SizeI target) {
        byte* cam = *(byte**)(scene + X2_SCENE_CAMERA_MINIMAP);
        if (cam == null) { return; }
        Ffx2MinimapOffset off = minimap_offset_x2(scene);
        *(float*)(cam + CAMERA_PROJ + 8 * 4) = Ffx2MinimapScissor.ProjM20(off.Type, off.OffX, UiMath.Widen(true, target), off.Dx);
        *(float*)(cam + CAMERA_PROJ + 9 * 4) = Ffx2MinimapScissor.TallProjM21(target, off.Type, off.Flag, off.OffY,
            Wide3DMath.TallScale(target), off.Dy);
        _x2_mm_offset_applied = off;
    }

    private void update_minimap_offset_x2(byte* scene, SizeI target) {
        update_autosave_icon(scene);
        if (scene == null || !_minimap_widened || minimap_offset_x2(scene) == _x2_mm_offset_applied) { return; }
        apply_minimap_offset_x2(scene, target);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_x2_mm_size(nint scene, nint target_tex) {
        int game = (_x2_mm_size_next ??= at<X2MmIntFn>(X2_MM_SIZE).chain_from(h_x2_mm_size).fnptr!)(scene, target_tex);
        if (!_ui_active || scene == 0) { return game; }
        byte* s = (byte*)scene;
        RectI band = Coordinates.Box16x9(_ui_target);
        return Ffx2MinimapScissor.Size(band.W, x2_minimap_type(s), s[X2_SCENE_MINIMAP_FLAG] != 0);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_x2_mm_x(nint scene, nint target_tex) {
        int game = (_x2_mm_x_next ??= at<X2MmIntFn>(X2_MM_X).chain_from(h_x2_mm_x).fnptr!)(scene, target_tex);
        if (!_ui_active || scene == 0) { return game; }
        byte* s = (byte*)scene;
        RectI band = Coordinates.Box16x9(_ui_target);
        int type = x2_minimap_type(s);
        return Ffx2MinimapScissor.X(band.W, band.X, type, *FhUtil.ptr_at<int>(X2_G_MM_OFF_X))
             + MinimapAnchor.ScissorPx(_minimap_dx, _ui_target);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_x2_mm_top(nint scene, nint target_tex) {
        int game = (_x2_mm_top_next ??= at<X2MmIntFn>(X2_MM_TOP).chain_from(h_x2_mm_top).fnptr!)(scene, target_tex);
        if (!_ui_active || scene == 0) { return game; }
        byte* s = (byte*)scene;
        int top = _ui_ky <= 1.0 ? game : Ffx2MinimapScissor.Top(_ui_target, x2_minimap_type(s),
            s[X2_SCENE_MINIMAP_FLAG] != 0, *FhUtil.ptr_at<int>(X2_G_MM_OFF_Y));
        return top + MinimapAnchor.ScissorPx(_minimap_dy, _ui_target);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_x2_mm_y(nint scene, nint target_tex) {
        int game = (_x2_mm_y_next ??= at<X2MmIntFn>(X2_MM_Y).chain_from(h_x2_mm_y).fnptr!)(scene, target_tex);
        if (!_ui_active || scene == 0) { return game; }
        RectI band = Coordinates.Box16x9(_ui_target);
        return Ffx2MinimapScissor.Y(band.W, x2_minimap_type((byte*)scene));
    }

    // ---- FFX-2 graphicGetScreenWH & full-screen FrameBuffer 3D effects ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_get_screen_wh(int* w, int* h) {
        (_x2_get_screen_wh_next ??= at<X2GetScreenWhFn>(X2_GET_SCREEN_WH).chain_from(h_x2_get_screen_wh).fnptr!)(w, h);
        if (_ui_active && _x2_full_wh_depth == 0 && !_x2_box.IsEmpty) {
            if (w != null) { *w = _x2_box.W; }
            if (h != null) { *h = _x2_box.H; }
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_fx_refract(nint a1, nint a2, nint a3, nint a4, nint a5, nint a6, nint a7, nint a8, nint a9, nint a10) {
        _x2_full_wh_depth++;
        try { (_x2_fx_refract_next ??= at<X2FxRefractFn>(X2_FX_REFRACT).chain_from(h_x2_fx_refract).fnptr!)(a1, a2, a3, a4, a5, a6, a7, a8, a9, a10); }
        finally { _x2_full_wh_depth--; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_fx_shatter1(int a1, int a2, int a3, nint a4, nint a5) {
        _x2_full_wh_depth++;
        try { (_x2_fx_shatter1_next ??= at<X2FxShatter1Fn>(X2_FX_SHATTER1).chain_from(h_x2_fx_shatter1).fnptr!)(a1, a2, a3, a4, a5); }
        finally { _x2_full_wh_depth--; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_fx_shatter2(int a1, nint a2, int a3, nint a4) {
        _x2_full_wh_depth++;
        try { (_x2_fx_shatter2_next ??= at<X2FxShatter2Fn>(X2_FX_SHATTER2).chain_from(h_x2_fx_shatter2).fnptr!)(a1, a2, a3, a4); }
        finally { _x2_full_wh_depth--; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_x2_fx_ripple(int a1, int a2, int a3, int a4, int a5, int a6, nint a7, nint a8, nint a9) {
        _x2_full_wh_depth++;
        try { return (_x2_fx_ripple_next ??= at<X2FxRippleFn>(X2_FX_RIPPLE).chain_from(h_x2_fx_ripple).fnptr!)(a1, a2, a3, a4, a5, a6, a7, a8, a9); }
        finally { _x2_full_wh_depth--; }
    }

    /// <summary>graphicProject3D 0x004535a0: already outputs [-appW/2..+appW/2, -appH/2..+appH/2], matching the widened
    ///     ortho cameras when target == window. Only rescale when custom aspect makes target != window.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private float h_x2_project(int* out_xy, nint p) {
        if (_hook_timing != 0) { _n_project++; }
        float inv_w = (_x2_project_next ??= at<X2ProjectFn>(X2_PROJECT_3D).chain_from(h_x2_project).fnptr!)(out_xy, p);
        if (_ui_active && _x2_full_wh_depth == 0 && out_xy != null && !_ui_target.IsEmpty) {
            byte* app = app_ptr();
            if (app != null) {
                SizeI win = app_client(app);
                if (win != _ui_target) {
                    out_xy[0] = Ffx2UiMath.ProjectScale(out_xy[0], win.W, _ui_target.W);
                    out_xy[1] = Ffx2UiMath.ProjectScale(out_xy[1], win.H, _ui_target.H);
                }
            }
        }
        return inv_w;
    }

    // ---- FFX-2 UI writers (box scoping + full-screen framebuffer/dim passthrough + anchoring) ----

    private static bool is_framebuffer_tex(nint name) {
        if ((nuint)name <= 0x10000) { return false; }
        byte* s = (byte*)name;
        // Fast check for "PreFrameBuffer" or "RealFrameBuffer" without allocating.
        if (s[0] == (byte)'P') {
            ReadOnlySpan<byte> pre = "PreFrameBuffer"u8;
            return new ReadOnlySpan<byte>(s, pre.Length).SequenceEqual(pre);
        }
        if (s[0] == (byte)'R') {
            ReadOnlySpan<byte> real = "RealFrameBuffer"u8;
            return new ReadOnlySpan<byte>(s, real.Length).SequenceEqual(real);
        }
        return false;
    }

    private bool begin_x2_box_scope(out byte* scene, out int saved_w, out int saved_h) {
        scene = null; saved_w = 0; saved_h = 0;
        if (!_ui_active || _x2_box.IsEmpty) { return false; }
        scene = *(byte**)FhUtil.ptr_at<nint>(X2_G_SCENE);
        if (scene == null) { return false; }
        saved_w = *(int*)(scene + X2_SCENE_TARGET_W);
        saved_h = *(int*)(scene + X2_SCENE_TARGET_H);
        if (saved_w == _x2_box.W && saved_h == _x2_box.H) { return false; }
        *(int*)(scene + X2_SCENE_TARGET_W) = _x2_box.W;
        *(int*)(scene + X2_SCENE_TARGET_H) = _x2_box.H;
        return true;
    }

    private static void end_x2_box_scope(bool swapped, byte* scene, int saved_w, int saved_h) {
        if (swapped && scene != null) {
            *(int*)(scene + X2_SCENE_TARGET_W) = saved_w;
            *(int*)(scene + X2_SCENE_TARGET_H) = saved_h;
        }
    }

    private bool should_capture_x2(out int g) {
        g = NO_GROUP;
        if (!_any_shift && !_ui_active && !_measure_ui) { return false; }
        g = current_group();
        return g != NO_GROUP && (_measure_ui || _ui_active || !_shifts[g].IsIdentity);
    }

    private void end_capture_x2(int g, WriterCapture outer, int expected_verts = 4) {
        WriterCapture c = _cap;
        _cap = outer;
        int* h = (int*)c.Header;
        if (h == null) { return; }
        int count_after = h[1];
        if (c.Before < 0 || count_after != c.Before + expected_verts) { return; }
        float* v = (float*)h[3];
        if (v == null) { return; }
        int first = c.Before;
        float half_w = _x2_box.IsEmpty ? 960f : _x2_box.W * 0.5f;
        float half_h = _x2_box.IsEmpty ? 540f : _x2_box.H * 0.5f;
        float ppu = _x2_ppu;
        GroupShift shift = Ffx2UiMath.ToOrthoPixels(_shifts[g], ppu);
        for (int q = 0; q < expected_verts; q += 4) {
            int vf = first + q;
            if (_measure_ui) { measure_tk(g, v + vf * 3); }
            if (g == _gid_minimap) {
                if (_ui_active) {
                    var uv = h[6] == 0 ? Span<float>.Empty : new Span<float>((float*)h[6] + vf * 2, 8);
                    var rgba = h[5] == 0 ? Span<float>.Empty : new Span<float>((float*)h[5] + vf * 4, 16);
                    Ffx2UiMath.PlaceGuideQuad(new Span<float>(v + vf * 3, 12), uv, rgba, half_w, half_h, _minimap_dx * ppu, _minimap_dy * ppu);
                }
                continue;
            }
            if (_ui_active) {
                var uv = h[6] == 0 ? Span<float>.Empty : new Span<float>((float*)h[6] + vf * 2, 8);
                var rgba = h[5] == 0 ? Span<float>.Empty : new Span<float>((float*)h[5] + vf * 4, 16);
                Ffx2UiMath.ClipStockQuad(new Span<float>(v + vf * 3, 12), uv, rgba, half_w, half_h);
            }
            if (!shift.IsIdentity) {
                WriterCaptureRules.Apply(new Span<float>(v, count_after * 3), vf, 4, shift);
            }
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui(UiElemRec90 rec, nint name, int ps2, int kind, int vkind) {
        if (_hook_timing != 0) { _n_ui_element++; }
        X2DrawUiElemFn orig = _x2_draw_ui_next ??= at<X2DrawUiElemFn>(X2_DRAW_UI_ELEMENT).chain_from(h_x2_draw_ui).fnptr!;
        int cur_g = current_group();
        bool full = is_framebuffer_tex(name)
            || (_fills_active && (cur_g == NO_GROUP || cur_g == _gid_menu_main) && Ffx2UiMath.IsFullScreenFlatFill(rec.X0, rec.Y0, rec.X1, rec.Y1, name, ps2, kind));
        byte* scene = null;
        int sw = 0, sh = 0, g = NO_GROUP;
        bool swapped = !full && begin_x2_box_scope(out scene, out sw, out sh);
        bool capture = !full && should_capture_x2(out g);
        WriterCapture outer = _cap;
        if (capture) { _cap = WriterCapture.ArmedEmpty; }
        try { orig(rec, name, ps2, kind, vkind); }
        finally {
            if (capture) { end_capture_x2(g, outer); }
            end_x2_box_scope(swapped, scene, sw, sh);
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui_alt1(UiElemRec90 rec, nint name, int ps2, int kind, int vkind) {
        if (_hook_timing != 0) { _n_ui_element++; }
        X2DrawUiElemFn orig = _x2_draw_ui_alt1_next ??= at<X2DrawUiElemFn>(X2_DRAW_UI_ALT1).chain_from(h_x2_draw_ui_alt1).fnptr!;
        bool full = is_framebuffer_tex(name)
            || (_fills_active && Ffx2UiMath.IsFullScreenFlatFill(rec.X0, rec.Y0, rec.X1, rec.Y1, name, ps2, kind));
        byte* scene = null;
        int sw = 0, sh = 0, g = NO_GROUP;
        bool swapped = !full && begin_x2_box_scope(out scene, out sw, out sh);
        bool capture = !full && should_capture_x2(out g);
        WriterCapture outer = _cap;
        if (capture) { _cap = WriterCapture.ArmedEmpty; }
        try { orig(rec, name, ps2, kind, vkind); }
        finally {
            if (capture) { end_capture_x2(g, outer); }
            end_x2_box_scope(swapped, scene, sw, sh);
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui_alt2(UiElemRec90 rec1, nint name, int ps2, int kind, UiElemRec90 rec2, int vkind) {
        X2DrawUiAlt2Fn orig = _x2_draw_ui_alt2_next ??= at<X2DrawUiAlt2Fn>(X2_DRAW_UI_ALT2).chain_from(h_x2_draw_ui_alt2).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        try { orig(rec1, name, ps2, kind, rec2, vkind); }
        finally { end_x2_box_scope(swapped, scene, sw, sh); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui_alt0(int x, int y, float* out_x, float* out_y) {
        X2DrawUiAlt0Fn orig = _x2_draw_ui_alt0_next ??= at<X2DrawUiAlt0Fn>(X2_DRAW_UI_ALT0).chain_from(h_x2_draw_ui_alt0).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        try { orig(x, y, out_x, out_y); }
        finally { end_x2_box_scope(swapped, scene, sw, sh); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_font_draw(nint rec, nint name, float x, float y, int slot) {
        if (_hook_timing != 0) { _n_font_draw++; }
        FontDrawFn orig = _x2_font_draw_next ??= at<FontDrawFn>(X2_FONT_DRAW).chain_from(h_x2_font_draw).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        bool capture = should_capture_x2(out int g);
        WriterCapture outer = _cap;
        if (capture) { _cap = WriterCapture.ArmedEmpty; }
        try { orig(rec, name, x, y, slot); }
        finally {
            if (capture) { end_capture_x2(g, outer); }
            end_x2_box_scope(swapped, scene, sw, sh);
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_font_draw2(nint rec, nint name, nint xs, nint ys, int slot, int count) {
        if (_hook_timing != 0) { _n_font_draw++; }
        X2FontDraw2Fn orig = _x2_font_draw2_next ??= at<X2FontDraw2Fn>(X2_FONT_DRAW2).chain_from(h_x2_font_draw2).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        int g = NO_GROUP;
        bool capture = count > 0 && should_capture_x2(out g);
        WriterCapture outer = _cap;
        if (capture) { _cap = WriterCapture.ArmedEmpty; }
        try { orig(rec, name, xs, ys, slot, count); }
        finally {
            if (capture) { end_capture_x2(g, outer, count * 4); }
            end_x2_box_scope(swapped, scene, sw, sh);
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui_500f0(nint a1, nint a2, nint a3, nint a4, int a5, nint a6, int count) {
        X2DrawUi500f0Fn orig = _x2_draw_ui_500f0_next ??= at<X2DrawUi500f0Fn>(X2_DRAW_UI_500F0).chain_from(h_x2_draw_ui_500f0).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        try { orig(a1, a2, a3, a4, a5, a6, count); }
        finally { end_x2_box_scope(swapped, scene, sw, sh); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_ui_50960(UiElemRec90 rec, nint name, int kind, nint mat) {
        X2DrawUi50960Fn orig = _x2_draw_ui_50960_next ??= at<X2DrawUi50960Fn>(X2_DRAW_UI_50960).chain_from(h_x2_draw_ui_50960).fnptr!;
        bool swapped = begin_x2_box_scope(out byte* scene, out int sw, out int sh);
        bool capture = should_capture_x2(out int g);
        WriterCapture outer = _cap;
        if (capture) { _cap = WriterCapture.ArmedEmpty; }
        try { orig(rec, name, kind, mat); }
        finally {
            if (capture) { end_capture_x2(g, outer); }
            end_x2_box_scope(swapped, scene, sw, sh);
        }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private nint h_x2_vtx_info(nint mgr, nint name, int kind, int flag, nint mat, int count) {
        if (_hook_timing != 0) { _n_vertex_info++; }
        X2VertexInfoFn orig = _x2_vtx_info_next ??= at<X2VertexInfoFn>(X2_MENU_VERTEX_INFO).chain_from(h_x2_vtx_info).fnptr!;
        nint rec = orig(mgr, name, kind, flag, mat, count);
        if (_cap.Armed && (nuint)rec > 0x10000) {
            int* hdr = *(int**)((byte*)rec + 0x88);
            if (hdr != null) { _cap = _cap.Took((nint)hdr, hdr[1]); }
        }
        return rec;
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private nint h_x2_pause_vtx(nint mgr, nint name, int kind) {
        X2PauseVtxFn orig = _x2_pause_vtx_next ??= at<X2PauseVtxFn>(X2_PAUSE_VERTEX_INFO).chain_from(h_x2_pause_vtx).fnptr!;
        nint rec = orig(mgr, name, kind);
        if (_cap.Armed && (nuint)rec > 0x10000) {
            int* hdr = *(int**)((byte*)rec + 0x88);
            if (hdr != null) { _cap = _cap.Took((nint)hdr, hdr[1]); }
        }
        return rec;
    }

    // ---- FFX-2 UI group hooks ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_mm_guide(int a, nint b, int c, nint d) {
        push(_gid_minimap);
        try { (_x2_mm_guide_next ??= at<X2MinimapGuideFn>(X2_MM_GUIDE_DRAW).chain_from(h_x2_mm_guide).fnptr!)(a, b, c, d); }
        finally { pop(); }
    }

    /// <summary>FUN_00756670 draws the 3D-projected target cursor from inside BTL_CMD_MENU's target-select window
    ///     (0x00752b40): push NO_GROUP so it keeps its 3D screen position without inheriting BattleCommand's shift or
    ///     16:9 stock clip.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_btl_target_cur(int target_idx) {
        push(NO_GROUP);
        try { (_x2_btl_target_cur_next ??= at<X2BtlTargetCurFn>(X2_BTL_TARGET_CUR).chain_from(h_x2_btl_target_cur).fnptr!)(target_idx); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_btl_party() {
        push(_gid_btl_party);
        try { (_x2_btl_party_next ??= at<VoidFn>(X2_BTL_PARTY_HP).chain_from(h_x2_btl_party).fnptr!)(); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_btl_cmd() {
        push(_gid_command);
        try { (_x2_btl_cmd_next ??= at<VoidFn>(X2_BTL_CMD_MENU).chain_from(h_x2_btl_cmd).fnptr!)(); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_btl_hdr() {
        push(_gid_command);
        try { (_x2_btl_hdr_next ??= at<VoidFn>(X2_BTL_CMD_HDR).chain_from(h_x2_btl_hdr).fnptr!)(); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_btl_info() {
        push(_gid_btl_info);
        try { (_x2_btl_info_next ??= at<VoidFn>(X2_BTL_INFO_BAR).chain_from(h_x2_btl_info).fnptr!)(); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_menu_main(uint flags) {
        push(_gid_menu_main);
        try { (_x2_menu_main_next ??= at<X2MenuMainFn>(X2_MENU_MAIN).chain_from(h_x2_menu_main).fnptr!)(flags); }
        finally { pop(); }
    }

    // ---- FFX-2 flashback / dream filter ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_x2_draw_dream() {
        push(NO_GROUP);
        try {
            double k = _ui_k, ky = _ui_ky;
            bool wide = _fills_active && (k > 1.0 || ky > 1.0) && set_dream_alphas_x2(true);
            if (!wide) { set_dream_alphas_x2(false); restore_dream_stock_x2(); }
            (_x2_dream_draw_next ??= at<VoidFn>(X2_DRAW_DREAM).chain_from(h_x2_draw_dream).fnptr!)();
            if (!wide || *FhUtil.ptr_at<int>(X2_G_PAUSE_ON) != 0) { return; }
            int level = *FhUtil.ptr_at<int>(X2_G_DREAM_LEVEL);
            float fade = *FhUtil.ptr_at<float>(X2_G_DREAM_FADE);
            if (!Ffx2Dream.Draws(level, *FhUtil.ptr_at<int>(X2_G_DREAM_FLAG), fade)) { return; }
            bool gated = Ffx2Dream.Gated(level);
            int noise_a = Ffx2Dream.Alpha(Ffx2Dream.NOISE_BYTE, gated, fade);
            int sepia_a = Ffx2Dream.Alpha(Ffx2Dream.SEPIA_BYTE, gated, fade);
            int vign_a = Ffx2Dream.Alpha(Ffx2Dream.VIGNETTE_BYTE, gated, fade);
            _x2_dream_stock.Save(dream_rec_x2(0), dream_rec_x2(1), dream_rec_x2(2), noise_a, vign_a, sepia_a);
            nint noise = *FhUtil.ptr_at<nint>(X2_DREAM_TEX_NOISE), vign = *FhUtil.ptr_at<nint>(X2_DREAM_TEX_VIGN);
            Ffx2Dream.Widen(dream_rec_x2(0), noise_a, k, ky, tiled: true);
            Ffx2Dream.Widen(dream_rec_x2(2), sepia_a, k, ky, tiled: false);
            Ffx2Dream.Widen(dream_rec_x2(1), vign_a, k, ky, tiled: false);
            draw_ui_record_x2(X2_DREAM_REC_NOISE, noise);
            draw_ui_record_x2(X2_DREAM_REC_SEPIA, 0);
            draw_ui_record_x2(X2_DREAM_REC_VIGN, vign);
            if (*FhUtil.ptr_at<ushort>(X2_G_SPARK_COUNTER) == 1) {
                nint* dirt = FhUtil.ptr_at<nint>(X2_DREAM_TEX_DIRT);
                float* rec = FhUtil.ptr_at<float>(X2_DREAM_REC_SPARK);
                int a = Ffx2Dream.Alpha(Ffx2Dream.SPARK_BYTE, gated, fade);
                _x2_dream_stock.SaveSpark(dream_rec_x2(3), a);
                for (int i = 0; i < 3; i++) {
                    float x = Dream.SparkX(_spark_rng.NextDouble(), k), y = Dream.TallY((float)(_spark_rng.NextDouble() * UiMath.PS2_H), ky);
                    rec[0] = x; rec[1] = y; rec[8] = x + Dream.SPARK; rec[9] = y + Dream.SPARK;
                    ((int*)rec)[7] = a; ((int*)rec)[15] = a;
                    draw_ui_record_x2(X2_DREAM_REC_SPARK, dirt[i]);
                }
            }
        }
        catch (Exception ex) { _logger.Error($"dream filter (FFX-2): {ex.Message}"); fills_failed(); set_dream_alphas_x2(false); restore_dream_stock_x2(); }
        finally { pop(); }
    }

    private static Span<float> dream_rec_x2(int i) => new(FhUtil.ptr_at<float>(X2_DREAM_RECS[i]), Ffx2Dream.REC_FLOATS);

    private void restore_dream_stock_x2() {
        if (_x2_dream_stock.Saved) { _x2_dream_stock.Restore(dream_rec_x2(0), dream_rec_x2(1), dream_rec_x2(2), dream_rec_x2(3)); }
    }

    private bool set_dream_alphas_x2(bool zero) {
        if (zero == _dream_zeroed) { return _dream_zeroed; }
        if (_cp_dream.Dead) { return false; }
        if (!_cp_dream.Intact()) {
            _logger.Error($"dream filter alphas (FFX-2) at 0x0044d2bf: unexpected bytes (imm {_cp_dream.ValueNow():X}); not patched");
            return false;
        }
        if (!_cp_dream.WriteInt(zero ? 0 : unchecked((int)Ffx2Dream.ALPHAS))) {
            _logger.Error("dream filter alphas (FFX-2): VirtualProtect failed; not patched");
            return false;
        }
        _dream_zeroed = zero;
        return zero;
    }

    private void draw_ui_record_x2(nint rec_off, nint tex) {
        UiElemRec90 rec = *FhUtil.ptr_at<UiElemRec90>(rec_off);
        (_x2_draw_ui_entry ??= at<X2DrawUiElemFn>(X2_DRAW_UI_ELEMENT).fnptr!)(rec, tex, 1, 0, 0);
    }
}
