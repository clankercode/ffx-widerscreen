// Public API data types (design section 5). Plain data only: no Fahrenheit or game types, so consumer mods and the
// tests compile against them without the game. Additive changes only within a major version (see ApiVersion): new
// enum values, new init-only properties, new types; nothing is removed, renamed, retyped or reordered. The records
// that may grow (WiderscreenState, ScreenLayout, StateChange) have no positional constructor or Deconstruct. SizeI,
// RectI and PointF are complete geometric values and stay positional; they never gain a field.

namespace Xertrov.Widerscreen.Api;

/// <summary>The public API version. A consumer compiled against <c>Major</c> M works with any loaded M.x where
///     x &gt;= the minor it needs; check <see cref="IWiderscreen.ApiMajor"/> / <see cref="IWiderscreen.ApiMinor"/>
///     at runtime (the constants here are baked into the consumer at compile time).</summary>
public static class ApiVersion {
    public const int Major = 1;
    public const int Minor = 4;
    public const string Text = "1.4";
}

/// <summary>A size in pixels (or units of a UI space).</summary>
public readonly record struct SizeI(int W, int H) {
    public static readonly SizeI Zero = new(0, 0);
    public bool IsEmpty => W <= 0 || H <= 0;
    public override string ToString() => $"{W}x{H}";
}

/// <summary>A rectangle in pixels: top-left corner and size.</summary>
public readonly record struct RectI(int X, int Y, int W, int H) {
    public static readonly RectI Empty = new(0, 0, 0, 0);
    public int Right => X + W;
    public int Bottom => Y + H;
    public SizeI Size => new(W, H);
    public override string ToString() => $"{W}x{H}+{X}+{Y}";
}

/// <summary>A 2D point in floats (the game's UI coordinates are floats).</summary>
public readonly record struct PointF(float X, float Y);

/// <summary>The coordinate spaces the game places 2D in, plus screen pixels.</summary>
public enum UiSpace {
    /// <summary>The PS2 virtual screen, 512x416 (the Tk path's native units).</summary>
    Ps2 = 0,
    /// <summary>1280x720 layout units (remapped to Ps2 by <c>graphicUiRemapX/Y</c> 0x006447c0/0x00644800).</summary>
    Ui720 = 1,
    /// <summary>1920x1080 layout units (remapped by <c>graphicUiRemapX2/Y2</c> 0x006447e0/0x00644820); the UI camera's box.</summary>
    Ui1080 = 2,
    /// <summary>Pixels of the swap chain (the render size).</summary>
    Screen = 3,
}

/// <summary>Where a UI group sits horizontally on a screen wider than 16:9.</summary>
public enum Anchor {
    Left = 0,
    Centre = 1,
    Right = 2,
}

/// <summary>The mod's mode setting.</summary>
public enum WiderscreenMode {
    /// <summary>Widerscreen applies its own fixes (each one still has its own switch).</summary>
    Full = 0,
    /// <summary>Widerscreen changes nothing on screen; state, events and helpers still work for other mods.</summary>
    DependencyOnly = 1,
}

/// <summary>The <c>render.aspect</c> setting: which aspect wide 3D scenes use.</summary>
public enum AspectSetting {
    /// <summary>Stock: every scene renders into the largest 16:9 box (pillarboxed or letterboxed).</summary>
    SixteenByNine = 0,
    /// <summary>Wide scenes take the window's aspect.</summary>
    Window = 1,
    /// <summary>Wide scenes take the custom aspect (render.aspect_w : render.aspect_h), fitted into the window.</summary>
    Custom = 2,
}

/// <summary>The <c>ui.anchor</c> setting.</summary>
public enum UiAnchorMode {
    /// <summary>UI groups move to their natural edge (left, right) or stay centred.</summary>
    Edges = 0,
    /// <summary>Every UI group stays in the centred 16:9 box.</summary>
    Centre16x9 = 1,
}

/// <summary>What the 3D view does right now.</summary>
public enum PolicyKind {
    /// <summary>The scene renders into the centred 16:9 box (stock).</summary>
    Pillarbox16x9 = 0,
    /// <summary>The scene fills the window Hor+.</summary>
    Wide = 1,
    /// <summary>The real-time 3D scene fills its target Vert+, with the stock horizontal field of view.</summary>
    Tall = 2,
}

/// <summary>Why the policy is what it is. New reasons may be added in later minor versions.</summary>
public enum PolicyReason {
    /// <summary>Nothing known yet (before the first game frame).</summary>
    Unknown = 0,
    /// <summary>Mode is dependency-only: widerscreen changes nothing.</summary>
    DependencyOnly = 1,
    /// <summary>The render.aspect setting is 16:9.</summary>
    AspectSetting16x9 = 2,
    /// <summary>The effective target is already 16:9 or the render size is unavailable. The enum name is retained for compatibility.</summary>
    NotWiderThan16x9 = 3,
    /// <summary>A pre-rendered room (<c>g_PhyreScene3D</c> == 0).</summary>
    PreRenderedRoom = 4,
    /// <summary>A full-screen movie or a movie picture is playing.</summary>
    Movie = 5,
    /// <summary>The sphere grid is up.</summary>
    SphereGrid = 6,
    /// <summary>The loading screen is up.</summary>
    LoadingScreen = 7,
    /// <summary>The scene would be wide, but the wide-3D hooks are not available (they failed to install).</summary>
    WideNotAvailable = 8,
    /// <summary>A consumer mod forced pillarbox.</summary>
    ForcedByConsumer = 9,
    /// <summary>Wide: a 3D scene, the setting asks for a wider aspect and nothing forbids it.</summary>
    Wide3D = 10,
    /// <summary>The fix.wide3d switch is off (API 1.1).</summary>
    Wide3DFixOff = 11,
    /// <summary>Tall: a real-time 3D scene using a taller-than-16:9 target.</summary>
    Tall3D = 12,
}

/// <summary>The kind of scene on screen.</summary>
public enum SceneKind {
    Unknown = 0,
    /// <summary>A real-time 3D scene (field, battle, event): <c>g_PhyreScene3D</c> == 1.</summary>
    Scene3D = 1,
    /// <summary>A pre-rendered (2D background) room or no 3D map: <c>g_PhyreScene3D</c> == 0.</summary>
    PreRendered = 2,
}

/// <summary>Where the resolution came from.</summary>
public enum ResolutionSource {
    /// <summary>The game's own Resolution setting (GameSetting.ini); widerscreen did not change it.</summary>
    Game = 0,
    /// <summary>Widerscreen's render.width/render.height override: the window is the size they ask for.</summary>
    Override = 1,
    /// <summary>render.width/render.height ask for a size, but the window is not that size: a resolution hook was not
    ///     installed or did not run, or something resized the window since (the log says which).</summary>
    OverrideNotApplied = 2,
    /// <summary>A player-sized window determines the current render size for this session.</summary>
    Window = 3,
    /// <summary>A monitor size chosen for the current borderless or fullscreen mode.</summary>
    Monitor = 4,
}

/// <summary>A snapshot of widerscreen's view of the screen. Immutable; a new one is published on every change.</summary>
/// <remarks>Additive only: later minor versions add properties, never remove, rename or retype one. Build one with an
///     object initializer (or <c>with</c>) and read it by property; it has no positional constructor or
///     <c>Deconstruct</c>, so a consumer compiled against 1.0 keeps loading when 1.x adds a member. A property a
///     consumer does not set keeps its default (0 / the first enum value / empty).</remarks>
public sealed record WiderscreenState {
    /// <summary>Increases by one with every published change.</summary>
    public long Sequence { get; init; }
    /// <summary>The mode setting in force.</summary>
    public WiderscreenMode Mode { get; init; }
    /// <summary>The render.aspect setting in force.</summary>
    public AspectSetting Aspect { get; init; }
    /// <summary>The ui.anchor setting in force.</summary>
    public UiAnchorMode AnchorMode { get; init; }
    /// <summary>The game's window size (application +0x26c/+0x270: the client area the game renders for).</summary>
    public SizeI Window { get; init; }
    /// <summary>The swap chain's back buffer size (the render size).</summary>
    public SizeI Render { get; init; }
    /// <summary>The 3D scene's render-target size (scene +0x10dd0/+0x10dd4); in stock 16:9 this is the box.</summary>
    public SizeI SceneTarget { get; init; }
    /// <summary>The centred 16:9 box inside <see cref="Render"/>, in screen pixels: the scene target's size, centred
    ///     (see <see cref="Coordinates.Box16x9"/>). The UI spaces map onto this box.</summary>
    public RectI Box16x9 { get; init; }
    /// <summary>The rectangle the game's output copy draws the scene target into, in screen pixels: its own f32 maths
    ///     on the window size (<see cref="Coordinates.OutputViewport(SizeI, float)"/>). Pillarboxed, that is the
    ///     16:9 copy, which can be 1 px narrower than <see cref="Box16x9"/> or 1 px further left; wide, it is where the
    ///     wide scene shows (the whole window, or the custom-aspect box). Compare pixels against this, not the box.</summary>
    public RectI OutputViewport { get; init; }
    /// <summary>The part of the screen the UI may use, in screen pixels (the box when pillarboxed; when wide, the
    ///     whole render size, or the custom-aspect box as the output copy places it).</summary>
    public RectI UiRegion { get; init; }
    /// <summary>What the 3D view does now.</summary>
    public PolicyKind Policy { get; init; }
    /// <summary>Why.</summary>
    public PolicyReason Reason { get; init; }
    /// <summary>Whether the 3D view is shown wide now: <see cref="Policy"/> is <see cref="PolicyKind.Wide"/> (API 1.4).
    ///     False for a tall view, for a pillarboxed picture and in dependency-only mode; <see cref="Reason"/> says why
    ///     (for example <see cref="PolicyReason.ForcedByConsumer"/> when a mod holds the scene at 16:9). A computed
    ///     convenience: <see cref="IWiderscreen.PolicyChanged"/> and <see cref="IWiderscreen.StateChanged"/> tell when
    ///     it changes.</summary>
    public bool IsWide => Policy == PolicyKind.Wide;
    /// <summary>The scene kind.</summary>
    public SceneKind Scene { get; init; }
    /// <summary>Whether the render size is the game's or widerscreen's.</summary>
    public ResolutionSource ResolutionSource { get; init; }

    /// <summary>The state before the game has a window: every property at its default (empty sizes, pillarbox,
    ///     reason unknown, resolution from the game).</summary>
    public static readonly WiderscreenState Initial = new();

    /// <summary>The screen layout the coordinate helpers take.</summary>
    public ScreenLayout Layout => new() { Render = Render, Box16x9 = Box16x9, UiRegion = UiRegion, AnchorMode = AnchorMode };
}

/// <summary>Everything the coordinate helpers need: the render size, the 16:9 box, the UI region and the anchor mode.</summary>
/// <remarks>Additive only, like <see cref="WiderscreenState"/>: build it with an object initializer, never positionally.
///     A member added later is optional, so an initializer written against 1.0 still compiles and loads.</remarks>
public readonly record struct ScreenLayout {
    /// <summary>The swap chain's size in pixels.</summary>
    public required SizeI Render { get; init; }
    /// <summary>The centred 16:9 box the UI spaces map onto (<see cref="Coordinates.Box16x9"/>).</summary>
    public required RectI Box16x9 { get; init; }
    /// <summary>The part of the screen the UI may use (anchored groups move to its edges).</summary>
    public required RectI UiRegion { get; init; }
    /// <summary>The ui.anchor setting (default <see cref="UiAnchorMode.Edges"/>).</summary>
    public UiAnchorMode AnchorMode { get; init; }
}
