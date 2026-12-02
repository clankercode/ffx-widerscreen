// xertrov.widerscreen step 4: the UI centred and unstretched in a wide target, and the full-screen fills.
// Pure maths: UiWide.Pure.cs. Every address: ff33 research/ffx/2026-12-02-widerscreen-step4.md (FFX.exe build
// 25501027, verified in Ghidra).
//
// fix.ui (default on; applies only while the applied policy is wide):
//   UI cameras: the Tk UI camera (scene +0xa84) and the 2D-VFX camera (+0x4fc), PCameraOrthographic objects that
//     PhyreScene_initScene 0x0065f450 sets to f32 16/9 once, get the target's aspect (aspect +0x150, then vtable slot 1
//     rebuilds the projection), so the 1920x1080 UI box keeps its pixel size and lands centred. Written from the game
//     thread (PreUpdate) whenever the wanted value differs; 16/9 is written back when not wide.
//   Minimap scissor: PhyreScene_getMinimapViewportSize/X/Y 0x0065e320/0x0065e3f0/0x0065e560 (thiscall scene, no stack
//     args) always chain (other mods' hooks run; the originals have no side effects); while active their result is
//     replaced by the same maths on the 16:9 box's width, X moved by the box's left edge.
//     getMinimapViewportTop 0x0065e4a0 calls Size directly (0x0065e51c), so it follows.
//   3D-anchored UI: PhyreScene_Project3DPointOntoScreen 0x006526a0 (thiscall scene; out, p, mode; ret 0xc; 1/w in
//     ST0) chains, then modes 0/1 get out.x scaled by the widen factor k = target aspect / 16:9. The return value is
//     a float in ST0: the hook returns it as float, which the .NET thiscall thunk leaves in ST0.
//     MsNumberDrawProcess 0x0079f660 (cdecl void; ff33.control's DamageNumberY hooks it too: either order works):
//     every shown actor's x (+0xF3C, +0xF44, +0xF4C) is biased right by B = 256 (k - 1) PS2 units (and +0xF4C
//     re-clamped to the widened screen), the two cull immediates at 0x0079f7f8 (counters) and 0x0079f947 (popups)
//     are raised by 2B (runtime patch through VirtualProtect, original bytes checked), the original runs, then the
//     records it appended (TOBtlSetDamageValue, i16 x at 0x0133f110 + 16 n) get B back and the actor fields are
//     restored in a finally. Numbers past the old edges are drawn instead of culled.
//     MsGetChrLimitBarFlag 0x00795250 (cdecl(u8 actor) -> flag; review M2): the enemy limit bar's own cull on P1's
//     x (PS2 x = trunc(x / 3.75 + 256), dropped when above 0x200 unsigned: cmp ebx at 0x00795389). While it runs,
//     P1 adds 3.75 B' UI units (B' = the side extent rounded up to a multiple of 4), the imm32 at 0x0079538b is
//     raised by 2 B' (same patch rules as above), and the x it stores at +0xF54 gets B' back (a sentinel tells an
//     early return, which stores nothing; -0x200 = behind stays).
// fix.fills (default on; also needs fix.ui; applies only while active):
//   Flat dims: DrawBlackBackGround 0x008db870 and TODrawAlphaBG 0x008f3a50 (cdecl) chain, then draw the same quads
//     again over the side strips (-e..0 and 512..512+e PS2 units, e = 256 (k - 1)) with the same colour, alpha and
//     kind, so the dim covers the window with the game's own blend. The shared f32 512.0 at 0x00b41d9c is not touched.
//   Textured menu backgrounds: TODrawMenuBG 0x008f5c10 / TODrawMenuBGC2 0x008f5c60 chain (the art stays centred and
//     unstretched), then each side strip gets the art's outer UI-free band stretched over it, blurred (9 taps, a
//     running mean: tap i at alpha 0x80/i) and darkened (tap rgb 0x5A: x 0.70 measured, the "Blurred" mockup's
//     factor); while the art fades, the tap weights make the strip f x mean + (1 - f) x what is under it (review
//     L2). Drawn through the game's own TOMkpShapeXYWHUVC2 0x00903ee0 with the art's sheet (-2), with the Tk menu
//     scissor (g_TkMenuScissorOn 0x018716d0, box 0..512) off around those draws.
//   Esc (Iggy) backdrop: drawn by Iggy inside its 16:9 rect; the strips beside it get black at alpha 0.75 (the measured
//     backdrop at the box edge) through the ImGui background draw list while graphicIsEscMenuActive 0x0063da80 holds.
//   Flashback / dream filter (review L4; Max: a translucent filter covers 100 % of the target): graphicDrawDream
//     0x0063df70 (cdecl; tail-called by recallSceneEffect 0x00822580 / recallSceneEffect2 0x00822620 from
//     drawDreamEffect 0x008223a0 while g_DreamPhase 0x012fb8f4 == 5). While the fills apply, the layers' alpha
//     imm32 at 0x0063df89 (0x5ac81e6e) is 0 (runtime patch, original bytes checked) so the game's box-sized draws are
//     invisible; after the call its saved records (grain 0x00ccb508, sepia 0x00ccb638, vignette 0x00ccb5a0) are
//     widened in place by k about the centre (grain u span x k, vignette stretched) with the alphas the game would
//     have used, and drawn; on spark frames three sparks at their size spread over the window. The pause branch
//     draws the saved (widened) records as they are.
//   The FMV pause background stays pillarboxed (movies are pillarboxed by the policy).
//
// Dependency-only mode, fix.ui off or a 16:9 picture: every hook only chains, the cameras hold the game's 16/9 and the
// cull immediates their original bytes.

using System.Numerics;
using Hexa.NET.ImGui;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    // ---- addresses (offsets = VA - 0x400000) ----
    private const nint OFF_MM_SIZE         = 0x25E320; // 0x0065e320 PhyreScene_getMinimapViewportSize, thiscall(scene)
    private const nint OFF_MM_X            = 0x25E3F0; // 0x0065e3f0 PhyreScene_getMinimapViewportX
    private const nint OFF_MM_TOP          = 0x25E4A0; // 0x0065e4a0 PhyreScene_getMinimapViewportTop, thiscall(scene) -> int
    private const nint OFF_MM_Y            = 0x25E560; // 0x0065e560 PhyreScene_getMinimapViewportY
    private const nint OFF_PROJECT_3D      = 0x2526A0; // 0x006526a0 PhyreScene_Project3DPointOntoScreen
    private const nint OFF_MS_NUMBER_DRAW  = 0x39F660; // 0x0079f660 MsNumberDrawProcess, cdecl()
    private const nint OFF_DRAW_BLACK_BG   = 0x4DB870; // 0x008db870 DrawBlackBackGround, cdecl()
    private const nint OFF_DRAW_ALPHA_BG   = 0x4F3A50; // 0x008f3a50 TODrawAlphaBG, cdecl(u8 alpha)
    private const nint OFF_DRAW_MENU_BG    = 0x4F5C10; // 0x008f5c10 TODrawMenuBG, cdecl()
    private const nint OFF_DRAW_MENU_BGC2  = 0x4F5C60; // 0x008f5c60 TODrawMenuBGC2, cdecl(c0, c1)
    private const nint OFF_DRAW_UI_ELEMENT = 0x23EEE0; // 0x0063eee0 graphicDrawUIElement, cdecl(quad, name, ps2, kind, vkind)
    private const nint OFF_GET_ABMAP       = 0x241060; // 0x00641060 graphicGetAbmap, cdecl() -> 1 while the grid is up
    private const nint OFF_IS_ESC_MENU     = 0x23DA80; // 0x0063da80 graphicIsEscMenuActive, cdecl() -> int
    private const nint OFF_CULL_COUNTER_Y = 0x39F802;  // 0079f801 cmp eax, 0x1b1 / ja
    private const nint OFF_CULL_POPUP_Y   = 0x39F957;  // 0079f955 cmp edi, 0x1a0 / jg
    private const nint OFF_DRAW_DAMAGE     = 0x493290; // 0x00893290 TOBtlDrawDamageValue2, cdecl()
    private const nint OFF_DRAW_ENEMY_LIMIT = 0x4933C0; // 008933c0 TOBtlDrawEnemyLimit, cdecl()
    private const nint OFF_TK_SCISSOR_BOX = 0x14716F8; // 0x018716f8 four f32 scissor edges
    private const nint OFF_TK_SCISSOR = 0x4FDEE0;     // 008fdee0 TOMakePktScissor, cdecl(x0,y0,x1,y1)
    private const nint OFF_CULL_COUNTER    = 0x39F7F8; // 0x0079f7f8: imm32 of cmp eax, 0x209 (3d 09 02 00 00 at 0x0079f7f7)
    private const nint OFF_CULL_POPUP      = 0x39F947; // 0x0079f947: imm32 of cmp ebx, 0x200 (81 fb 00 02 00 00 at 0x0079f945)
    private const nint OFF_LIMIT_BAR_FLAG  = 0x395250; // 0x00795250 MsGetChrLimitBarFlag, cdecl(u8 actor) -> int flag
    private const nint OFF_CULL_LIMIT_BAR  = 0x39538B; // 0x0079538b: imm32 of cmp ebx, 0x200 (81 fb 00 02 00 00 at 0x00795389, then ja)
    private const nint OFF_DMG_REC_COUNT   = 0xF3F108; // 0x0133f108 i16 TOBtlSetDamageValue record count
    private const nint OFF_DMG_REC_LIST    = 0xF3F110; // 0x0133f110 16-byte records, i16 x first
    private const nint OFF_DRAW_DREAM      = 0x23DF70; // 0x0063df70 graphicDrawDream, cdecl() (L4)
    private const nint OFF_DREAM_ALPHAS    = 0x23DF89; // 0x0063df89: imm32 of mov [ebp-0x270], 0x5ac81e6e (c7 85 90 fd ff ff at 0x0063df83)
    private const nint OFF_SCENARIO_FLAG   = 0x387360; // 0x00787360 getScenerioFlag, cdecl() -> u16
    private const nint OFF_G_MAP_ID        = 0xF30844; // 0x01330844 g_GraphicMapId (i32)
    private const nint OFF_G_DREAM_LEVEL   = 0x8496D0; // 0x00c496d0 dream level (i32)
    private const nint OFF_G_DREAM_FLAG    = 0xEFFAE8; // 0x012ffae8 draw flag (i32)
    private const nint OFF_G_DREAM_FADE    = 0xEFFAF4; // 0x012ffaf4 fade (f32, 1.0 = invisible)
    private const nint OFF_G_PAUSE_ON      = 0xF40828; // 0x01340828 g_PauseOn (i32)
    private const nint OFF_G_SPARK_COUNTER = 0x8CB46C; // 0x00ccb46c u16, 1 right after a spark frame
    private const nint OFF_DREAM_REC_SPARK = 0x8CB470; // 0x00ccb470 the last spark drawn (0x98 bytes)
    private const nint OFF_DREAM_REC_NOISE = 0x8CB508; // 0x00ccb508 the grain quad
    private const nint OFF_DREAM_REC_VIGN  = 0x8CB5A0; // 0x00ccb5a0 the vignette quad
    private const nint OFF_DREAM_REC_SEPIA = 0x8CB638; // 0x00ccb638 the flat sepia quad
    private const nint OFF_DREAM_TEX_DIRT  = 0x859EBC; // 0x00c59ebc g_DreamMapTextureNames[3] (dirt01..03)
    private const nint OFF_DREAM_TEX_NOISE = 0x859EC8; // 0x00c59ec8 Noise.dds name
    private const nint OFF_DREAM_TEX_VIGN  = 0x859ECC; // 0x00c59ecc Vignette.dds name

    private const int SCENE_UI_CAMERA = 0xA84, SCENE_VFX2D_CAMERA = 0x4FC;  // embedded PCameraOrthographic
    private const int SCENE_BLITZ = 0x0, SCENE_MINIMAP_TYPE = 0x74;
    private const int CAMERA_PROJ = 0x34;                   // the camera's projection matrix (row-major, row vectors)
    private const int CHR_SIZE = 0xF90, CHR_COUNT = 0x1F, CHR_SHOWN = 0x10;
    private const int CHR_TARGET_Y = 0xF40, CHR_NUMBER_Y = 0xF48, CHR_NUMBER_Y_CLAMP = 0xF50, CHR_LIMIT_BAR_Y = 0xF58;
    private const int CHR_TARGET_X = 0xF3C, CHR_NUMBER_X = 0xF44, CHR_NUMBER_X_CLAMP = 0xF4C, CHR_LIMIT_BAR_X = 0xF54;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int SceneIntFn(nint scene);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate float ProjectFn(nint scene, int* out_xy, nint p, int mode);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void AlphaBgFn(byte alpha);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void MenuBgC2Fn(uint c0, uint c1);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void DrawUiElementFn(float* quad, nint name, int ps2, int kind, int vkind);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int IntFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int LimitBarFlagFn(byte actor);

    // ---- state ----
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void TkScissorFn(int x0, int y0, int x1, int y1);

    private bool _scissor_enemy_limit;
    private bool _limit_capture_y;
    private int? _limit_unclipped_y;
    private int _cull_y_bias, _cull_y_applied;
    private bool _cull_y_ok = true;
    private bool _ui_hooks;                                 // every fix.ui hook installed (fills need theirs too)
    private bool _fill_hooks;
    private volatile bool _ui_active;                       // the UI fix applies now (hooks read it)
    private volatile bool _fills_active;
    private bool _fills_failed;                             // a fill draw threw: fills stay off until the game restarts (review L3)
    private double _ui_ky = 1.0;                            // target height / band height
    private double _ui_k = 1.0;                             // target aspect / 16:9 while active
    private int _cull_bias;                                 // PS2 units the damage-number cull is widened by each side
    private int _cull_applied;                              // the bias the immediates hold now (0 = original bytes)
    private bool _cull_patch_ok = true;                     // the original bytes matched at the first patch
    private int _bar_bias;                                  // review M2: PS2 units the limit-bar cull is widened by
    private int _bar_applied;                               // the bias its immediate holds now
    private bool _bar_patch_ok = true;
    private int _project_shift;                             // UI units h_project adds to x (inside MsGetChrLimitBarFlag)
    private float _ui_cam_written = Wide3DMath.SIXTEEN_BY_NINE_F32;  // the aspect last written to the UI cameras
    private SizeI _ui_target = SizeI.Zero;
    private bool _minimap_widened;                          // the minimap camera holds the target aspect + translation
    private bool _camera_failed;                            // widen_cameras threw once (logged once; step 4 re-review L3)
    private readonly int[] _num_saved = new int[CHR_COUNT * 6];
    // Step 6c: every hook's next link and every direct callee is resolved once, on first use, and kept in a field. The
    // per-call at<T>(..).chain_from(..) cost a module dictionary lookup, a lock and two dictionary lookups per hook
    // call; hooks cannot be added to a hooked function after init, so a chain never changes, and a callee's entry never
    // moves. GameSideAddressTests.every_hook_call_uses_a_cached_link keeps it so.
    private SceneIntFn? _mm_size_next, _mm_x_next, _mm_y_next;
    private ProjectFn? _project_next;
    private VoidFn? _number_draw_next, _black_bg_next, _menu_bg_next, _dream_draw_next;
    private LimitBarFlagFn? _limit_bar_flag_next;
    private AlphaBgFn? _alpha_bg_next;
    private MenuBgC2Fn? _menu_bgc2_next;
    private IntFn? _get_abmap, _scenario_flag, _is_esc_menu;          // not hooked here: the function's entry
    private Int1Fn? _shape_tex_name;                                 // not hooked here: the function's entry
    private DrawUiElementFn? _draw_ui_element_entry;                  // graphicDrawUIElement's entry (step 5 hooks it)
    // Publish the output and Iggy rect together to the render thread, only when they change.
    private sealed record EscBackdrop(RectI Output, RectI Iggy);
    private volatile EscBackdrop? _esc_backdrop;

    private void init_ui() {
        _ui_hooks = at<SceneIntFn>(OFF_MM_SIZE).hook(this, h_mm_size)
                 && at<SceneIntFn>(OFF_MM_X).hook(this, h_mm_x)
                 && at<SceneIntFn>(OFF_MM_Y).hook(this, h_mm_y)
                 && at<SceneIntFn>(OFF_MM_TOP).hook(this, h_mm_top)
                 && at<ProjectFn>(OFF_PROJECT_3D).hook(this, h_project)
                 && at<VoidFn>(OFF_MS_NUMBER_DRAW).hook(this, h_number_draw)
                 && at<VoidFn>(OFF_DRAW_DAMAGE).hook(this, h_draw_damage)
                 && at<LimitBarFlagFn>(OFF_LIMIT_BAR_FLAG).hook(this, h_limit_bar_flag)
                 && at<VoidFn>(OFF_DRAW_ENEMY_LIMIT).hook(this, h_draw_enemy_limit)
                 && at<TkScissorFn>(OFF_TK_SCISSOR).hook(this, h_tk_scissor);
        if (!_ui_hooks) { _logger.Error("could not queue the UI hooks; the UI stays stretched in wide scenes"); }
        _fill_hooks = at<VoidFn>(OFF_DRAW_BLACK_BG).hook(this, h_black_bg)
                   && at<AlphaBgFn>(OFF_DRAW_ALPHA_BG).hook(this, h_alpha_bg)
                   && at<VoidFn>(OFF_DRAW_MENU_BG).hook(this, h_menu_bg)
                   && at<MenuBgC2Fn>(OFF_DRAW_MENU_BGC2).hook(this, h_menu_bgc2)
                   && at<VoidFn>(OFF_DRAW_DREAM).hook(this, h_draw_dream);
        if (!_fill_hooks) { _logger.Error("could not queue the fill hooks; full-screen fills stay inside the 16:9 box"); }
        init_anchor();                                      // step 5 (WiderscreenModule.Anchor.cs)
    }

    private void check_ui_hooks() {
        string missing =
            (at<SceneIntFn>(OFF_MM_SIZE).chain_from(h_mm_size).fnptr != null ? "" : " getMinimapViewportSize 0x0065e320")
          + (at<SceneIntFn>(OFF_MM_X).chain_from(h_mm_x).fnptr != null ? "" : " getMinimapViewportX 0x0065e3f0")
          + (at<SceneIntFn>(OFF_MM_Y).chain_from(h_mm_y).fnptr != null ? "" : " getMinimapViewportY 0x0065e560")
          + (at<SceneIntFn>(OFF_MM_TOP).chain_from(h_mm_top).fnptr != null ? "" : " getMinimapViewportTop 0x0065e4a0")
          + (at<ProjectFn>(OFF_PROJECT_3D).chain_from(h_project).fnptr != null ? "" : " Project3DPointOntoScreen 0x006526a0")
          + (at<VoidFn>(OFF_MS_NUMBER_DRAW).chain_from(h_number_draw).fnptr != null ? "" : " MsNumberDrawProcess 0x0079f660")
          + (at<VoidFn>(OFF_DRAW_DAMAGE).chain_from(h_draw_damage).fnptr != null ? "" : " TOBtlDrawDamageValue2 0x00893290")
          + (at<LimitBarFlagFn>(OFF_LIMIT_BAR_FLAG).chain_from(h_limit_bar_flag).fnptr != null ? "" : " MsGetChrLimitBarFlag 0x00795250")
          + (at<VoidFn>(OFF_DRAW_ENEMY_LIMIT).chain_from(h_draw_enemy_limit).fnptr != null ? "" : " TOBtlDrawEnemyLimit 0x008933c0")
          + (at<TkScissorFn>(OFF_TK_SCISSOR).chain_from(h_tk_scissor).fnptr != null ? "" : " TOMakePktScissor 0x008fdee0");
        if (_ui_hooks && missing.Length != 0) {
            _ui_hooks = false;
            _logger.Error($"UI hooks not installed:{missing}; the UI stays stretched in wide scenes (fix.ui has no effect)");
        }
        string fills =
            (at<VoidFn>(OFF_DRAW_BLACK_BG).chain_from(h_black_bg).fnptr != null ? "" : " DrawBlackBackGround 0x008db870")
          + (at<AlphaBgFn>(OFF_DRAW_ALPHA_BG).chain_from(h_alpha_bg).fnptr != null ? "" : " TODrawAlphaBG 0x008f3a50")
          + (at<VoidFn>(OFF_DRAW_MENU_BG).chain_from(h_menu_bg).fnptr != null ? "" : " TODrawMenuBG 0x008f5c10")
          + (at<MenuBgC2Fn>(OFF_DRAW_MENU_BGC2).chain_from(h_menu_bgc2).fnptr != null ? "" : " TODrawMenuBGC2 0x008f5c60")
          + (at<VoidFn>(OFF_DRAW_DREAM).chain_from(h_draw_dream).fnptr != null ? "" : " graphicDrawDream 0x0063df70");
        if (_fill_hooks && fills.Length != 0) {
            _fill_hooks = false;
            _logger.Error($"fill hooks not installed:{fills}; full-screen fills stay inside the 16:9 box");
        }
        check_anchor_hooks();
    }

    // ---- game thread: per update ----

    /// <summary>Applies the UI state for this update: whether the fix is active, the cameras' aspect, the cull patch
    ///     and the Esc strips. Called from on_update after the policy step.</summary>
    private void update_ui(byte* scene, WsConfig cfg, SizeI target, ScreenLayout layout) {
        bool active = _ui_hooks && scene != null && UiMath.Active(cfg, expands_scene, target);
        double k = UiMath.Widen(active, target);
        _ui_k = k;
        _ui_ky = active ? Wide3DMath.TallScale(target) : 1.0;
        _ui_target = target;
        _cull_bias = active ? NumberCull.Bias(k) : 0;
        _bar_bias = active ? LimitBarCull.Bias(k) : 0;
        _ui_active = active;
        _fills_active = active && _fill_hooks && cfg.FixFills && !_fills_failed;
        if (scene != null) {
            set_ui_cameras(scene, UiMath.CameraAspect(active, target), UiMath.HalfHeight(_ui_ky));
            // review M1: the minimap camera follows the UI fix; on a flip (fix.ui toggled, first wide frame) set the
            // cameras again so it does not wait for the game's next camera set
            if (active != _minimap_widened && *FhUtil.ptr_at<byte>(OFF_G_SCENE_3D) != 0
                && *(int*)(scene + SCENE_SPLIT_SCREEN) != 1) {
                reapply_camera(scene);
            }
        }
        update_anchor(scene, cfg, target, active, layout);  // step 5: group shifts (WiderscreenModule.Anchor.cs)
        apply_cull_patch(_cull_bias);
        _cull_y_bias = UiMath.VerticalExtentPs2Ceil(_ui_ky);
        apply_cull_y_patch(_cull_y_bias);
        apply_bar_patch(_bar_bias);
        if (!_fills_active) { set_dream_alphas(false); restore_dream_stock(); }   // the game's own draws back whenever the fills stop
        update_esc_strips();
    }

    /// <summary>Writes <paramref name="aspect"/> into both UI cameras when either holds another value (so a stock
    ///     camera at 16/9 is never touched while the fix is off).</summary>
    private void set_ui_cameras(byte* scene, float aspect, float half_height) {
        if (*(float*)(scene + SCENE_UI_CAMERA + CAMERA_ASPECT) == aspect
            && *(float*)(scene + SCENE_VFX2D_CAMERA + CAMERA_ASPECT) == aspect
            && *(float*)(scene + SCENE_UI_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) == half_height
            && *(float*)(scene + SCENE_VFX2D_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) == half_height) { return; }
        *(float*)(scene + SCENE_UI_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) = half_height;
        *(float*)(scene + SCENE_VFX2D_CAMERA + CAMERA_FOV_OR_HALF_HEIGHT) = half_height;
        set_camera_aspect(scene + SCENE_UI_CAMERA, aspect);     // PCameraOrthographic_updateProjection 0x00455fe0
        set_camera_aspect(scene + SCENE_VFX2D_CAMERA, aspect);
        if (aspect != _ui_cam_written) {
            _logger.Info($"UI cameras: aspect {aspect:0.######} ({(_ui_active ? $"centred 16:9 box, k {_ui_k:0.####}" : "stock 16:9")})");
        }
        _ui_cam_written = aspect;
    }

    /// <summary>Whether the UI fix applies for this scene target now (the same inputs update_ui uses; callable from
    ///     the camera hook, which can run before update_ui in the same update).</summary>
    private bool ui_active_now(byte* scene, SizeI target) =>
        _ui_hooks && scene != null && UiMath.Active(_cfg, expands_scene, target);

    /// <summary>The minimap content's clip translation (UiWide.Pure.cs MinimapContent; step 5 adds the anchored
    ///     shift, Anchoring.Pure.cs MinimapAnchor): projection entry [2][0] of the minimap camera, written right after
    ///     its projection is rebuilt (widen_cameras, while the UI fix applies) and when the shift changes while the
    ///     camera holds the widened projection (update_minimap_offset). The rebuild itself puts 0 back, so nothing
    ///     needs undoing when the fix stops.</summary>
    private void apply_minimap_offset(byte* scene, SizeI target) {
        byte* cam = *(byte**)(scene + SCENE_CAMERA_MINIMAP);
        if (cam == null) { return; }
        MinimapOffset offset = minimap_offset(scene);
        *(float*)(cam + CAMERA_PROJ + 8 * 4) = MinimapAnchor.ProjM20(offset.Type, offset.Blitz, UiMath.Widen(true, target), offset.Dx);
        *(float*)(cam + CAMERA_PROJ + 9 * 4) = MinimapAnchor.TallProjM21(target, offset.Type, offset.Blitz,
            Wide3DMath.TallScale(target), offset.Dy);
        _minimap_offset_applied = offset;
    }

    private MinimapOffset minimap_offset(byte* scene) =>
        new(*(int*)(scene + SCENE_MINIMAP_TYPE), scene[SCENE_BLITZ] != 0, _minimap_dx, _minimap_dy);

    /// <summary>Writes the two cull immediates for <paramref name="bias"/> (0 = the original values). Before every
    ///     write the immediates and their opcodes must hold what this mod last left there (the originals at first),
    ///     else nothing is written and the patch stays off (another mod changed them).</summary>
    private void apply_cull_patch(int bias) {
        int have = Math.Max(_cull_applied, 0);
        if (bias == have || !_cull_patch_ok) { _cull_applied = have; return; }
        int* counter = FhUtil.ptr_at<int>(OFF_CULL_COUNTER);
        int* popup = FhUtil.ptr_at<int>(OFF_CULL_POPUP);
        if (*counter != NumberCull.CounterImm(have) || *popup != NumberCull.PopupImm(have)
            || *((byte*)counter - 1) != 0x3D || *((byte*)popup - 2) != 0x81 || *((byte*)popup - 1) != 0xFB) {
            _cull_patch_ok = false;
            _logger.Error($"damage-number cull at 0x0079f7f7/0x0079f945: unexpected bytes (imm {*counter:X}, {*popup:X}); " +
                          "not patched (another mod changed it?); numbers past the old edges stay culled");
            return;
        }
        if (!write_code_int(counter, NumberCull.CounterImm(bias)) || !write_code_int(popup, NumberCull.PopupImm(bias))) {
            _cull_patch_ok = false;
            _logger.Error("damage-number cull: VirtualProtect failed; not patched");
            return;
        }
        _cull_applied = bias;
        _logger.Info($"damage-number cull: widened by {bias} PS2 units each side (imm counter {NumberCull.CounterImm(bias):X}, popup {NumberCull.PopupImm(bias):X})");
    }

    private void apply_cull_y_patch(int bias) {
        if (bias == _cull_y_applied || !_cull_y_ok) { return; }
        int* counter = FhUtil.ptr_at<int>(OFF_CULL_COUNTER_Y);
        int* popup = FhUtil.ptr_at<int>(OFF_CULL_POPUP_Y);
        if (*counter != NumberCull.CounterYImm(_cull_y_applied) || *popup != NumberCull.PopupYImm(_cull_y_applied)
            || *((byte*)counter - 1) != 0x3D || *((byte*)counter + 4) != 0x77
            || *((byte*)popup - 2) != 0x81 || *((byte*)popup - 1) != 0xFF || *((byte*)popup + 4) != 0x7F) {
            _cull_y_ok = false;
            _logger.Error("damage-number Y cull: unexpected bytes at 0x0079f801/0x0079f955; not patched");
            return;
        }
        if (!write_code_int(counter, NumberCull.CounterYImm(bias))) { _cull_y_ok = false; return; }
        if (!write_code_int(popup, NumberCull.PopupYImm(bias))) {
            write_code_int(counter, NumberCull.CounterYImm(_cull_y_applied));
            _cull_y_ok = false;
            return;
        }
        _cull_y_applied = bias;
    }

    /// <summary>Review M2: the limit-bar cull immediate for <paramref name="bias"/> (0 = the original), checked against
    ///     what this mod last left there (the original at first) and the cmp ebx opcode bytes before every write.</summary>
    private void apply_bar_patch(int bias) {
        if (bias == _bar_applied || !_bar_patch_ok) { return; }
        int* imm = FhUtil.ptr_at<int>(OFF_CULL_LIMIT_BAR);
        if (*imm != LimitBarCull.Imm(_bar_applied) || *((byte*)imm - 2) != 0x81 || *((byte*)imm - 1) != 0xFB
            || *((byte*)imm + 4) != 0x77) {
            _bar_patch_ok = false;
            _logger.Error($"enemy limit-bar cull at 0x00795389: unexpected bytes (imm {*imm:X}); not patched " +
                          "(another mod changed it?); bars past the old edges stay hidden");
            return;
        }
        if (!write_code_int(imm, LimitBarCull.Imm(bias))) {
            _bar_patch_ok = false;
            _logger.Error("enemy limit-bar cull: VirtualProtect failed; not patched");
            return;
        }
        _bar_applied = bias;
        _logger.Info($"enemy limit-bar cull: widened by {bias} PS2 units each side (imm {LimitBarCull.Imm(bias):X})");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old_protect);
    [DllImport("kernel32.dll")] private static extern bool FlushInstructionCache(nint process, nint address, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    private const uint PAGE_EXECUTE_READWRITE = 0x40;

    /// <summary>One i32 in code: made writable, written, protection put back, instruction cache flushed.</summary>
    private static bool write_code_int(int* at, int value) {
        if (!VirtualProtect((nint)at, sizeof(int), PAGE_EXECUTE_READWRITE, out uint old)) { return false; }
        *at = value;
        VirtualProtect((nint)at, sizeof(int), old, out _);
        FlushInstructionCache(GetCurrentProcess(), (nint)at, sizeof(int));
        return true;
    }

    // ---- minimap scissor ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_mm_size(nint scene) {
        int game = (_mm_size_next ??= at<SceneIntFn>(OFF_MM_SIZE).chain_from(h_mm_size).fnptr!)(scene);   // always chained (review L5)
        if (!_ui_active || scene == 0) { return game; }
        (int w, _) = MinimapScissor.Box(_ui_target);
        return MinimapScissor.Size(w, *(byte*)(scene + SCENE_BLITZ) != 0);
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_mm_x(nint scene) {
        int game = (_mm_x_next ??= at<SceneIntFn>(OFF_MM_X).chain_from(h_mm_x).fnptr!)(scene);   // always chained (review L5)
        if (!_ui_active || scene == 0) { return game; }
        (int w, int left) = MinimapScissor.Box(_ui_target);
        return MinimapScissor.X(w, left, *(int*)(scene + SCENE_MINIMAP_TYPE), *(byte*)(scene + SCENE_BLITZ) != 0)
             + MinimapAnchor.ScissorPx(_minimap_dx, _ui_target);   // step 5: the anchored shift (0 at t = 0)
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_mm_y(nint scene) {
        int game = (_mm_y_next ??= at<SceneIntFn>(OFF_MM_Y).chain_from(h_mm_y).fnptr!)(scene);   // always chained (review L5)
        if (!_ui_active || scene == 0) { return game; }
        (int w, _) = MinimapScissor.Box(_ui_target);
        return MinimapScissor.Y(w, *(byte*)(scene + SCENE_BLITZ) != 0);
    }

    private SceneIntFn? _mm_top_next;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_mm_top(nint scene) {
        int game = (_mm_top_next ??= at<SceneIntFn>(OFF_MM_TOP).chain_from(h_mm_top).fnptr!)(scene);
        if (!_ui_active || scene == 0) { return game; }
        int top = _ui_ky <= 1.0 ? game : MinimapScissor.Top(_ui_target, *(int*)(scene + SCENE_MINIMAP_TYPE), *(byte*)scene != 0);
        return top + MinimapAnchor.ScissorPx(_minimap_dy, _ui_target);
    }

    // ---- 3D-anchored UI ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private float h_project(nint scene, int* out_xy, nint p, int mode) {
        if (_hook_timing != 0) { _n_project++; }
        float inv_w = (_project_next ??= at<ProjectFn>(OFF_PROJECT_3D).chain_from(h_project).fnptr!)(scene, out_xy, p, mode);
        if (_ui_active && mode != 2 && out_xy != null) {
            out_xy[0] = UiMath.ProjectX(out_xy[0], _ui_k) + _project_shift;
            out_xy[1] = UiMath.ProjectY(out_xy[1], _ui_ky);
            if (_limit_capture_y) {
                int y = LimitBarCull.Ps2Y(out_xy[1]);
                if (LimitBarCull.NeedsTallProxy(y, _cull_y_bias)) {
                    _limit_unclipped_y = y;
                    out_xy[1] = 0; // centre passes the stock Y guard; stock X and behind checks still run
                }
            }
        }
        return inv_w;
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_number_draw() {
        VoidFn orig = _number_draw_next ??= at<VoidFn>(OFF_MS_NUMBER_DRAW).chain_from(h_number_draw).fnptr!;
        int bias = _ui_active && _cull_applied == _cull_bias ? _cull_bias : 0;
        int y_bias = _ui_active && _cull_y_applied == _cull_y_bias ? _cull_y_bias : 0;
        byte* top = bias == 0 && y_bias == 0 ? null : chr_top();
        if (top == null) { orig(); return; }
        short* count = FhUtil.ptr_at<short>(OFF_DMG_REC_COUNT);
        int before = Math.Clamp((int)*count, 0, 63);
        for (int i = 0; i < CHR_COUNT; i++) {               // save all first: finally restores only saved values
            byte* c = top + i * CHR_SIZE;
            _num_saved[i * 6] = *(int*)(c + CHR_TARGET_X);
            _num_saved[i * 6 + 1] = *(int*)(c + CHR_NUMBER_X);
            _num_saved[i * 6 + 2] = *(int*)(c + CHR_NUMBER_X_CLAMP);
            _num_saved[i * 6 + 3] = *(int*)(c + CHR_TARGET_Y);
            _num_saved[i * 6 + 4] = *(int*)(c + CHR_NUMBER_Y);
            _num_saved[i * 6 + 5] = *(int*)(c + CHR_NUMBER_Y_CLAMP);
        }
        try {
            for (int i = 0; i < CHR_COUNT; i++) {
                byte* c = top + i * CHR_SIZE;
                if (c[CHR_SHOWN] == 0) { continue; }
                int tx = _num_saved[i * 6];
                if (tx != NumberCull.BEHIND) { *(int*)(c + CHR_TARGET_X) = tx + bias; }
                *(int*)(c + CHR_NUMBER_X) = _num_saved[i * 6 + 1] + bias;
                *(int*)(c + CHR_NUMBER_X_CLAMP) = NumberCull.ClampX(_num_saved[i * 6 + 1], bias) + bias;
                if (y_bias != 0) {
                    *(int*)(c + CHR_TARGET_Y) = _num_saved[i * 6 + 3] + y_bias;
                    *(int*)(c + CHR_NUMBER_Y) = _num_saved[i * 6 + 4] + y_bias;
                    *(int*)(c + CHR_NUMBER_Y_CLAMP) = NumberCull.ClampY(_num_saved[i * 6 + 4], y_bias) + y_bias;
                }
            }
            orig();
        }
        finally {
            for (int i = 0; i < CHR_COUNT; i++) {
                byte* c = top + i * CHR_SIZE;
                *(int*)(c + CHR_TARGET_X) = _num_saved[i * 6];
                *(int*)(c + CHR_NUMBER_X) = _num_saved[i * 6 + 1];
                *(int*)(c + CHR_NUMBER_X_CLAMP) = _num_saved[i * 6 + 2];
                if (y_bias != 0) {
                    *(int*)(c + CHR_TARGET_Y) = _num_saved[i * 6 + 3];
                    *(int*)(c + CHR_NUMBER_Y) = _num_saved[i * 6 + 4];
                    *(int*)(c + CHR_NUMBER_Y_CLAMP) = _num_saved[i * 6 + 5];
                }
            }
            // the records this call appended: x back into the 0..512 frame (the UI box), now reaching past it
            int after = Math.Clamp((int)*count, 0, 63);
            short* rec = (short*)FhUtil.ptr_at<byte>(OFF_DMG_REC_LIST);
            for (int n = before; n < after; n++) {
                rec[n * 8] = (short)(rec[n * 8] - bias);
                rec[n * 8 + 1] = (short)(rec[n * 8 + 1] - y_bias);
            }
        }
    }

    /// <summary>Review M2: MsGetChrLimitBarFlag with P1's x shifted right by the bias (only inside this call), its
    ///     cull bound widened by 2 x bias, and the x it stores at +0xF54 moved back into the 0..512 frame.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_limit_bar_flag(byte actor) {
        LimitBarFlagFn orig = _limit_bar_flag_next ??= at<LimitBarFlagFn>(OFF_LIMIT_BAR_FLAG).chain_from(h_limit_bar_flag).fnptr!;
        int bias = _ui_active && _bar_applied == _bar_bias ? _bar_bias : 0;
        if ((bias == 0 && _cull_y_bias == 0) || actor >= CHR_COUNT) { return orig(actor); }
        byte* top = chr_top();
        if (top == null) { return orig(actor); }
        int* bar_x = (int*)(top + actor * CHR_SIZE + CHR_LIMIT_BAR_X);
        int saved = *bar_x;
        *bar_x = LimitBarCull.SENTINEL;
        _project_shift = LimitBarCull.UiShift(bias);
        _limit_capture_y = _cull_y_bias != 0;
        _limit_unclipped_y = null;
        try {
            int shown = orig(actor);
            if (shown == 1 && _limit_unclipped_y is int y && *bar_x != LimitBarCull.SENTINEL) {
                *(float*)(top + actor * CHR_SIZE + CHR_LIMIT_BAR_Y) = BitConverter.Int32BitsToSingle(y); // FFX stores and reads the raw signed integer bits at +0xf58
            }
            return shown;
        }
        finally {
            _project_shift = 0;
            _limit_capture_y = false;
            _limit_unclipped_y = null;
            *bar_x = LimitBarCull.Unbias(*bar_x, saved, bias);
        }
    }

    private VoidFn? _draw_damage_next;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_draw_damage() {
        VoidFn orig = _draw_damage_next ??= at<VoidFn>(OFF_DRAW_DAMAGE).chain_from(h_draw_damage).fnptr!;
        if (!_ui_active || (_cull_bias == 0 && _cull_y_bias == 0) || *FhUtil.ptr_at<short>(OFF_DMG_REC_COUNT) <= 0) {
            orig();
            return;
        }
        // TODrawBtlWindow sets the stock box before the damage pass. The digit packet builder clips against it
        // before emitting geometry. Leave any other clip alone; keep the expansion out of later battle UI draws.
        float* box = FhUtil.ptr_at<float>(OFF_TK_SCISSOR_BOX);
        Ps2Rect inherited = new(box[0], box[1], box[2], box[3]);
        if (NumberCull.DamageClip(inherited, _cull_bias, _cull_y_bias) is not Ps2Rect widened) {
            orig();
            return;
        }
        box[0] = widened.X0; box[1] = widened.Y0; box[2] = widened.X1; box[3] = widened.Y1;
        try { orig(); }
        finally { box[0] = inherited.X0; box[1] = inherited.Y0; box[2] = inherited.X1; box[3] = inherited.Y1; }
    }

    private VoidFn? _draw_enemy_limit_next;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_draw_enemy_limit() {
        _scissor_enemy_limit = _ui_active;
        try { (_draw_enemy_limit_next ??= at<VoidFn>(OFF_DRAW_ENEMY_LIMIT).chain_from(h_draw_enemy_limit).fnptr!)(); }
        finally {
            // The original leaves a full-band scissor set for following unrelated passes; don't widen those.
            if (_scissor_enemy_limit) {
                float* box = FhUtil.ptr_at<float>(OFF_TK_SCISSOR_BOX);
                if (box[0] == -_cull_bias && box[2] == 512 + _cull_bias && box[1] == -_cull_y_bias && box[3] == 416 + _cull_y_bias) {
                    box[0] = 0; box[1] = 0; box[2] = 512; box[3] = 416;
                }
            }
            _scissor_enemy_limit = false;
        }
    }

    private TkScissorFn? _tk_scissor_next;

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_tk_scissor(int x0, int y0, int x1, int y1) {
        if (_hook_timing != 0) { _n_scissor++; }
        if (_scissor_enemy_limit && x0 == 0 && y0 == 0 && x1 == 512 && y1 == 416) {
            x0 -= _cull_bias; x1 += _cull_bias;
            y0 -= _cull_y_bias; y1 += _cull_y_bias;
        }
        (_tk_scissor_next ??= at<TkScissorFn>(OFF_TK_SCISSOR).chain_from(h_tk_scissor).fnptr!)(x0, y0, x1, y1);
    }

    /// <summary>The battle actor table (0x1f actors of 0xF90): Fahrenheit's Globals.Battle.player_characters, the
    ///     pointer at 0x011334d4 that MsGetChr 0x00794020 reads (review L6).</summary>
    private static byte* chr_top() => (byte*)Fahrenheit.FFX.Globals.Battle.player_characters;

    // ---- flat dims ----

    /// <summary>A fill draw threw (logged by the caller): latch the fills off so the error is not logged every frame.</summary>
    private void fills_failed() {
        _fills_failed = true;
        _fills_active = false;
        _esc_backdrop = null;
        _logger.Error("full-screen fills turned off after the error above (restart the game to retry)");
    }

    /// <summary>The PS2 side extent while the fills apply, 0 otherwise (also 0 while the sphere grid draws: its UI
    ///     goes through graphicDrawUIAbmapElement with its own camera).</summary>
    private (float X, float Y) fill_extent() => !_fills_active || (_get_abmap ??= at<IntFn>(OFF_GET_ABMAP).fnptr!)() == 1
        ? (0f, 0f) : (UiMath.SideExtentPs2Ceil(_ui_k), UiMath.VerticalExtentPs2Ceil(_ui_ky));

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_black_bg() {
        push(NO_GROUP);                                    // L8: fills draw outside every group
        try { black_bg(); } finally { pop(); }
    }

    private void black_bg() {
        (_black_bg_next ??= at<VoidFn>(OFF_DRAW_BLACK_BG).chain_from(h_black_bg).fnptr!)();
        var (extent_x, ey) = fill_extent();
        if (extent_x <= 0 && ey <= 0) { return; }
        try {
            (Ps2Rect l, Ps2Rect r) = ey > 0 ? Fills.VerticalStrips(ey) : Fills.Sides(extent_x, 0f, UiMath.PS2_H);
            draw_flat(l, 0x80, 0x80, 0);
            draw_flat(r, 0x80, 0x80, 0);
        }
        catch (Exception ex) { _logger.Error($"black_bg: {ex.Message}"); fills_failed(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_alpha_bg(byte alpha) {
        push(NO_GROUP);                                    // L8: fills draw outside every group
        try { alpha_bg(alpha); } finally { pop(); }
    }

    private void alpha_bg(byte alpha) {
        (_alpha_bg_next ??= at<AlphaBgFn>(OFF_DRAW_ALPHA_BG).chain_from(h_alpha_bg).fnptr!)(alpha);
        var (extent_x, ey) = fill_extent();
        if (extent_x <= 0 && ey <= 0) { return; }
        try {
            if (ey > 0f) {
                var (top, bottom) = Fills.VerticalStrips(ey);
                draw_flat(top, alpha, alpha, 2);
                draw_flat(bottom, alpha, alpha, 2);
                return;
            }
            foreach (DimBand b in Fills.AlphaBgBands(alpha)) {
                (Ps2Rect l, Ps2Rect r) = Fills.Sides(extent_x, b.Y0, b.Y1);
                draw_flat(l, b.Alpha0, b.Alpha1, 2);
                draw_flat(r, b.Alpha0, b.Alpha1, 2);
            }
        }
        catch (Exception ex) { _logger.Error($"alpha_bg: {ex.Message}"); fills_failed(); }
    }

    /// <summary>One black NoTexture quad in PS2 units, colours black with alphas a0 (record colour 0) and a1 (colour
    ///     1), drawn as the dimmers draw theirs: graphicDrawUIElement(quad, 0, 1, kind, 0). The record is the
    ///     0x98-byte element layout (x0, y0, u0, v0 at +0; colour 0 at +0x10; x1, y1, u1, v1 at +0x20; colour 1 at
    ///     +0x30; +0x80 = 1000 as TODrawAlphaBG sets it), zeroed first.</summary>
    private void draw_flat(Ps2Rect r, int a0, int a1, int kind) {
        float* q = stackalloc float[0x98 / 4];
        new Span<byte>(q, 0x98).Clear();
        q[0] = r.X0; q[1] = r.Y0;
        q[8] = r.X1; q[9] = r.Y1;
        ((int*)q)[7] = a0;                                  // colour 0: r, g, b = 0 at +0x10..+0x18, a at +0x1c
        ((int*)q)[15] = a1;                                 // colour 1 alpha at +0x3c
        ((int*)q)[0x20] = 1000;
        (_draw_ui_element_entry ??= at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).fnptr!)(q, 0, 1, kind, 0);
    }

    // ---- textured menu backgrounds ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_menu_bg() {
        if (_hook_timing != 0) { _n_menu_bg++; }
        push(NO_GROUP);                                    // L8: fills draw outside every group
        try {
            (_menu_bg_next ??= at<VoidFn>(OFF_DRAW_MENU_BG).chain_from(h_menu_bg).fnptr!)();
            draw_menu_sides(0x80808080u, 0x80808080u);
        }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_menu_bgc2(uint c0, uint c1) {
        if (_hook_timing != 0) { _n_menu_bg++; }
        push(NO_GROUP);                                    // L8: fills draw outside every group
        try {
            (_menu_bgc2_next ??= at<MenuBgC2Fn>(OFF_DRAW_MENU_BGC2).chain_from(h_menu_bgc2).fnptr!)(c0, c1);
            draw_menu_sides(c0 & 0xFF000000u, c1 & 0xFF000000u);
        }
        finally { pop(); }
    }

    private const nint OFF_SHAPE_TEX_NAME = 0x4AC8C0;       // 0x008ac8c0 TOGetShapTextureName, cdecl(sheet) -> texture name
    private const int MENU_ART_SHEET = 0x3E82;              // TODrawMenuBG's shape -2: sheet 0x3e82, 2048 x 1024 texels
    private const float MENU_SHEET_W = 2048f, MENU_SHEET_H = 1024f;
    private MenuBgLook _menubg = MenuBgLook.Default;        // written by on_update, read by the menu draws (game thread)
    private readonly MenuBgGeometryCache _menubg_geom = new();  // step 6c: the taps and quads, kept until an input changes

    /// <summary>The menu background's look (dev settings, read each update so it applies live). A value type: reading
    ///     the settings every update allocates nothing.</summary>
    internal readonly record struct MenuBgLook(float Blur, MenuBgTransform Transform) {
        public static readonly MenuBgLook Default = new(MenuBg.DEFAULT_BLUR, MenuBgTransform.Identity);
    }

    /// <summary>The menu background beside the centred page (Max 2026-12-02): the art again, scaled uniformly by k so it
    ///     fills the width, centred and cropped, with the dev transform on top, blurred (a 3 x 3 tap box of
    ///     fills.menubg.blur texels) and darkened, clipped to the side strips so the page is never drawn over.
    ///     <paramref name="c0"/>/<paramref name="c1"/> are the colours the game drew the art with; while it fades (alphas
    ///     below 0x80) the taps' weights fade the sides with it (step 4 review L2).</summary>
    private void draw_menu_sides(uint c0, uint c1) {
        var (extent_x, ey) = fill_extent();
        if (extent_x <= 0 && ey <= 0) { return; }
        double fade = Fills.Fade(c0, c1);
        if (fade <= 0) { return; }
        try {
            MenuBgLook look = _menubg;
            // step 6c: the taps and quads depend on the look and the extents only, so they are built once per change
            // (MenuBgGeometryCache); per draw just the taps' colours follow the fade, and nothing is allocated
            MenuBgDraw[] draws = _menubg_geom.Get(look.Blur, MenuBg.FillScale(_ui_k, _ui_ky), look.Transform,
                                                  extent_x * 3.75f, ey * (1080f / 416f));
            if (draws.Length == 0) { return; }
            nint tex = (_shape_tex_name ??= at<Int1Fn>(OFF_SHAPE_TEX_NAME).fnptr!)(MENU_ART_SHEET);
            DrawUiElementFn draw = _draw_ui_element_entry ??= at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).fnptr!;
            float* q = stackalloc float[0x98 / 4];
            for (int i = 0; i < draws.Length; i++) {
                MenuBgDraw d = draws[i];                        // tap offset + the quads' array: a copy is two references
                uint c = Fills.TapColour(Fills.TapAlpha(i, draws.Length, fade));
                foreach (MenuBgQuad quad in d.Quads) {
                    new Span<byte>(q, 0x98).Clear();
                    put_corner(q, 0x00, quad.A, d.Tap, c);
                    put_corner(q, 0x20, quad.B, d.Tap, c);
                    put_corner(q, 0x40, quad.C, d.Tap, c);
                    put_corner(q, 0x60, quad.D, d.Tap, c);
                    ((int*)q)[0x20] = 1000;
                    draw(q, tex, 1, 4, 0);
                }
            }
        }
        catch (Exception ex) { _logger.Error($"menu_bg sides: {ex.Message}"); fills_failed(); }
    }

    /// <summary>One corner of a kind-4 record at byte offset <paramref name="at"/>: x, y (PS2 units), u, v (sheet
    ///     fractions; the writer flips v) and the colour's r, g, b, a bytes as ints.</summary>
    private static void put_corner(float* q, int at, BgVertex v, (float Du, float Dv) tap, uint c) {
        float* p = (float*)((byte*)q + at);
        p[0] = v.X; p[1] = v.Y;
        p[2] = (v.U + tap.Du) / MENU_SHEET_W; p[3] = (v.V + tap.Dv) / MENU_SHEET_H;
        int* col = (int*)(p + 4);
        col[0] = (int)(c & 0xFF); col[1] = (int)(c >> 8 & 0xFF); col[2] = (int)(c >> 16 & 0xFF); col[3] = (int)(c >> 24);
    }

    // ---- flashback / dream filter (review L4) ----

    private readonly Random _spark_rng = new();             // the game's rand() sequence is left alone
    private bool _dream_patch_ok = true;
    private bool _dream_zeroed;                             // the alpha imm32 at 0x0063df89 holds 0 now
    private readonly DreamStock _dream_stock = new();       // step 6c: the game's own records, put back when the fills stop
    private static readonly nint[] DREAM_RECS = [OFF_DREAM_REC_NOISE, OFF_DREAM_REC_VIGN, OFF_DREAM_REC_SEPIA, OFF_DREAM_REC_SPARK];

    /// <summary>graphicDrawDream, wide (Max's rule: a translucent filter covers 100 % of the target). While the fills
    ///     apply, the layer alphas' imm32 is 0, so the game's box-sized draws are invisible; after the call the layers
    ///     are drawn again, widened, from the records it saved, with the alphas it would have used. The widened records
    ///     are written back to the saved slots, which the pause branch (g_PauseOn) draws as they are.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_draw_dream() {
        push(NO_GROUP);                                     // L8: the filter is a fill, never a group's
        try { draw_dream(); } finally { pop(); }
    }

    private void draw_dream() {
        var (extent_x, ey) = fill_extent();
        bool wide = (extent_x > 0 || ey > 0) && set_dream_alphas(true);
        if (!wide) { set_dream_alphas(false); restore_dream_stock(); }   // step 6c: stock records while the fills are off
        (_dream_draw_next ??= at<VoidFn>(OFF_DRAW_DREAM).chain_from(h_draw_dream).fnptr!)();
        if (!wide || *FhUtil.ptr_at<int>(OFF_G_PAUSE_ON) != 0) { return; }   // paused: the saved (widened) records drew
        try {
            int map = *FhUtil.ptr_at<int>(OFF_G_MAP_ID), level = *FhUtil.ptr_at<int>(OFF_G_DREAM_LEVEL);
            int scen = (ushort)(_scenario_flag ??= at<IntFn>(OFF_SCENARIO_FLAG).fnptr!)();
            float fade = *FhUtil.ptr_at<float>(OFF_G_DREAM_FADE);
            if (!Dream.Draws(map, scen, level, *FhUtil.ptr_at<int>(OFF_G_DREAM_FLAG), fade)) { return; }
            bool gated = Dream.Gated(map, scen, level);
            // past the gate the game drew this call, so it just rewrote the records (fix round 1, M1: a gated frame
            // returns early and leaves the last widened records in place, which must not be kept as stock)
            int noise_a = Dream.Alpha(Dream.NOISE_BYTE, gated, fade);
            int sepia_a = Dream.Alpha(Dream.SEPIA_BYTE, gated, fade);
            int vign_a = Dream.Alpha(Dream.VIGNETTE_BYTE, gated, fade);
            // as the game just wrote them, with the alphas it would have used had the imm32 not been 0 for this draw
            _dream_stock.Save(dream_rec(0), dream_rec(1), dream_rec(2), noise_a, vign_a, sepia_a);
            double k = _ui_k;
            nint noise = *FhUtil.ptr_at<nint>(OFF_DREAM_TEX_NOISE), vign = *FhUtil.ptr_at<nint>(OFF_DREAM_TEX_VIGN);
            widen_dream_record(OFF_DREAM_REC_NOISE, noise_a, k, _ui_ky, tiled: true);
            widen_dream_record(OFF_DREAM_REC_SEPIA, sepia_a, k, _ui_ky, tiled: false);
            widen_dream_record(OFF_DREAM_REC_VIGN, vign_a, k, _ui_ky, tiled: false);
            draw_ui_record(OFF_DREAM_REC_NOISE, noise);
            draw_ui_record(OFF_DREAM_REC_SEPIA, 0);
            draw_ui_record(OFF_DREAM_REC_VIGN, vign);
            // sparks: the game's three (drawn at alpha 0 now) are replaced on its spark frames (the counter it just
            // set to 1) by three at the same size spread over the window; the last one is saved for the pause redraw
            if (*FhUtil.ptr_at<ushort>(OFF_G_SPARK_COUNTER) == 1) {
                nint* dirt = FhUtil.ptr_at<nint>(OFF_DREAM_TEX_DIRT);
                float* rec = FhUtil.ptr_at<float>(OFF_DREAM_REC_SPARK);
                int a = Dream.Alpha(Dream.SPARK_BYTE, gated, fade);
                _dream_stock.SaveSpark(dream_rec(3), a);          // the game's own spark record, before it is moved
                for (int i = 0; i < 3; i++) {
                    float x = Dream.SparkX(_spark_rng.NextDouble(), k), y = Dream.TallY((float)(_spark_rng.NextDouble() * UiMath.PS2_H), _ui_ky);
                    rec[0] = x; rec[1] = y; rec[8] = x + Dream.SPARK; rec[9] = y + Dream.SPARK;
                    ((int*)rec)[7] = a; ((int*)rec)[15] = a;
                    draw_ui_record(OFF_DREAM_REC_SPARK, dirt[i]);
                }
            }
        }
        catch (Exception ex) { _logger.Error($"dream filter: {ex.Message}"); fills_failed(); set_dream_alphas(false); restore_dream_stock(); }
    }

    private Span<float> dream_rec(int i) => new(FhUtil.ptr_at<float>(DREAM_RECS[i]), Dream.REC_FLOATS);

    /// <summary>Step 6c: the pause branch (g_PauseOn) draws the saved records as they are. The stock records are kept
    ///     from every widened frame and put back whenever the fills stop (update_ui, a fill error), so the filter is the
    ///     game's own box-sized one again if fix.fills or fix.ui goes off while the game is paused. The spark record is
    ///     kept on the game's spark frames only (it is rewritten then and the mod moves it afterwards).</summary>
    private void restore_dream_stock() {
        if (_dream_stock.Saved) { _dream_stock.Restore(dream_rec(0), dream_rec(1), dream_rec(2), dream_rec(3)); }
    }

    /// <summary>The layer alphas' imm32 at 0x0063df89: 0 (<paramref name="zero"/>) or the original 0x5ac81e6e, checked
    ///     against what this mod last left there and the mov opcode before every write. False when not zeroed.</summary>
    private bool set_dream_alphas(bool zero) {
        if (zero == _dream_zeroed) { return _dream_zeroed; }
        if (!_dream_patch_ok) { return false; }
        uint* imm = FhUtil.ptr_at<uint>(OFF_DREAM_ALPHAS);
        byte* op = (byte*)imm - 6;
        if (*imm != (_dream_zeroed ? 0u : Dream.ALPHAS) || op[0] != 0xC7 || op[1] != 0x85) {
            _dream_patch_ok = false;
            _logger.Error($"dream filter alphas at 0x0063df83: unexpected bytes (imm {*imm:X}); not patched; the flashback " +
                          "filter stays inside the 16:9 box");
            return false;
        }
        if (!write_code_int((int*)imm, zero ? 0 : unchecked((int)Dream.ALPHAS))) {
            _dream_patch_ok = false;
            _logger.Error("dream filter alphas: VirtualProtect failed; not patched");
            return false;
        }
        _dream_zeroed = zero;
        return zero;
    }

    /// <summary>One saved dream record widened in place (Dream.Widen: the window edges, at least as far as the flat
    ///     fills' strips; the two colour alphas; the tiled grain's u and v spans scaled).</summary>
    private static void widen_dream_record(nint rec_off, int alpha, double k, double ky, bool tiled) =>
        Dream.Widen(new Span<float>(FhUtil.ptr_at<float>(rec_off), Dream.REC_FLOATS), alpha, k, ky, tiled);

    /// <summary>A saved 0x98-byte record drawn as the game draws it: graphicDrawUIElement(rec, texture name, 1, 0, 0).</summary>
    private void draw_ui_record(nint rec_off, nint tex) =>
        (_draw_ui_element_entry ??= at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).fnptr!)(FhUtil.ptr_at<float>(rec_off), tex, 1, 0, 0);

    // ---- Esc (Iggy) backdrop ----

    private void update_esc_strips() {
        if (!_fills_active || (_is_esc_menu ??= at<IntFn>(OFF_IS_ESC_MENU).fnptr!)() == 0) {
            _esc_backdrop = null;
            return;
        }
        byte* app = app_ptr();
        var window = app == null ? SizeI.Zero : new SizeI(*(int*)(app + APP_WIDTH), *(int*)(app + APP_HEIGHT));
        RectI output = WsState.OutputViewport(_cfg, window, _policy_kind);
        RectI box = _policy_kind == PolicyKind.Tall ? WsState.UiBox(_cfg, window, _policy_kind) : Coordinates.OutputViewport(window);
        EscBackdrop? old = _esc_backdrop;
        if (old == null || old.Output != output || old.Iggy != box) { _esc_backdrop = new(output, box); }
    }

    /// <summary>Render thread: black at the Esc backdrop's alpha outside the Iggy rect, under every ImGui window.</summary>
    private void render_esc_strips() {
        EscBackdrop? backdrop = _esc_backdrop;
        if (backdrop == null) { return; }
        var (top, bottom, left, right) = Fills.EscStrips(backdrop.Output, backdrop.Iggy);
        uint col = (uint)Math.Round(Fills.ESC_DIM_ALPHA * 255) << 24;   // ABGR: black at the alpha
        ImDrawListPtr dl = ImGui.GetBackgroundDrawList();
        draw(top); draw(bottom); draw(left); draw(right);

        void draw(RectI rect) {
            if (!rect.Size.IsEmpty) { dl.AddRectFilled(new Vector2(rect.X, rect.Y), new Vector2(rect.Right, rect.Bottom), col); }
        }
    }

}
