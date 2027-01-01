// xertrov.widerscreen step 5: UI groups anchored to the screen edges by ui.spread, and the layout layer.
// Pure maths: Anchoring.Pure.cs, Api/Layout.Pure.cs. Every address: ff33 research/ffx/2026-12-02-widerscreen-step5.md
// (FFX.exe build 25501027, verified in Ghidra).
//
// Groups (the Tk path has no tags, so the caller marks them):
//   Each group's placing function is hooked: push the group id, chain, pop in a finally. Nested groups take the
//   innermost id; draws outside every hooked function have no group and are never moved. Battle HUD
//   (TODrawBtlWindow 0x0089b360's calls): TOBtlDrawStatusWin 0x00896450 (battle.party_hp), TOBtlDrawCtbWindow
//   0x008a0590 (battle.turn_order), TOBtlDrawHelpWin 0x008936d0 (battle.help), TOBtlDrawInfoWin 0x00893a30 and
//   TOBtlDrawInfoWinMes 0x00895140 (battle.info), TOBtlDrawSimpleHelpMes 0x0089d9b0 (battle.simple_help),
//   TODrawLimitBG 0x008a1ce0 and the Tidus/Lulu/Auron limit windows (battle.limit), TOBtlDrawLibraWindow 0x00895390
//   (battle.scan), the nine battle-window draw callbacks TOBtlSetCallback 0x008a0de0 installs at w+0x90 (the indirect
//   call 0x0089b48c: TODrawWaitBtlWinMain/Left/Right/Sub/Prepare/Summon/Weapon/Change/InputGil; battle.command), and
//   TOSeqDraw 0x008ae2f0 inside TODrawBtlWindow (the command menu's TOSeq layers: battle.command; while a limit
//   window is up, the four state words the dispatcher tests at 0x0089b38d, battle.limit). Messages: TODrawWindow
//   0x00906bf0 and TODrawMessage 0x008b5dc0 (msg.window), TODrawSelectCursor 0x008b5fb0 (msg.choice); while a movie
//   plays (g_FMVPlayerManager 0x00cded3c +0x6d0) the message window TODrawMessageWindow 0x008abd30 draws at top level is
//   the FMV subtitle: msg.movie_text (step 6c; TODrawMovieMessage 0x008abf30 is PS2-only: movie_csc's GS packets), unless
//   a Tk menu is open (g_MovieFading 0x01340824): TkMenuMainLoop 0x008a9ca0 pauses the movie, keeps that byte, and draws
//   its own message windows at top level (TODrawMessageWindowForMenu 0x008abe40). Menus: TkMenuDrawAll 0x008aa290
//   (menu.main). Fills: step 4's dim and menu-background hooks (menu.backdrop).
// Shift: graphicDrawUIElement 0x0063eee0 and graphicFontDraw 0x00640660 are hooked; while their group has a
//   non-identity placement, MenuManager_GetMenuVertexInfo 0x0067ba50 (thiscall; the record the quad goes into) notes
//   the record header (+0x94) and its vertex count (+4) at the call, and after the writer returns the 4 vertices it
//   appended (positions at header +0xc, 12 bytes each, UI units centred on the box, y down) get the group's
//   transform. Identity placements (t = 0, ui.anchor centre16x9, fix.ui off, dependency-only, any 16:9 picture):
//   the writers only chain, nothing is written.
// Deferred draws: TOBtlSetCurPos 0x008999f0 queues hand cursors (4 slots at 0x0133f7b4, count i16 0x0133d6f0);
//   each queued slot is tagged with the group current at queue time, and TOMakePktShapeCursor 0x008feb00, while
//   TOBtlDrawCursors 0x008930f0 runs it for slot n, draws under slot n's tag.
// Minimap (field.minimap): native guide positions and type selection stay stock. Tk geometry and the separately
//   generated fog move after conversion to UI units; the scissor and 3D projection carry the same shift.

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule : IWiderscreenLayout, IWiderscreenHooks {
    // ---- addresses (offsets = VA - 0x400000) ----
    private const nint OFF_FONT_DRAW        = 0x240660; // 0x00640660 graphicFontDraw, cdecl(rec, name, x, y, slot)
    private const nint OFF_MENU_VERTEX_INFO = 0x27BA50; // 0x0067ba50 MenuManager_GetMenuVertexInfo, thiscall(mgr; name, kind) ret 8
    private const nint OFF_BTL_WINDOW       = 0x49B360; // 0x0089b360 TODrawBtlWindow, cdecl()
    private const nint OFF_SEQ_DRAW         = 0x4AE2F0; // 0x008ae2f0 TOSeqDraw, cdecl(i, a, b)
    private const nint OFF_SET_CUR_POS      = 0x4999F0; // 0x008999f0 TOBtlSetCurPos, cdecl(kind, x, y) (i16 each)
    private const nint OFF_DRAW_CURSORS     = 0x4930F0; // 0x008930f0 TOBtlDrawCursors, cdecl()
    private const nint OFF_SHAPE_CURSOR     = 0x4FEB00; // 0x008feb00 TOMakePktShapeCursor, cdecl(kind, x, y)
    private const nint OFF_GUIDE_UPDATE     = 0x51DA80; // 0x0091da80 rcbgGuideUpdateEx, cdecl(guide, show)
    private const nint OFF_VFX_RECTS         = 0x31A330; // 0x0071a330 updateVFXRenderDataRects, cdecl(lo, hi, rects) -> int
    private const nint OFF_PPP_PROGRAM       = 0x1F0FD20; // 0x0230fd20 g_pppCurrentProgram (i32)
    private const nint OFF_CUR_POS_COUNT    = 0xF3D6F0; // 0x0133d6f0 i16 queued cursor count
    private const nint OFF_IGGY_MENU_VIEWPORT = 0x628F40; // 0x00a28f40 IggyMenu_setViewport, thiscall(menu; x, y, w, h) ret 0x10
    private const int SCENE_AUTOSAVE_MENU = 0x10DDC;          // PhyreScene_showAutoSavingPrompt 0x0066f480's chocobo.swf IggyMenu*
    // TODrawBtlWindow's limit-window test (0x0089b38d / 0x0089b4e2): Auron, Lulu, Tidus i16 state words, Wakka's byte
    private const nint OFF_LIMIT_AURON = 0xF3D6F4, OFF_LIMIT_LULU = 0xF3D708, OFF_LIMIT_TIDUS = 0xF3D734, OFF_LIMIT_WAKKA = 0xF3C93F;

    private const int NO_GROUP = -1;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int Int0Fn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int Int1Fn(int a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int Int2Fn(int a, int b);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int Int3Fn(int a, int b, int c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate void FontDrawFn(nint rec, nint name, float x, float y, int slot);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate nint VertexInfoFn(nint mgr, nint name, int kind);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]    private delegate int VfxRectsFn(int lo, int hi, nint rects);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate int IggyMenuViewportFn(nint menu, int x, int y, int w, int h);

    /// <summary>One hooked placing function: which group it marks and its hook. Kept alive here (the delegates are
    ///     what Fahrenheit's chain keys on).</summary>
    private sealed record GroupHook(nint Off, string Va, string Name, string Group, Delegate Hook);

    // ---- state (game thread unless noted) ----
    private readonly int[] _group_stack = new int[32];
    private int _group_depth;
    private int _btl_window_depth;
    private readonly CursorSlots _cursors = new();          // hand-cursor slot tags (Capture.Pure.cs)
    private WriterCapture _cap = WriterCapture.None;        // the writer capture (Capture.Pure.cs)
    private volatile GroupShift[] _shifts = new GroupShift[UiGroups.All.Count];
    private volatile UiPlacement[] _placements = Enumerable.Repeat(UiPlacement.Identity, UiGroups.All.Count).ToArray();
    private volatile bool _any_shift;
    private bool _anchor_hooks;
    private readonly List<GroupHook> _group_hooks = [];
    private readonly LayoutPipeline _layout = new();
    /// <summary>What update_anchor's result depends on (step 6c: compared as values, no string built per update;
    ///     null while layout callbacks are registered, when every update recomputes).</summary>
    private readonly record struct AnchorKey(bool Active, float Spread, float Ex, float Ey, float Ppu, int MmType, bool Blitz,
                                             UiAnchorMode AnchorMode, bool Hooks, bool MovieText);
    private AnchorKey? _shift_key;
    private volatile float _spread_in_force;
    private float _minimap_dy;
    private float _minimap_dx;                              // UI units, field.minimap's x shift now
    private MinimapOffset? _minimap_offset_applied;        // what the minimap camera's projection carries
    private volatile int _autosave_dy_px;
    private int _autosave_dy_applied;
    private volatile int _autosave_dx_px;                   // system.autosave_icon's shift in window pixels (Iggy)
    private int _autosave_dx_applied;                       // the shift the chocobo's viewport was last set with
    private nint _autosave_menu;
    // review M1: the hot hooks' delegates (the instances Fahrenheit's chain is keyed on) and their next links, resolved
    // once on first use (hooks cannot be added to a hooked function after init, so the chain never changes)
    private DrawUiElementFn? _hd_ui_element, _nx_ui_element;
    private FontDrawFn? _hd_font_draw, _nx_font_draw;
    private VertexInfoFn? _hd_vertex_info, _nx_vertex_info;
    // step 6c: every other hook's next link, resolved the same way (on first use, then kept)
    private Int0Fn? _btl_window_next, _draw_cursors_next;
    private Int3Fn? _seq_draw_next, _set_cur_pos_next, _shape_cursor_next;
    private IggyMenuViewportFn? _iggy_menu_viewport_next;
    private VfxRectsFn? _vfx_rects_next;
    private nint _active_guide;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void GuideUpdateFn(nint guide, int show);
    private GuideUpdateFn? _guide_update_next;
    private int _gid_minimap;
    private int _gid_command = -1, _gid_limit = -1;                // UiGroups.IndexOf results (init_anchor)
    // dev.hook_timing: 1 = frame-time windows in the log, 2 = the same plus one line per frame (see update_hook_timing)
    private int _hook_timing;
    private long _n_ui_element, _n_font_draw, _n_vertex_info;

    // ---- IWiderscreenLayout ----
    public float UiSpread => _spread_in_force;

    public IDisposable RegisterLayout(UiLayoutCallback callback, int priority = 0) => _layout.Add(callback, priority);

    public UiPlacement GetPlacement(string group_id) {
        // step 7 (L2): the reported placement is what the group is drawn with. update_anchor publishes it with
        // IsApplied already false when a writer hook is missing (the identity then) or a callback asked for more
        // than the group can do; before the first game update it is the identity (not applied).
        int i = UiGroups.IndexOf(group_id);
        UiPlacement[] p = _placements;
        return i < 0 || i >= p.Length ? UiPlacement.Identity : p[i];
    }

    public bool IsPlaced(string group_id) => UiGroupSupport.IsPlaced(group_id);

    private static int gid(string id) => UiGroups.IndexOf(id);

    private void init_anchor() {
        for (int i = 0; i < _shifts.Length; i++) { _shifts[i] = GroupShift.Identity; }
        _hd_ui_element = h_ui_element;
        _hd_font_draw = h_font_draw;
        _hd_vertex_info = h_vertex_info;
        _gid_command = gid(UiGroups.BattleCommand);
        _gid_limit = gid(UiGroups.BattleLimit);
        _gid_minimap = gid(UiGroups.FieldMinimap);
        bool ok = at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).hook(this, _hd_ui_element)
               && at<FontDrawFn>(OFF_FONT_DRAW).hook(this, _hd_font_draw)
               && at<VertexInfoFn>(OFF_MENU_VERTEX_INFO).hook(this, _hd_vertex_info)
               && at<Int0Fn>(OFF_BTL_WINDOW).hook(this, h_btl_window)
               && at<Int3Fn>(OFF_SEQ_DRAW).hook(this, h_seq_draw)
               && at<Int3Fn>(OFF_SET_CUR_POS).hook(this, h_set_cur_pos)
               && at<Int0Fn>(OFF_DRAW_CURSORS).hook(this, h_draw_cursors)
               && at<Int3Fn>(OFF_SHAPE_CURSOR).hook(this, h_shape_cursor)
               && at<VfxRectsFn>(OFF_VFX_RECTS).hook(this, h_vfx_rects)
               && at<GuideUpdateFn>(OFF_GUIDE_UPDATE).hook(this, h_guide_update)
               && at<IggyMenuViewportFn>(off_iggy_menu_vp).hook(this, h_iggy_menu_viewport)
               && at<AtelShpFn>(OFF_VFX_ATEL_SHP).hook(this, h_atel_shp);
        // the placing functions: every one cdecl; the delegates return eax as the original left it
        add0(0x496450, "0x00896450", "TOBtlDrawStatusWin", UiGroups.BattlePartyHp);
        add2(0x4A0590, "0x008a0590", "TOBtlDrawCtbWindow", UiGroups.BattleTurnOrder);
        add0(0x4936D0, "0x008936d0", "TOBtlDrawHelpWin", UiGroups.BattleHelp);
        add3(0x493A30, "0x00893a30", "TOBtlDrawInfoWin", UiGroups.BattleInfo);
        add0(0x495140, "0x00895140", "TOBtlDrawInfoWinMes", UiGroups.BattleInfo);
        add1(0x49D9B0, "0x0089d9b0", "TOBtlDrawSimpleHelpMes", UiGroups.BattleSimpleHelp);
        add0(0x4A1CE0, "0x008a1ce0", "TODrawLimitBG", UiGroups.BattleLimit);
        add0(0x497240, "0x00897240", "TOBtlDrawTidusLimitWindow", UiGroups.BattleLimit);
        add0(0x495660, "0x00895660", "TOBtlDrawLuluLimitWindow", UiGroups.BattleLimit);
        add0(0x492740, "0x00892740", "TOBtlDrawAuronLimitWindow", UiGroups.BattleLimit);
        add0(0x4974A0, "0x008974a0", "TOBtlDrawWakkaLimitWindow", UiGroups.BattleLimit);   // via a function table (0x00c65710)
        add0(0x495390, "0x00895390", "TOBtlDrawLibraWindow", UiGroups.BattleScan);
        add1(0x4A49B0, "0x008a49b0", "TODrawWaitBtlWinMain", UiGroups.BattleCommand);
        add1(0x4A3680, "0x008a3680", "TODrawWaitBtlWinLeft", UiGroups.BattleCommand);
        add1(0x4A6A60, "0x008a6a60", "TODrawWaitBtlWinRight", UiGroups.BattleCommandRight);
        add1(0x4A7520, "0x008a7520", "TODrawWaitBtlWinSub", UiGroups.BattleCommand);
        add1(0x4A6870, "0x008a6870", "TODrawWaitBtlWinPrepare", UiGroups.BattleCommand);
        add1(0x4A75F0, "0x008a75f0", "TODrawWaitBtlWinSummon", UiGroups.BattleCommand);
        add1(0x4A7DC0, "0x008a7dc0", "TODrawWaitBtlWinWeapon", UiGroups.BattleCommand);
        add1(0x4A2DA0, "0x008a2da0", "TODrawWaitBtlWinChange", UiGroups.BattleCommand);
        add1(0x4A32B0, "0x008a32b0", "TODrawWaitBtlWinInputGil", UiGroups.BattleCommand);
        add_window(0x506BF0, "0x00906bf0", "TODrawWindow", UiGroups.MsgWindow);
        add_window(0x4B5DC0, "0x008b5dc0", "TODrawMessage", UiGroups.MsgWindow);
        add_window(0x4B5FB0, "0x008b5fb0", "TODrawSelectCursor", UiGroups.MsgChoice);
        add0(0x4AA290, "0x008aa290", "TkMenuDrawAll", UiGroups.MenuMain);
        foreach (GroupHook g in _group_hooks) {
            ok &= g.Hook switch {
                Int0Fn f => at<Int0Fn>(g.Off).hook(this, f),
                Int1Fn f => at<Int1Fn>(g.Off).hook(this, f),
                Int2Fn f => at<Int2Fn>(g.Off).hook(this, f),
                Int3Fn f => at<Int3Fn>(g.Off).hook(this, f),
                _ => false,
            };
        }
        _anchor_hooks = ok;
        if (!ok) { _logger.Error("could not queue the anchoring hooks; UI groups stay in the centred 16:9 box"); }
    }

    private void add0(nint off, string va, string name, string group) {
        int g = gid(group); Int0Fn? self = null, next = null;
        self = () => { push(g); try { return (next ??= at<Int0Fn>(off).chain_from(self!).fnptr!)(); } finally { pop(); } };
        _group_hooks.Add(new GroupHook(off, va, name, group, self));
    }

    private void add1(nint off, string va, string name, string group) {
        int g = gid(group); Int1Fn? self = null, next = null;
        self = a => { push(g); try { return (next ??= at<Int1Fn>(off).chain_from(self!).fnptr!)(a); } finally { pop(); } };
        _group_hooks.Add(new GroupHook(off, va, name, group, self));
    }

    /// <summary>A TO window draw (cdecl(window index)): its own group, or in blitzball the window's blitz group
    ///     (BlitzHud.WindowGroup: plate names, narration, top-left lists). Step 6c: the message window drawn at top level
    ///     while a movie plays is the FMV subtitle (msg.movie_text; GroupStack.Window, GroupStack.Subtitle,
    ///     _movie_text_on), never under a Tk menu.</summary>
    private void add_window(nint off, string va, string name, string group) {
        int g = gid(group), msg_window = gid(UiGroups.MsgWindow), movie = gid(UiGroups.MsgMovieText); Int1Fn? self = null, next = null;
        self = a => {
            // fmv_playing() and the menu flag again here: _movie_text_on is this update's value, and a window drawn after
            // the movie ended in the same update must not take the subtitle's placement (step 6c review L2). Under a Tk
            // menu no window is the subtitle: the menu's own message windows stay msg.window (re-review L1)
            push(GroupStack.Window(current_group(), blitz_window_group(a, g), msg_window, movie,
                                   _movie_text_on && GroupStack.Subtitle(fmv_playing(), tk_menu_open())));
            try { return (next ??= at<Int1Fn>(off).chain_from(self!).fnptr!)(a); } finally { pop(); }
        };
        _group_hooks.Add(new GroupHook(off, va, name, group, self));
    }

    private const nint OFF_BLTZ_FLAG = 0xF27100;            // 0x01327100 g_AtelEventBltzFlag (dword; AtelEventSetUp 0x008730b0)
    private const nint OFF_WINDOWS = 0x1476DA8;             // 0x01876da8 g_Windows[i]: +0x28 x0 (f32, PS2 units; TOSetWindowRect 0x00906dd0)

    private static bool in_blitz() => *FhUtil.ptr_at<int>(OFF_BLTZ_FLAG) != 0;

    private int blitz_window_group(int window, int dflt) {
        // step 7 (L1): a consumer's callback can place the blitz groups in any picture (before: only while the UI fix
        // was active), so the window's blitz group is resolved whenever some group has a non-identity shift
        if ((!_ui_active && !_measure_ui && !_any_shift) || window < 0 || window > 15 || !in_blitz()) { return dflt; }
        byte* w = ((byte**)FhUtil.ptr_at<nint>(OFF_WINDOWS))[window];
        string? id = BlitzHud.WindowGroup(window, w == null ? 0f : *(float*)(w + 0x28));
        return id == null ? dflt : gid(id);
    }

    private void add2(nint off, string va, string name, string group) {
        int g = gid(group); Int2Fn? self = null, next = null;
        self = (a, b) => { push(g); try { return (next ??= at<Int2Fn>(off).chain_from(self!).fnptr!)(a, b); } finally { pop(); } };
        _group_hooks.Add(new GroupHook(off, va, name, group, self));
    }

    private void add3(nint off, string va, string name, string group) {
        int g = gid(group); Int3Fn? self = null, next = null;
        self = (a, b, c) => { push(g); try { return (next ??= at<Int3Fn>(off).chain_from(self!).fnptr!)(a, b, c); } finally { pop(); } };
        _group_hooks.Add(new GroupHook(off, va, name, group, self));
    }

    private void check_anchor_hooks() {
        if (!_anchor_hooks) { return; }
        var missing = new StringBuilder();
        void need(bool installed, string what) { if (!installed) { missing.Append(' ').Append(what); } }
        need(at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).chain_from(_hd_ui_element!).fnptr != null, "graphicDrawUIElement 0x0063eee0");
        need(at<FontDrawFn>(OFF_FONT_DRAW).chain_from(_hd_font_draw!).fnptr != null, "graphicFontDraw 0x00640660");
        need(at<VertexInfoFn>(OFF_MENU_VERTEX_INFO).chain_from(_hd_vertex_info!).fnptr != null, "MenuManager_GetMenuVertexInfo 0x0067ba50");
        need(at<Int0Fn>(OFF_BTL_WINDOW).chain_from(h_btl_window).fnptr != null, "TODrawBtlWindow 0x0089b360");
        need(at<Int3Fn>(OFF_SEQ_DRAW).chain_from(h_seq_draw).fnptr != null, "TOSeqDraw 0x008ae2f0");
        need(at<Int3Fn>(OFF_SET_CUR_POS).chain_from(h_set_cur_pos).fnptr != null, "TOBtlSetCurPos 0x008999f0");
        need(at<Int0Fn>(OFF_DRAW_CURSORS).chain_from(h_draw_cursors).fnptr != null, "TOBtlDrawCursors 0x008930f0");
        need(at<Int3Fn>(OFF_SHAPE_CURSOR).chain_from(h_shape_cursor).fnptr != null, "TOMakePktShapeCursor 0x008feb00");
        need(at<GuideUpdateFn>(OFF_GUIDE_UPDATE).chain_from(h_guide_update).fnptr != null, "rcbgGuideUpdateEx 0x0091da80");
        need(at<VfxRectsFn>(OFF_VFX_RECTS).chain_from(h_vfx_rects).fnptr != null, "updateVFXRenderDataRects 0x0071a330");
        need(at<IggyMenuViewportFn>(off_iggy_menu_vp).chain_from(h_iggy_menu_viewport).fnptr != null, "IggyMenu_setViewport 0x00a28f40");
        need(at<AtelShpFn>(OFF_VFX_ATEL_SHP).chain_from(h_atel_shp).fnptr != null, "updateVFXRenderDataAtelShp 0x007196f0");
        foreach (GroupHook g in _group_hooks) {
            bool installed = g.Hook switch {
                Int0Fn f => at<Int0Fn>(g.Off).chain_from(f).fnptr != null,
                Int1Fn f => at<Int1Fn>(g.Off).chain_from(f).fnptr != null,
                Int2Fn f => at<Int2Fn>(g.Off).chain_from(f).fnptr != null,
                Int3Fn f => at<Int3Fn>(g.Off).chain_from(f).fnptr != null,
                _ => false,
            };
            need(installed, $"{g.Name} {g.Va}");
        }
        if (missing.Length == 0) { return; }
        _anchor_hooks = false;
        _logger.Error($"anchoring hooks not installed:{missing}; UI groups stay in the centred 16:9 box (ui.spread has no effect)");
    }

    // ---- dev.probe.movie_text_dy ----

    private IDisposable? _probe_reg;
    private float _probe_dy;
    // step 6c: fix.ui is on, a movie plays and no Tk menu is open, as of this update (update_anchor writes it, the window
    // hooks read it)
    private volatile bool _movie_text_on;

    /// <summary>The FMV player is playing (graphicIsVideoPlaying's byte, g_FMVPlayerManager +0x6d0): the event script's
    ///     message window is the movie's subtitle then.</summary>
    private static bool fmv_playing() {
        byte* fmv = *(byte**)FhUtil.ptr_at<nint>(off_g_fmv_manager);
        return fmv != null && *(fmv + fmv_playing_off) != 0;
    }

    /// <summary>The Tk menu loop is running (g_MovieFading, a dword that TkMenuMainLoop 0x008a9ca0 sets at its open frame
    ///     and clears after its closing frame's draws; nothing else writes it): the movie is paused under the menu, the
    ///     playing byte stays set, and the message windows drawn at top level are the menu's own
    ///     (TODrawMessageWindowForMenu 0x008abe40).</summary>
    private static bool tk_menu_open() => *FhUtil.ptr_at<int>(OFF_G_MOVIE_FADING) != 0;

    /// <summary>Dev (step 6c): while non-zero, one layout callback (through RegisterLayout, as a consumer would) asks
    ///     for the FMV subtitle down by this many UI units. The group is placed whenever a movie plays and no Tk menu
    ///     is open, whatever this is set to; at 0 the callback is unregistered and nothing moves it.</summary>
    private void update_probe(float dy) {
        if (dy == _probe_dy) { return; }
        _probe_dy = dy;
        _probe_reg?.Dispose();
        _probe_reg = null;
        if (dy != 0f) {
            _probe_reg = RegisterLayout((ctx, cur) => ctx.GroupId == UiGroups.MsgMovieText ? cur with { OffsetY = cur.OffsetY + _probe_dy } : cur);
        }
        _logger.Info($"dev probe: msg.movie_text {(dy == 0f ? "probe off" : $"offset y {dy:0.#} UI units")} (the FMV subtitle is a placed group while a movie plays; positive moves down)");
    }

    // ---- dev.hook_timing: frame-time measurement (step 6c; replaces step 5's chain-lookup microbenchmark) ----

    private const double FT_WINDOW_S = 5.0;
    private FrameStats? _ft_stats;
    private long _ft_last_ts, _ft_last_alloc;
    private int _ft_last_gc0;
    private FtContext _ft_ctx;
    private long _n_project, _n_scissor, _n_menu_bg;

    /// <summary>dev.hook_timing, from on_update (once per game update, game thread). 1 = the game's frame intervals (one
    ///     update to the next) summarised per window of FT_WINDOW_S seconds (FrameSummary): count, fps, mean, median,
    ///     p95, p99, max, frames over 20 and 33 ms, with the UI hooks' calls per frame and the game thread's managed
    ///     allocations. 2 = the same plus one line per frame. The window restarts when the policy, the scene kind or a
    ///     size changes (FtContext), so each line describes one steady state. The interval is the frame's pacing as the
    ///     player sees it, wait for the frame limit or vsync included: a hook's own cost shows only when the frame does
    ///     not wait for either, so an A/B runs uncapped at the same spot and camera (notes/widerscreen/step6c/impl.md).</summary>
    private void update_hook_timing(int mode, PolicyInputs inp, SizeI render, SizeI window) {
        _hook_timing = mode;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (mode == 0) { _ft_stats = null; return; }
        var ctx = new FtContext(_policy_kind, inp.Scene == SceneKind.Scene3D, render, window);
        if (_ft_stats == null) {
            _ft_stats = new FrameStats(FT_WINDOW_S);
            _ft_ctx = ctx;
            _ft_last_ts = now; _ft_last_alloc = GC.GetAllocatedBytesForCurrentThread(); _ft_last_gc0 = GC.CollectionCount(0);
            zero_hook_counters();
            _logger.Info($"frame time: measuring, window {FT_WINDOW_S:0.#} s [{_ft_ctx}]{(mode == 2 ? "; one line per frame" : "")}");
            return;
        }
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(_ft_last_ts, now).TotalMilliseconds;
        _ft_last_ts = now;
        if (ctx != _ft_ctx) {                    // another steady state: start over (the first interval holds the change's work)
            _ft_ctx = ctx; _ft_stats.Reset(); zero_hook_counters();
            _ft_last_alloc = GC.GetAllocatedBytesForCurrentThread(); _ft_last_gc0 = GC.CollectionCount(0);
            return;
        }
        if (mode == 2) { _logger.Info($"frame {_ft_stats.Frames + 1}: {ms:0.00} ms"); }
        if (!_ft_stats.Add(ms)) { return; }
        long alloc = GC.GetAllocatedBytesForCurrentThread();
        int gc0 = GC.CollectionCount(0);
        FrameSummary s = _ft_stats.Summary();
        int frames = Math.Max(s.Frames, 1);
        _logger.Info($"frame time [{_ft_ctx}]: {s.Text}; per frame ui_element {_n_ui_element / frames}, font_draw {_n_font_draw / frames}, " +
                     $"vertex_info {_n_vertex_info / frames}, project {_n_project / frames}, scissor {_n_scissor / frames}, " +
                     $"menu_bg {_n_menu_bg / frames}; game thread {(alloc - _ft_last_alloc) / (double)frames / 1024:0.#} KB/frame, " +
                     $"gen0 GCs {(gc0 - _ft_last_gc0) / Math.Max(s.Seconds, 0.001):0.##}/s");
        _ft_stats.Reset(); zero_hook_counters();
        _ft_last_alloc = alloc; _ft_last_gc0 = gc0;
    }

    private void zero_hook_counters() {
        _n_ui_element = _n_font_draw = _n_vertex_info = _n_project = _n_scissor = _n_menu_bg = 0;
    }

    // ---- group stack ----

    private void push(int g) {
        if (_group_depth < _group_stack.Length) { _group_stack[_group_depth] = g; }
        _group_depth++;
    }

    private void pop() { if (_group_depth > 0) { _group_depth--; } }

    private int current_group() {
        int d = Math.Min(_group_depth, _group_stack.Length);
        return d == 0 ? NO_GROUP : _group_stack[d - 1];
    }

    /// <summary>The group on top of the stack as its id (API 1.4): the group stack is pushed and popped in every
    ///     mode, so this reads one array slot and allocates nothing.</summary>
    public string? CurrentUiGroup => GroupStack.Id(current_group());

    // ---- game thread: per update ----

    private float _spread_sweep_period;
    private long _spread_sweep_start;

    /// <summary>Computes every group's placement and shift for this update (called from update_ui). Outside the
    ///     active UI fix widerscreen's own shifts are the identity; a consumer's layout callback still runs in every
    ///     picture and mode (step 7, L1: AnchorPlacer.Compute), so its move does not vanish in a pre-rendered room or
    ///     in dependency-only mode. The writers pass a draw straight to the game while the UI fix is off and every shift
///     is the identity.</summary>
    private void update_anchor(byte* scene, WsConfig cfg, SizeI target, bool active, ScreenLayout layout) {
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
        int mm_type = scene == null ? 0 : *(int*)(scene + SCENE_MINIMAP_TYPE);
        bool blitz = scene != null && *(byte*)(scene + SCENE_BLITZ) != 0;
        bool callbacks = _layout.Count > 0;
        // step 6c: the FMV subtitle's window is tagged msg.movie_text while a movie plays, although the picture is
        // pillarboxed then (the 3D UI fix is off). Step 7: no longer only with fix.ui on: which group is drawing does
        // not depend on the settings, and a registered callback moves it in every picture and mode (before, with
        // fix.ui off or in dependency-only mode, its placement was reported applied and nothing moved).
        // _movie_text_on carries this to the window hooks
        bool movie_text = _movie_text_on = GroupStack.Subtitle(fmv_playing(), tk_menu_open());
        var key = new AnchorKey(active, spread, ex, ey, ppu, mm_type, blitz, cfg.AnchorMode, _anchor_hooks, movie_text);
        if (!callbacks && key == _shift_key) { update_minimap_offset(scene, target); return; }
        _shift_key = callbacks ? null : key;

        AnchorPlacer.Result r = AnchorPlacer.Compute(layout, _layout, callbacks, active, _anchor_hooks, spread, ex, ey, ppu, mm_type, blitz,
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
            _logger.Info($"ui anchoring: spread {spread:0.###} ({(cfg.UiSpreadAuto ? $"auto {cfg.UiSpread21x9:0.##} at 64:27-43:18 .. {cfg.UiSpread32x9:0.##} at 32:9" : $"setting {cfg.UiSpread:0.###}")}, anchor {cfg.AnchorMode}), extent {ex:0.#}×{ey:0.#} UI units; " +
                         $"command {r.Shift(UiGroups.BattleCommand).Dx:0.#}, party_hp {r.Shift(UiGroups.BattlePartyHp).Dx:0.#}, " +
                         $"minimap (type {mm_type}{(blitz ? ", blitz" : "")}) {_minimap_dx:0.#}" + (callbacks ? $"; {_layout.Count} layout callback(s)" : "") +
                         (movie_text ? $"; FMV subtitle group on (msg.movie_text dy {r.Shift(UiGroups.MsgMovieText).Dy:0.#})" : ""));
        }
        update_minimap_offset(scene, target);
    }

    private AnchorKey? _logged_anchor_key;                     // the last key logged (one "ui anchoring" line per change)

    /// <summary>Keeps the minimap content's clip translation in step with the minimap's x shift: rewritten at once when
    ///     the shift changed, but only while the minimap camera holds step 4's widened projection (review M3; the
    ///     camera hook writes it on every camera set while the UI fix applies, via apply_minimap_offset).</summary>
    private void update_minimap_offset(byte* scene, SizeI target) {
        update_autosave_icon(scene);
        if (scene == null || !_minimap_widened || minimap_offset(scene) == _minimap_offset_applied) { return; }
        apply_minimap_offset(scene, target);
    }

    /// <summary>The autosave chocobo is an Iggy movie whose viewport is set only when it opens or the manager's rect
    ///     changes: when its shift changes while it is up, its stored rect (menu +0x84 x, +0x88 y, +0x8c w, +0x90 h,
    ///     IggyMenu_setViewport's result, already carrying the old shift) moves by the delta and goes to the player the
    ///     way the setter hands it over (SetFields 0x00a3dd00).</summary>
    private void update_autosave_icon(byte* scene) {
        nint menu = scene == null ? 0 : *(nint*)(scene + scene_autosave_menu);
        if (menu != _autosave_menu) { _autosave_menu = menu; _autosave_dx_applied = 0; _autosave_dy_applied = 0; }
        int want = _autosave_dx_px;
        int want_y = _autosave_dy_px;
        if (menu == 0 || (want == _autosave_dx_applied && want_y == _autosave_dy_applied)) { return; }
        // the menu's own last viewport (ints at +0x84 x, +0x88 y, +0x8c w, +0x90 h) carries the old shift; Iggy itself
        // takes those through SetFields 0x00a3dd00, so move them by the delta and hand them to Iggy the same way
        int* r = (int*)(menu + 0x84);
        r[0] += want - _autosave_dx_applied;
        r[1] += want_y - _autosave_dy_applied;
        _autosave_dx_applied = want;
        _autosave_dy_applied = want_y;
        iggy_set_fields(menu, r[0], r[1], r[2], r[3]);
    }

    // ---- the Tk writers ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_ui_element(float* quad, nint name, int ps2, int kind, int vkind) {
        if (_hook_timing != 0) { _n_ui_element++; }
        DrawUiElementFn orig = _nx_ui_element ??= at<DrawUiElementFn>(OFF_DRAW_UI_ELEMENT).chain_from(_hd_ui_element!).fnptr!;
        if (!_any_shift && !_ui_active && !_measure_ui) { orig(quad, name, ps2, kind, vkind); return; }
        int g = current_group();
        if (g == NO_GROUP || (!_measure_ui && !_ui_active && _shifts[g].IsIdentity)) { orig(quad, name, ps2, kind, vkind); return; }
        WriterCapture outer = _cap;
        _cap = WriterCapture.ArmedEmpty;
        try { orig(quad, name, ps2, kind, vkind); }
        finally { end_capture(g, outer); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_font_draw(nint rec, nint name, float x, float y, int slot) {
        if (_hook_timing != 0) { _n_font_draw++; }
        FontDrawFn orig = _nx_font_draw ??= at<FontDrawFn>(OFF_FONT_DRAW).chain_from(_hd_font_draw!).fnptr!;
        if (!_any_shift && !_ui_active && !_measure_ui) { orig(rec, name, x, y, slot); return; }
        int g = current_group();
        if (g == NO_GROUP || (!_measure_ui && !_ui_active && _shifts[g].IsIdentity)) { orig(rec, name, x, y, slot); return; }
        WriterCapture outer = _cap;
        _cap = WriterCapture.ArmedEmpty;
        try { orig(rec, name, x, y, slot); }
        finally { end_capture(g, outer); }
    }

    /// <summary>After the writer (the outer writer's capture restored): moves the quad it appended, if exactly one
    ///     (WriterCaptureRules.Range).</summary>
    private void end_capture(int g, WriterCapture outer) {
        WriterCapture c = _cap;
        _cap = outer;
        int* h = (int*)c.Header;
        if (h == null) { return; }
        (int Start, int Count)? r = WriterCaptureRules.Range(c, h[1]);
        if (r == null) { return; }
        float* v = (float*)h[3];
        if (v == null) { return; }
        int n = r.Value.Start + r.Value.Count;
        int first = r.Value.Start;
        if (_measure_ui) { measure_tk(g, v + first * 3); }
        GroupShift shift = _shifts[g];
        if (g == _gid_minimap) {
            if (_ui_active) {
                var uv = h[6] == 0 ? Span<float>.Empty : new Span<float>((float*)h[6] + first * 2, 8);
                var rgba = h[5] == 0 ? Span<float>.Empty : new Span<float>((float*)h[5] + first * 4, 16);
                MinimapAnchor.PlaceGuideQuad(new Span<float>(v + first * 3, 12), uv, rgba, _minimap_dx, _minimap_dy);
            }
            return;
        }
        if (_ui_active) { clip_stock_quad(h, first, 1, 1, 0, 0); }
        if (!shift.IsIdentity) { WriterCaptureRules.Apply(new Span<float>(v, n * 3), first, r.Value.Count, shift); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private nint h_vertex_info(nint mgr, nint name, int kind) {
        if (_hook_timing != 0) { _n_vertex_info++; }
        VertexInfoFn orig = _nx_vertex_info ??= at<VertexInfoFn>(OFF_MENU_VERTEX_INFO).chain_from(_hd_vertex_info!).fnptr!;
        nint rec = orig(mgr, name, kind);
        if (_cap.Armed && (nuint)rec > 0x10000) {
            int* hdr = *(int**)((byte*)rec + 0x94);
            if (hdr != null) { _cap = _cap.Took((nint)hdr, hdr[1]); }
        }
        return rec;
    }

    // ---- battle: the dispatcher, TOSeq layers, deferred cursors ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_btl_window() {
        _btl_window_depth++;
        try { return (_btl_window_next ??= at<Int0Fn>(OFF_BTL_WINDOW).chain_from(h_btl_window).fnptr!)(); }
        finally { _btl_window_depth--; }
    }

    private static bool limit_window_up() =>
        *FhUtil.ptr_at<short>(OFF_LIMIT_AURON) != 0 || *FhUtil.ptr_at<short>(OFF_LIMIT_LULU) != 0
        || *FhUtil.ptr_at<short>(OFF_LIMIT_TIDUS) != 0 || *FhUtil.ptr_at<byte>(OFF_LIMIT_WAKKA) != 0;

    /// <summary>TOSeqDraw called by the battle dispatcher itself (no group pushed yet): the command menu's TOSeq layers
    ///     (battle.command), or with a limit window up the Overdrive layers (battle.limit, centred). Elsewhere (the Wakka
    ///     limit window's own call, menus) it keeps the caller's group.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_seq_draw(int i, int a, int b) {
        Int3Fn orig = _seq_draw_next ??= at<Int3Fn>(OFF_SEQ_DRAW).chain_from(h_seq_draw).fnptr!;
        if (_btl_window_depth == 0 || _group_depth != 0) { return orig(i, a, b); }
        push(limit_window_up() ? _gid_limit : _gid_command);
        try { return orig(i, a, b); }
        finally { pop(); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_set_cur_pos(int kind, int x, int y) {
        short* count = FhUtil.ptr_at<short>(OFF_CUR_POS_COUNT);
        int before = *count;
        int r = (_set_cur_pos_next ??= at<Int3Fn>(OFF_SET_CUR_POS).chain_from(h_set_cur_pos).fnptr!)(kind, x, y);
        _cursors.Queued(before, *count, current_group());
        return r;
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_draw_cursors() {
        int was = _cursors.BeginDraw();
        try { return (_draw_cursors_next ??= at<Int0Fn>(OFF_DRAW_CURSORS).chain_from(h_draw_cursors).fnptr!)(); }
        finally { _cursors.EndDraw(was); }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_shape_cursor(int kind, int x, int y) {
        Int3Fn orig = _shape_cursor_next ??= at<Int3Fn>(OFF_SHAPE_CURSOR).chain_from(h_shape_cursor).fnptr!;
        int g = _cursors.NextShape();
        if (g == CursorSlots.NONE) { return orig(kind, x, y); }
        push(g);
        try { return orig(kind, x, y); }
        finally { pop(); }
    }

    // ---- Iggy: the autosave chocobo ----

    private const nint OFF_IGGY_SET_FIELDS = 0x63DD00;          // 0x00a3dd00 thiscall(player = menu +0x6c; x, y, w, h) ret 0x10: stores the
                                                                // player's rect (+0x14 x, +0x18 y, +0xc w, +0x10 h), as IggyMenu_setViewport's tail does (0x00a28fde)

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] private delegate void IggySetFieldsFn(nint player, int x, int y, int w, int h);
    private static IggySetFieldsFn? _iggy_set_fields;             // not hooked here: the function's entry (resolved once)

    private static void iggy_set_fields(nint menu, int x, int y, int w, int h) {
        nint player = *(nint*)(menu + 0x6C);
        if (player == 0) { return; }
        (_iggy_set_fields ??= at<IggySetFieldsFn>(off_iggy_set_fields).fnptr!)(player, x, y, w, h);
    }

    /// <summary>IggyMenu_setViewport: every Iggy movie's rect from the manager's rect and its own fractions. For the
    ///     autosave chocobo (scene +0x10ddc FFX / +0x10008 FFX-2) the result is moved by system.autosave_icon's shift.</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvThiscall)])]
    private int h_iggy_menu_viewport(nint menu, int x, int y, int w, int h) {
        IggyMenuViewportFn orig = _iggy_menu_viewport_next ??= at<IggyMenuViewportFn>(off_iggy_menu_vp).chain_from(h_iggy_menu_viewport).fnptr!;
        int rv = orig(menu, x, y, w, h);
        try {
            byte* scene = *(byte**)FhUtil.ptr_at<nint>(off_g_scene);
            if (scene == null || menu == 0 || menu != *(nint*)(scene + scene_autosave_menu)) { return rv; }
            int dx = _autosave_dx_px;
            _autosave_menu = menu;
            _autosave_dx_applied = dx;
            int dy = _autosave_dy_applied = _autosave_dy_px;
            if (dx == 0 && dy == 0) { return rv; }
            int* r = (int*)(menu + 0x84);
            r[0] += dx; r[1] += dy;
            iggy_set_fields(menu, r[0], r[1], r[2], r[3]);
        }
        catch (Exception e) { _logger.Error($"iggy viewport: {e.Message}"); }
        return rv;
    }

    // ---- blitzball: event sprites (plates, TIME/score) ----

    private const nint OFF_VFX_ATEL_SHP = 0x3196F0;         // 0x007196f0 updateVFXRenderDataAtelShp, cdecl(slot, sprite*, shapes, obj, shape) -> int
    private const nint OFF_VFX_RENDER_DATA = 0x2453D0;      // 0x006453d0 graphicVFXGetRenderDataByInstance, cdecl(lo, hi) -> render data
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int AtelShpFn(int lo, int hi, nint shapes, nint obj, int shape);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint RenderDataFn(int lo, int hi);
    private AtelShpFn? _nx_atel_shp;
    private RenderDataFn? _render_data;                     // not hooked: resolved once (re-review L1)
    private int _gid_blitz_plates = -1, _gid_blitz_score = -1;

    /// <summary>AtelExecDrawShape 0x00874420 calls this once per shown event sprite (lo = the sprite slot, hi = its
    ///     record at g_EventSprites 0x01327148 + 0x1c slot + 0xa, the six render instances lo + 10000 k). It writes the
    ///     translation (render data +0x30, +0x34: 1920 x 1080 UI units about the centre, from graphicFontGetScreenWH's
    ///     constants, at any window size) from the object's matrix when obj is set; in blitzball the plate and
    ///     TIME/score sprites then move by their group's shift in UI units (BlitzHud.SpriteDx).</summary>
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_atel_shp(int lo, int hi, nint shapes, nint obj, int shape) {
        int rv = (_nx_atel_shp ??= at<AtelShpFn>(OFF_VFX_ATEL_SHP).chain_from(h_atel_shp).fnptr!)(lo, hi, shapes, obj, shape);
        // step 7 (L1): also while a consumer's callback places a blitz group in a picture without the UI fix (_any_shift)
        if ((!_ui_active && !_measure_ui && !_any_shift) || obj == 0 || !in_blitz()) { return rv; }
        string? id = BlitzHud.SpriteGroup(lo);
        if (id == null) { return rv; }
        int g = ReferenceEquals(id, UiGroups.BlitzScore)
            ? (_gid_blitz_score < 0 ? _gid_blitz_score = gid(id) : _gid_blitz_score)
            : (_gid_blitz_plates < 0 ? _gid_blitz_plates = gid(id) : _gid_blitz_plates);
        float dx = BlitzHud.SpriteDx(_shifts[g]);
        float dy = _shifts[g].Hidden ? 0f : _shifts[g].Dy;
        // Only edit geometry rebuilt by this call. Bit 3 reuses a dynamic buffer without rewriting its vertices.
        byte* shape_record = shapes == 0 ? null : (byte*)shapes + *(short*)(shapes + 0x10 + (ushort)shape * 8);
        bool fresh = shape_record != null && (*shape_record & 8) == 0;
        RenderDataFn rd = vfx_render_data();
        for (int k = 0; k < 60000; k += 10000) {
            float* m = (float*)rd(lo + k, hi);
            if (m != null) {
                if (_measure_ui) { measure_vfx(g, m); }
                if (_ui_active && fresh) { clip_stock_sprite(m); }
                m[0xc] += dx; m[0xd] += dy;
            }
        }
        return rv;
    }

    private RenderDataFn vfx_render_data() => _render_data ??= at<RenderDataFn>(OFF_VFX_RENDER_DATA).fnptr!;

    // ---- field minimap ----

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private void h_guide_update(nint guide, int show) {
        var next = _guide_update_next ??= at<GuideUpdateFn>(OFF_GUIDE_UPDATE).chain_from(h_guide_update).fnptr!;
        if (!_ui_active && !_measure_ui) { next(guide, show); return; }
        nint outer = _active_guide;
        _active_guide = guide;
        push(_gid_minimap);
        try { next(guide, show); } finally { pop(); _active_guide = outer; }
    }

    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private int h_vfx_rects(int lo, int hi, nint rects) {
        int result = (_vfx_rects_next ??= at<VfxRectsFn>(OFF_VFX_RECTS).chain_from(h_vfx_rects).fnptr!)(lo, hi, rects);
        if (result == 0 || !_ui_active || _active_guide == 0 || (_minimap_dx == 0 && _minimap_dy == 0)) { return result; }
        // rcbgGuideUpdateWalk (0x0091ecb0) identifies the fog by (program, guide + sign(program)). The successful
        // rect update has just copied its stock matrix to the render record. Move it before graphicVFX2DUpdate.
        if (hi != _active_guide + (lo >> 31) || lo != *FhUtil.ptr_at<int>(OFF_PPP_PROGRAM)) { return result; }
        float* data = (float*)vfx_render_data()(lo, hi);
        if (data != null) { data[12] += _minimap_dx; data[13] += _minimap_dy; }
        return result;
    }
}
