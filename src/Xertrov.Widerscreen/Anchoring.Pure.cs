// Pure maths behind step 5 (anchoring and ui.spread): each UI group's natural anchor, the spread extent, a placement
// resolved into a vertex transform (in whole screen pixels, so a moved group keeps its pixels), the layout callbacks'
// pipeline, and the minimap's anchored offsets. No Fahrenheit or game types.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step5.md, FFX.exe build 25501027; UEWASM lane ffx-uiwide for the
// same game, aspect note 8.7):
// - Tk vertices are written in a 1920 x 1080 UI space centred on the box (x -960..960, y -540..540, y grows downward:
//   graphicDrawUIElement 0x0063eee0 writes PS2 y * 2.5961537 - 540). So a group moves by ADDING (dx, dy).
// - The UI camera spans 1080 x aspect UI units across the target (half-height 540), so one UI unit is H / 1080 pixels
//   and the target reaches (1080 x aspect - 1920) / 2 units past the box on each side.
// - The field minimap's guide offset (rcbgGuideGetScreen 0x0091da30) runs 4/3 PS2 units per box unit: a box-unit shift
//   of d UI units is d x 512 / 1920 x 4 / 3 guide units (aspect note 8.7, a live sweep: only 4/3 lines the panel up
//   with the map).

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>Each group's natural anchor (census section 4, the browser build's layout: command and help left, the HP
///     list and the turn order right, everything else centred).</summary>
internal static class UiAnchors {
    public static (Anchor X, VerticalAnchor Y) Natural(string id) => id switch {
        UiGroups.BattleCommand or UiGroups.BattleCommandRight => (Anchor.Left, VerticalAnchor.Bottom),
        UiGroups.MsgMovieText => (Anchor.Centre, VerticalAnchor.Bottom),
        UiGroups.BattlePartyHp => (Anchor.Right, VerticalAnchor.Bottom),
        UiGroups.BattleTurnOrder => (Anchor.Right, VerticalAnchor.Top),
        UiGroups.BattleHelp => (Anchor.Left, VerticalAnchor.Top),
        UiGroups.BattleSimpleHelp => (Anchor.Centre, VerticalAnchor.Top),
        UiGroups.BattleInfo => (Anchor.Centre, VerticalAnchor.Top),
        UiGroups.SystemAutosaveIcon => (Anchor.Right, VerticalAnchor.Bottom),
        UiGroups.BlitzPlates => (Anchor.Right, VerticalAnchor.Top),
        UiGroups.BlitzScore => (Anchor.Right, VerticalAnchor.Bottom),
        UiGroups.BlitzNarration => (Anchor.Left, VerticalAnchor.Bottom),
        UiGroups.BlitzChoices => (Anchor.Left, VerticalAnchor.Top),
        _ => (Anchor.Centre, VerticalAnchor.Centre),
    };

    /// <summary>The field minimap's anchor from the game's own minimap type (scene +0x74: 1, 2 left; 3, 4 right). In
    ///     blitzball (scene +0x0 set) always right, with the TIME/score box (blitz.score): the blitz minimap only has a
    ///     right-hand place (getMinimapViewportX 0x0065e3f0 has a blitz x base for types 3/4 only), and its type is not a
    ///     safe guide there. rcPrimDraw2D 0x00925f80 sets the type from where the panel quad is drawn (a quad >= 100
    ///     wide starting left of x 256: 1/2, else 3/4), so the type can still say 1 from the field when the match
    ///     starts. Anchoring by it then shifts the panel left, the shifted draw keeps the type at 1, and the panel stays
    ///     on the wrong side with its content scissored away (live, fix round 1: TIME 00:01 at 21:9 and 32:9).
    ///     Anchored right, the panel is drawn right of the centre and the game sets type 3 on the next frame.</summary>
    public static Anchor Minimap(int type, bool blitz = false) => blitz ? Anchor.Right : type switch {
        1 or 2 => Anchor.Left,
        3 or 4 => Anchor.Right,
        _ => Anchor.Centre,
    };

    public static int Sign(Anchor a) => a switch { Anchor.Left => -1, Anchor.Right => 1, _ => 0 };
    public static VerticalAnchor MinimapVertical(int type, bool blitz) => blitz ? VerticalAnchor.Bottom : type switch {
        1 or 3 => VerticalAnchor.Top,
        2 or 4 => VerticalAnchor.Bottom,
        _ => VerticalAnchor.Centre,
    };

    public static int Sign(VerticalAnchor a) => a switch { VerticalAnchor.Top => -1, VerticalAnchor.Bottom => 1, _ => 0 };
}

/// <summary>The blitzball match HUD (ff33 research/ffx/2026-12-02-widerscreen-blitzhud.md, event script bltz0000):
///     event sprites by slot, and the TO windows by index while g_AtelEventBltzFlag 0x01327100 is set.</summary>
internal static class BlitzHud {
    /// <summary>The plate sprites' slot bases (bars, plate parts, digit columns): rows 0..6 at base + row.</summary>
    private static readonly int[] PLATE_BASES = [0, 9, 17, 24, 31, 38, 45, 52, 59, 66, 73, 80, 87, 94, 101, 108];

    /// <summary>The group of event sprite <paramref name="slot"/> in blitzball: the plates, the TIME/score box (team
    ///     logo 8, TIME 115, score and clock digits 116..123), or none.</summary>
    public static string? SpriteGroup(int slot) {
        if (slot == 8 || slot is >= 115 and <= 123) { return UiGroups.BlitzScore; }
        foreach (int b in PLATE_BASES) { if (slot >= b && slot <= b + 6) { return UiGroups.BlitzPlates; } }
        return null;
    }

    /// <summary>The group of TO message window <paramref name="window"/> in blitzball (its left edge
    ///     <paramref name="x0"/> in PS2 units): 4 and 5 the plate names, 6 the narration, 0 a top-left list (choices)
    ///     or, centred, the Movement/Forfeit prompt and the halftime lines (null: the caller's own group).</summary>
    public static string? WindowGroup(int window, float x0) => window switch {
        4 or 5 => UiGroups.BlitzPlates,
        6 => UiGroups.BlitzNarration,
        0 when x0 < CHOICE_LEFT_MAX => UiGroups.BlitzChoices,
        _ => null,
    };

    /// <summary>The x change for a blitz event sprite's render data (+0x30, the translation). updateVFXRenderDataAtelShp
    ///     0x007196f0 writes it as x * W / 512 - W / 2 with W from graphicFontGetScreenWH 0x00640db0, which returns the
    ///     constants 1920 x 1080: the translation is in 1920 x 1080 UI units at every window size (the 2D VFX camera has
    ///     the UI camera's aspect), so the group's shift goes in as is, in UI units, never times pixels per unit (that
    ///     moved the bars H/1080 times too far at 1440 high: fix round 1 re-review M1). Hidden or no shift: 0.</summary>
    public static float SpriteDx(GroupShift s) => s.Hidden || !float.IsFinite(s.Dx) ? 0f : s.Dx;

    /// <summary>Window 0's left edge below this (PS2 units) is a top-left list (script x 35, clamped to 38.4; the
    ///     Formation list at 180): the centred prompts sit at 256 - w/2, well right of it for their widths.</summary>
    public const float CHOICE_LEFT_MAX = 200f;
}

/// <summary>The group a nested draw is marked with. A window draw (the TODrawWindow / TODrawMessage hooks) takes its own
///     group even inside another pushed group, so the Tk quads it draws are tagged with it; inside msg.movie_text it keeps
///     that group (fix round 1 re-review M2); and a top-level message window while a movie plays is the FMV subtitle
///     (step 6c), unless a Tk menu is open (<see cref="Subtitle"/>).</summary>
internal static class GroupStack {
    public const int NO_GROUP = -1;

    /// <summary>The group for a TO window draw (the TODrawWindow / TODrawMessage hooks) whose own group is
    ///     <paramref name="own"/>, while <paramref name="current"/> is the innermost pushed group (<see cref="NO_GROUP"/>
    ///     for none). Inside the movie subtitle's draw (<paramref name="current"/> is <paramref name="movie_text"/>) it
    ///     stays there. Step 6c: TODrawMessageWindow draws the message windows at top level (nothing pushed), and while a
    ///     movie plays that window is the FMV subtitle, so with <paramref name="movie_subtitle"/> it takes
    ///     <paramref name="movie_text"/>; everything else keeps its own group.</summary>
    public static int Window(int current, int own, int msg_window, int movie_text, bool movie_subtitle) =>
        current == movie_text ? movie_text
        : current == NO_GROUP && own == msg_window && movie_subtitle ? movie_text
        : own;

    /// <summary>Whether a top-level message window is the FMV subtitle now: the player's playing byte is set and the
    ///     Tk menu loop is not running (step 6c follow-up, re-review L1). A Tk menu opened over a movie pauses the
    ///     video without clearing that byte (TkMenuMainLoop 0x008a9ca0, PhyFMVPlayerManager_pauseMovie 0x006da4b0) and
    ///     draws its own message windows at top level (TODrawMessageWindowForMenu 0x008abe40): they would take the
    ///     subtitle's placement. g_MovieFading (0x01340824) is set from the menu's open frame to its closing frame, by
    ///     that function only; while it is set Sg_MainLoop skips its TODrawMessageWindow call (jump 0x00820cc2 to
    ///     0x008216bf), so no subtitle is drawn then.</summary>
    public static bool Subtitle(bool fmv_playing, bool tk_menu_open) => fmv_playing && !tk_menu_open;
}

/// <summary>Which groups widerscreen places, and what each can do (review M2).</summary>
internal static class UiGroupSupport {
    /// <summary>What a placed group honours.</summary>
    [Flags]
    internal enum Caps { None = 0, Offset = 1, Scale = 2, Hide = 4, All = Offset | Scale | Hide }

    /// <summary>The groups a hook marks (Tk quads: everything; the minimap and the autosave icon: offsets only).
    ///     menu.backdrop is not here: fills always draw full width, outside every group (L8).</summary>
    public static Caps Of(string id) => id switch {
        UiGroups.BattleCommand or UiGroups.BattleCommandRight or UiGroups.BattlePartyHp or UiGroups.BattleTurnOrder
            or UiGroups.BattleHelp or UiGroups.BattleInfo or UiGroups.BattleSimpleHelp or UiGroups.BattleLimit
            or UiGroups.BattleScan or UiGroups.MsgWindow or UiGroups.MsgChoice
            or UiGroups.MenuMain => Caps.All,
        // msg.movie_text (the FMV subtitle): step 6c found the draw that reaches the Tk record path (TODrawWindow /
        // TODrawMessage at top level while a movie plays; the old TODrawMovieMessage hook never ran on PC) and hooks
        // it. Shown live (lane 6d, step 6 fix round 1): a layout callback's offset moves the subtitle. The group is on
        // only while a movie plays (update_anchor), inside the movie's 16:9 picture
        UiGroups.MsgMovieText => Caps.All,
        UiGroups.BlitzNarration or UiGroups.BlitzChoices => Caps.All,
        // plates mix Tk names and event sprites (offset only), so the pair takes offsets only and stays together
        UiGroups.FieldMinimap or UiGroups.SystemAutosaveIcon or UiGroups.BlitzPlates or UiGroups.BlitzScore => Caps.Offset,
        _ => Caps.None,
    };

    public static bool IsPlaced(string id) => Of(id) != Caps.None;

    /// <summary>The placement as applied: the identity for a group not placed, or one that cannot be drawn now
    ///     (<see cref="LayoutScope.CanDraw"/>; nothing moves then: design L2); a scale or hide the group cannot do is
    ///     dropped. <see cref="UiPlacement.IsApplied"/> says whether nothing had to be dropped and the group is drawn
    ///     with it.</summary>
    public static UiPlacement Applied(string id, UiPlacement wanted, bool drawable) {
        Caps c = Of(id);
        if (c == Caps.None || !drawable) { return UiPlacement.Identity; }
        UiPlacement p = wanted;
        bool ok = true;
        if ((c & Caps.Scale) == 0 && p.Scale != 1f) { p = p with { Scale = 1f }; ok = false; }
        if ((c & Caps.Hide) == 0 && p.Hidden) { p = p with { Hidden = false }; ok = false; }
        return p with { IsApplied = ok };
    }
}

/// <summary>Step 7 (design 2.1, 2.7 and L1): which placements are honoured in a picture. A consumer's placement for a
///     placed group is drawn in every picture and mode while the writer hooks are installed: full or dependency-only,
///     wide, tall or pillarboxed. One exception: the field minimap's 3D content follows its panel only through step 4's
///     widened minimap camera (<see cref="MinimapAnchor.ProjM20"/> is 0 at the stock aspect), so in a picture without
///     the UI fix an offset there is reported as not applied instead of moving the panel without its map.</summary>
internal static class LayoutScope {
    public static bool CanDraw(string id, bool hooks_installed, bool ui_active) =>
        hooks_installed && (ui_active || id != UiGroups.FieldMinimap);
}

/// <summary>One update's placements and shifts for every group (the loop of update_anchor, without the game).</summary>
internal static class AnchorPlacer {
    internal sealed record Result(UiPlacement[] Placements, GroupShift[] Shifts, bool Any) {
        public UiPlacement Placement(string id) => Placements[Math.Max(0, UiGroups.IndexOf(id))];
        public GroupShift Shift(string id) => Shifts[Math.Max(0, UiGroups.IndexOf(id))];
    }

    /// <param name="layout">The screen layout in force (goes into each callback's context).</param>
    /// <param name="pipeline">The registered callbacks; run for every group when <paramref name="run_callbacks"/>.</param>
    /// <param name="run_callbacks">Whether to run the callbacks (widerscreen registers none itself: false when a
    ///     consumer has none, so the default placements resolve without a callback each).</param>
    /// <param name="ui_active">The UI fix applies (mode full, fix.ui on, a wide or tall 3D scene): the extents and
    ///     <paramref name="spread"/> are live and widerscreen's own default placement moves the groups.</param>
    /// <param name="hooks_installed">Widerscreen's writer hooks are installed (nothing moves without them).</param>
    /// <param name="spread">The spread in force (0 outside the widened UI).</param>
    /// <param name="ex">How far the UI region reaches past the 16:9 box at each side, in UI units.</param>
    /// <param name="ey">The same above and below the box.</param>
    /// <param name="ppu">Screen pixels per UI unit (shifts are snapped to whole pixels).</param>
    /// <param name="mm_type">The game's own minimap type (1, 2 left; 3, 4 right): the field minimap's anchor.</param>
    /// <param name="blitz">A blitzball match is on: the minimap anchors right, with the TIME/score box.</param>
    /// <param name="on_error">Receives a throwing callback's registration number, the group it was placing and its error.</param>
    public static Result Compute(ScreenLayout layout, LayoutPipeline pipeline, bool run_callbacks,
                                 bool ui_active, bool hooks_installed, float spread, float ex, float ey, float ppu,
                                 int mm_type, bool blitz, Action<long, string, Exception>? on_error = null) {
        int n = UiGroups.All.Count;
        var shifts = new GroupShift[n];
        var placements = new UiPlacement[n];
        bool any = false;
        for (int i = 0; i < n; i++) {
            string id = UiGroups.All[i];
            (Anchor ax, VerticalAnchor ay) = id == UiGroups.FieldMinimap
                ? (UiAnchors.Minimap(mm_type, blitz), UiAnchors.MinimapVertical(mm_type, blitz))
                : UiAnchors.Natural(id);
            // widerscreen's default: the natural anchor, moved by the spread (0 where the UI is not widened)
            UiPlacement p = new() { Anchor = ax, VerticalAnchor = ay, Spread = spread };
            // step 7 (L1): with a callback registered the callbacks run in every picture, so a consumer's move does not
            // vanish in a pre-rendered room or in dependency-only mode; without one the default resolves to the
            // identity wherever the extents and the spread are 0
            if (run_callbacks) {
                var ctx = new UiLayoutContext { GroupId = id, Layout = layout, ExtentX = ex, ExtentY = ey, Spread = spread };
                p = pipeline.Run(ctx, p, on_error) ?? p;       // Run reports a throwing callback with its number and the group
            }
            p = UiGroupSupport.Applied(id, p, LayoutScope.CanDraw(id, hooks_installed, ui_active));   // what this group can be drawn with
            placements[i] = p;
            GroupShift s = GroupShift.Resolve(p, ex, ey, ppu);
            shifts[i] = s;
            any |= !s.IsIdentity && id != UiGroups.FieldMinimap;
        }
        return new(placements, shifts, any);
    }
}

/// <summary>The ui.spread maths.</summary>
internal static class SpreadMath {
    public const float UI_W = 1920f, UI_H = 1080f;

    // Both common 21:9 modes (64:27 and the slightly wider 43:18) receive the exact 21:9 preset.
    internal const double ASPECT_64X27 = 64.0 / 27.0;
    private const double ASPECT_3440X1440 = 43.0 / 18.0;
    private const double LEGACY_TALL_END = 21.0 / 9.0;
    public const double ASPECT_32X9 = 32.0 / 9.0;

    /// <summary>The spread in force for <paramref name="target"/>: 0 with ui.anchor = centre16x9; with ui.spread.auto
    ///     (Max 2026-12-02) <see cref="Auto"/> of the target's aspect; else the manual ui.spread. Clamped to 0..1 (NaN:
    ///     0).</summary>
    public static float Effective(WsConfig cfg, SizeI target, double elapsedSeconds = 0) {
        if (cfg.AnchorMode == UiAnchorMode.Centre16x9) { return 0f; }
        if (float.IsFinite(cfg.UiSpreadSweepSeconds) && cfg.UiSpreadSweepSeconds > 0f && double.IsFinite(elapsedSeconds)) {
            double phase = (elapsedSeconds % cfg.UiSpreadSweepSeconds) / cfg.UiSpreadSweepSeconds;
            return (float)((1.0 - Math.Cos(2.0 * Math.PI * phase)) / 2.0);
        }
        float t = cfg.UiSpreadAuto
            ? Auto(target.IsEmpty ? ASPECT_64X27 : (double)target.W / target.H, cfg.UiSpread21x9, cfg.UiSpread32x9, cfg.UiSpreadCurve)
            : cfg.UiSpread;
        return !(t > 0f) ? 0f : Math.Min(t, 1f);
    }

    /// <summary>Automatic spread eases from the common 21:9 modes to 32:9. Tall targets keep the former linear
    ///     reciprocal-aspect curve with its exact 21:9 lower endpoint.</summary>
    public static float Auto(double aspect, float at21x9, float at32x9, int curve = 0) {
        if (!double.IsFinite(aspect)) { return at21x9; }
        bool tall = aspect > 0.0 && aspect < 16.0 / 9;
        if (tall) { aspect = (16.0 / 9) * (16.0 / 9) / aspect; }
        double start = tall ? LEGACY_TALL_END : curve switch {
            1 => ASPECT_64X27,
            2 => LEGACY_TALL_END,
            _ => ASPECT_3440X1440,
        };
        double f = Math.Clamp((aspect - start) / (ASPECT_32X9 - start), 0.0, 1.0);
        if (!tall && curve is not (1 or 2)) { f = f * f * (3.0 - 2.0 * f); }
        return (float)(at21x9 + (at32x9 - at21x9) * f);
    }

    /// <summary>How far a target reaches past the centred 16:9 box, in UI units, each side: x (1080 a - 1920) / 2 for a
    ///     wider target, y (1920 / a - 1080) / 2 for a taller one (a = W / H); 0 on the other axis and for 16:9.</summary>
    public static (float X, float Y) Extent(SizeI target) {
        if (target.IsEmpty) { return (0f, 0f); }
        double a = (double)target.W / target.H;
        return ((float)Math.Max(0.0, (UI_H * a - UI_W) / 2.0), (float)Math.Max(0.0, (UI_W / a - UI_H) / 2.0));
    }

    /// <summary>Screen pixels per UI unit in <paramref name="target"/> (the UI camera's half-height is 540).</summary>
    public static float PixelsPerUnit(SizeI target) => target.IsEmpty ? 1f : Math.Min(target.W / UI_W, target.H / UI_H);
}

/// <summary>A resolved placement: what the Tk writers do to each vertex of the group (x' = px + (x - px) s + dx, the
///     same for y), in UI units. The shift is a whole number of screen pixels, so a moved group keeps its pixels.</summary>
internal readonly record struct GroupShift(float Dx, float Dy, float Scale, float PivotX, float PivotY, bool Hidden) {
    public static readonly GroupShift Identity = new(0f, 0f, 1f, 0f, 0f, false);

    public bool IsIdentity => Dx == 0f && Dy == 0f && Scale == 1f && !Hidden;

    public (float X, float Y) Apply(float x, float y) =>
        Scale == 1f ? (x + Dx, y + Dy) : (PivotX + (x - PivotX) * Scale + Dx, PivotY + (y - PivotY) * Scale + Dy);

    /// <summary>Resolves <paramref name="p"/> for extents <paramref name="ex"/>/<paramref name="ey"/> (UI units) at
    ///     <paramref name="px_per_unit"/> screen pixels per unit.</summary>
    public static GroupShift Resolve(UiPlacement p, float ex, float ey, float px_per_unit) {
        if (p.Hidden) { return Identity with { Hidden = true }; }
        float spread = float.IsFinite(p.Spread) ? p.Spread : 0f;
        float raw_x = spread * UiAnchors.Sign(p.Anchor) * ex + (float.IsFinite(p.OffsetX) ? p.OffsetX : 0f);
        float raw_y = spread * UiAnchors.Sign(p.VerticalAnchor) * ey + (float.IsFinite(p.OffsetY) ? p.OffsetY : 0f);
        float s = float.IsFinite(p.Scale) && p.Scale > 0f ? p.Scale : 1f;
        return new GroupShift(Snap(raw_x, px_per_unit), Snap(raw_y, px_per_unit), s,
                              UiAnchors.Sign(p.Anchor) * SpreadMath.UI_W / 2f,
                              UiAnchors.Sign(p.VerticalAnchor) * SpreadMath.UI_H / 2f, false);
    }

    /// <summary>A shift in UI units rounded to whole screen pixels (0 stays exactly 0).</summary>
    public static float Snap(float units, float px_per_unit) {
        if (units == 0f || !(px_per_unit > 0f)) { return units == 0f ? 0f : units; }
        double px = Math.Round(units * (double)px_per_unit, MidpointRounding.AwayFromZero);
        return px == 0.0 ? 0f : (float)(px / px_per_unit);
    }
}

/// <summary>The registered layout callbacks, run in priority order (then registration order). Thread-safe to add and
///     remove from any thread; <see cref="Run"/> reads an immutable snapshot.</summary>
internal sealed class LayoutPipeline {
    private readonly record struct Entry(int Priority, long Seq, UiLayoutCallback Callback);

    private readonly object _lock = new();
    private Entry[] _entries = [];
    private long _seq;

    public int Count => Volatile.Read(ref _entries).Length;

    public IDisposable Add(UiLayoutCallback callback, int priority) {
        ArgumentNullException.ThrowIfNull(callback);
        Entry e;
        lock (_lock) {
            e = new Entry(priority, ++_seq, callback);
            Volatile.Write(ref _entries, _entries.Append(e).OrderBy(x => x.Priority).ThenBy(x => x.Seq).ToArray());
        }
        return new Registration(this, e.Seq);
    }

    private void remove(long seq) {
        lock (_lock) { Volatile.Write(ref _entries, _entries.Where(x => x.Seq != seq).ToArray()); }
    }

    /// <summary>Runs every callback over <paramref name="start"/>. A callback that throws or returns null is skipped
    ///     (its error goes to <paramref name="on_error"/> with the registration's number and the group it was placing);
    ///     the placement so far carries on.</summary>
    public UiPlacement Run(UiLayoutContext ctx, UiPlacement start, Action<long, string, Exception>? on_error = null) {
        UiPlacement p = start;
        foreach (Entry e in Volatile.Read(ref _entries)) {
            try { p = e.Callback(ctx, p) ?? p; }
            catch (Exception ex) { on_error?.Invoke(e.Seq, ctx.GroupId, ex); }
        }
        return p;
    }

    /// <summary>Review L1: whether an error from registration <paramref name="seq"/> should be logged: the first one
    ///     of each registration only (a callback runs once per group per update).</summary>
    public bool FirstError(long seq) { lock (_logged) { return _logged.Add(seq); } }

    private readonly HashSet<long> _logged = [];

    private sealed class Registration(LayoutPipeline owner, long seq) : IDisposable {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) { owner.remove(seq); } }
    }
}

/// <summary>The field minimap anchored: everything moves by the group's x shift (UI units).</summary>
internal static class MinimapAnchor {
    /// <summary>rcbgGuideGetScreen's x offset change (panel, grid, markers, fog): 4/3 PS2 units per box unit.</summary>
    public static float GuideDx(float dx_ui) => dx_ui == 0f ? 0f : dx_ui * 512f / 1920f * 4f / 3f;

    public static float GuideDy(float dy_ui) => dy_ui * 416f / 1080f;

    /// <summary>The scissor's (and a box viewport's) x change in pixels for a target <paramref name="target"/>.</summary>
    public static int ScissorPx(float dx_ui, SizeI target) => UiPx(dx_ui, target);

    /// <summary>A shift in UI units as whole screen pixels in <paramref name="target"/> (also the Iggy movies' shift).</summary>
    public static int UiPx(float d_ui, SizeI target) =>
        d_ui == 0f ? 0 : (int)Math.Round(d_ui * SpreadMath.PixelsPerUnit(target), MidpointRounding.AwayFromZero);

    /// <summary>The projection entry [2][1] (index 9) for a vertical shift of the panel by <paramref name="dy_ui"/> UI
    ///     units (y down): the content moves dy / 540 box NDC down, i.e. a clip translation of -dy/540/ky in y
    ///     (ky = how much taller the target is than the box: 1 for 16:9 or wider). Built for step 5b, not wired: with
    ///     the camera route the y translation goes in [2][1] = +dy/540/ky (w = -z, as for [2][0]).</summary>
    public static float ProjM21(float dy_ui, double ky = 1.0) =>
        dy_ui == 0f || !(ky > 0) ? 0f : (float)(dy_ui / 540.0 / ky);

    public static float TallProjM21(SizeI target, int type, bool blitz, double ky, float dy_ui) {
        if (ky <= 1.0) { return ProjM21(dy_ui); }
        RectI band = Coordinates.Box16x9(target);
        double centre = MinimapScissor.Top(target, type, blitz) - band.Y + MinimapScissor.Size(band.W, blitz) / 2.0;
        double o = 1.0 - 2.0 * centre / band.H;
        return (float)(o * (1.0 - 1.0 / ky)) + ProjM21(dy_ui, ky);
    }

    /// <summary>The minimap camera's projection entry [2][0] (step 4's clip translation, MinimapContent) with the panel
    ///     moved by <paramref name="dx_ui"/>: the content goes to the panel's new centre o' = o + dx / 960 (box NDC), which
    ///     is o' / k in the wide target's NDC, from its fixed place o.</summary>
    public static float ProjM20(int type, bool blitz, double k, float dx_ui) {
        if (dx_ui == 0f) { return MinimapContent.ProjM20(type, blitz, k); }   // step 4's value, bit for bit
        if (k <= 1.0) { return 0f; }
        double o = MinimapContent.PanelNdc(type, blitz);
        double o2 = o + dx_ui / 960.0;
        return (float)-(o2 / k - o);
    }
}
