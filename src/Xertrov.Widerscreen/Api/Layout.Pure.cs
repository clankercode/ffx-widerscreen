// The layout layer (design section 5, API 1.2): every UI group's placement is computed by widerscreen (its natural
// anchor, moved toward the screen edge by the ui.spread setting) and then passed through the layout callbacks other
// mods register, in priority order. A callback may move a group, rescale it uniformly, pin it to another edge, change
// its spread or hide it. Plain data only, so consumers and tests compile without the game. Additive only: the records
// here have no positional constructor or Deconstruct; new members are optional init-only properties.

namespace Xertrov.Widerscreen.Api;

/// <summary>Where a UI group sits vertically on a screen taller than 16:9 (used from step 5b; on a wide screen the
///     vertical extent is 0, so it changes nothing yet).</summary>
public enum VerticalAnchor {
    Top = 0,
    Centre = 1,
    Bottom = 2,
}

/// <summary>A UI group's placement. The group is laid out by the game in the centred 16:9 box (1920 x 1080 UI units);
///     the placement moves it by <c>Spread x anchor x extent + Offset</c> per axis (anchor -1 left/top, 0 centre, +1
///     right/bottom; the extent is how far the screen reaches past the box on that side, see
///     <see cref="UiLayoutContext.ExtentX"/>), after scaling it by <see cref="Scale"/> about the anchored edge of the
///     box (the left edge's middle for <see cref="Anchor.Left"/>, the box centre for centre, ...).</summary>
/// <remarks>Build it with an object initializer or <c>with</c>; members a consumer does not set keep their defaults
///     (centre, spread 0, no offset, scale 1, shown): the identity.</remarks>
public sealed record UiPlacement {
    /// <summary>Horizontal anchor.</summary>
    public Anchor Anchor { get; init; } = Anchor.Centre;
    /// <summary>Vertical anchor (taller windows, step 5b).</summary>
    public VerticalAnchor VerticalAnchor { get; init; } = VerticalAnchor.Centre;
    /// <summary>How far toward the anchored edge the group moves, 0 (stays in the 16:9 box) to 1 (at the edge). The
    ///     default placement carries the <c>ui.spread</c> setting (0 with <c>ui.anchor = centre16x9</c>).</summary>
    public float Spread { get; init; }
    /// <summary>An extra shift in UI units (1920 across the 16:9 box), x to the right.</summary>
    public float OffsetX { get; init; }
    /// <summary>An extra shift in UI units (1080 down the 16:9 box), y downward.</summary>
    public float OffsetY { get; init; }
    /// <summary>A uniform scale about the anchored edge of the box. 1 = the game's size. Never stretches: x and y
    ///     take the same factor.</summary>
    public float Scale { get; init; } = 1f;
    /// <summary>Whether the group is hidden (its quads are collapsed, nothing is drawn).</summary>
    public bool Hidden { get; init; }
    /// <summary>Set by widerscreen on the placements it reports (<see cref="IWiderscreenLayout.GetPlacement"/>): whether
    ///     this placement is what the group is drawn with. False for a group widerscreen does not place (no hook marks
    ///     it yet, see <see cref="IWiderscreenLayout.IsPlaced"/>; the identity is reported), false when a callback
    ///     asked for something the group cannot do (a scale or hide on the minimap or the autosave icon, which take
    ///     only offsets; an offset for the minimap while the UI is not widened, API 1.4): the reported placement is
    ///     then what is applied, and false while widerscreen's writer hooks are not installed (the identity is
    ///     reported; API 1.4, it said true before). Ignored on input. API 1.2.</summary>
    public bool IsApplied { get; init; }

    /// <summary>The identity: the group exactly where the game draws it.</summary>
    public static readonly UiPlacement Identity = new();
}

/// <summary>What a layout callback is told about the group it is placing.</summary>
/// <remarks>Additive only: read it by property.</remarks>
public sealed record UiLayoutContext {
    /// <summary>The group id (<see cref="UiGroups"/>).</summary>
    public required string GroupId { get; init; }
    /// <summary>The screen layout in force (render size, 16:9 box, UI region, anchor mode).</summary>
    public required ScreenLayout Layout { get; init; }
    /// <summary>How far the UI region reaches past the 16:9 box on each side, in UI units: (1080 x aspect - 1920) / 2
    ///     while the UI is widened (0 otherwise). 0 in a 16:9 picture, in dependency-only mode and with fix.ui off.</summary>
    public float ExtentX { get; init; }
    /// <summary>The same above and below the box: (1920 / aspect - 1080) / 2 in a tall UI target; zero otherwise.</summary>
    public float ExtentY { get; init; }
    /// <summary>The spread in force (automatic or manual, see <see cref="IWiderscreenLayout.UiSpread"/>; 0 with
    ///     ui.anchor = centre16x9).</summary>
    public float Spread { get; init; }
}

/// <summary>A layout callback: gets the placement so far (widerscreen's default, then each earlier callback's result)
///     and returns the placement to use. Return <paramref name="current"/> to leave the group alone. Runs on the game
///     thread once per game update per group while widerscreen's UI writer hooks are installed, in every picture and
///     mode: full or dependency-only, wide, tall or pillarboxed (API 1.4; to 1.3 it ran only while the UI was widened,
///     and for <see cref="UiGroups.MsgMovieText"/> while a movie played with fix.ui on). An offset, a scale or a hide is
///     drawn in every picture; a spread moves a group only while the UI is widened (mode full, fix.ui on, a wide or
///     tall 3D scene: elsewhere the extents and the spread are 0), and so does an offset for
///     <see cref="UiGroups.FieldMinimap"/> (see <see cref="IWiderscreenLayout.GetPlacement"/>). Keep it cheap and never
///     throw (a callback that throws is skipped and logged once).</summary>
public delegate UiPlacement UiLayoutCallback(UiLayoutContext context, UiPlacement current);

/// <summary>The layout layer of the live widerscreen module (API 1.2). The module implements this interface next to
///     <see cref="IWiderscreen"/>; check <see cref="IWiderscreen.ApiMinor"/> &gt;= 2 before casting.</summary>
public interface IWiderscreenLayout {
    /// <summary>The spread in force: the automatic value for this picture's aspect (ui.spread.auto, the default) or the
    ///     manual ui.spread; 0 with ui.anchor = centre16x9, or while the UI is not widened.</summary>
    float UiSpread { get; }

    /// <summary>Registers a layout callback. Lower <paramref name="priority"/> runs first; equal priorities run in
    ///     registration order. Widerscreen's own placement is computed before every callback. Dispose the result to
    ///     unregister. Takes effect at the next game update.</summary>
    IDisposable RegisterLayout(UiLayoutCallback callback, int priority = 0);

    /// <summary>The placement the group is drawn with, after every callback (the identity for an unknown id, a group
    ///     widerscreen does not place, or before the first game update). Callbacks run in every picture and mode while
    ///     widerscreen's writer hooks are installed (API 1.4; to 1.3 only while the UI was widened, and for
    ///     msg.movie_text while a movie played with fix.ui on). Widerscreen's own default moves nothing outside a
    ///     widened UI (its spread and the extents are 0 there): without a callback nothing moves in a 16:9 picture or
    ///     in dependency-only mode. An offset for field.minimap is honoured only while the UI is widened; elsewhere
    ///     the identity is reported (the 3D map follows its panel only through the widened minimap camera). What a
    ///     callback asked for and the group cannot do is left out (see <see cref="UiPlacement.IsApplied"/>); while
    ///     widerscreen's writer hooks are not installed the identity is reported with <see cref="UiPlacement.IsApplied"/>
    ///     false (API 1.4). Safe from any thread.</summary>
    UiPlacement GetPlacement(string group_id);

    /// <summary>Whether widerscreen places <paramref name="group_id"/>: some hook marks its draws, so a placement for it
    ///     takes effect (API 1.2). Placed: battle.command, battle.command_right, battle.party_hp, battle.turn_order,
    ///     battle.help, battle.info, battle.simple_help, battle.limit, battle.scan, msg.window, msg.choice, menu.main,
    ///     blitz.narration, blitz.choices, msg.movie_text (while a movie plays), and with offsets only (no scale or
    ///     hide) system.autosave_icon, blitz.plates and blitz.score; field.minimap takes offsets only, and only while
    ///     the UI is widened (API 1.4). The others are reserved ids: callbacks still see them, nothing moves.</summary>
    bool IsPlaced(string group_id);
}
