// Public API data types (design section 5). Plain data only: no Fahrenheit or game types, so consumer mods and the
// tests compile against them without the game. Additive changes only within a major version (see ApiVersion).

namespace Xertrov.Widerscreen.Api;

/// <summary>The public API version. A consumer compiled against <c>Major</c> M works with any loaded M.x where
///     x &gt;= the minor it needs; check <see cref="IWiderscreen.ApiMajor"/> / <see cref="IWiderscreen.ApiMinor"/>
///     at runtime (the constants here are baked into the consumer at compile time).</summary>
public static class ApiVersion {
    public const int Major = 1;
    public const int Minor = 1;
    public const string Text = "1.1";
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
}

/// <summary>Why the policy is what it is. New reasons may be added in later minor versions.</summary>
public enum PolicyReason {
    /// <summary>Nothing known yet (before the first game frame).</summary>
    Unknown = 0,
    /// <summary>Mode is dependency-only: widerscreen changes nothing.</summary>
    DependencyOnly = 1,
    /// <summary>The render.aspect setting is 16:9.</summary>
    AspectSetting16x9 = 2,
    /// <summary>The window (or the custom aspect) is 16:9 or narrower: nothing to widen.</summary>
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
    /// <summary>Widerscreen's render.width/render.height override.</summary>
    Override = 1,
}

/// <summary>A snapshot of widerscreen's view of the screen. Immutable; a new one is published on every change.</summary>
/// <param name="Sequence">Increases by one with every published change.</param>
/// <param name="Mode">The mode setting in force.</param>
/// <param name="Aspect">The render.aspect setting in force.</param>
/// <param name="AnchorMode">The ui.anchor setting in force.</param>
/// <param name="Window">The game's window size (application +0x26c/+0x270: the client area the game renders for).</param>
/// <param name="Render">The swap chain's back buffer size (the render size).</param>
/// <param name="SceneTarget">The 3D scene's render-target size (scene +0x10dd0/+0x10dd4); in stock 16:9 this is the box.</param>
/// <param name="Box16x9">The centred 16:9 box inside <paramref name="Render"/>, in screen pixels.</param>
/// <param name="UiRegion">The part of the screen the UI may use, in screen pixels (the box when pillarboxed, the whole render size when wide).</param>
/// <param name="Policy">What the 3D view does now.</param>
/// <param name="Reason">Why.</param>
/// <param name="Scene">The scene kind.</param>
/// <param name="ResolutionSource">Whether the render size is the game's or widerscreen's.</param>
public sealed record WiderscreenState(
    long Sequence,
    WiderscreenMode Mode,
    AspectSetting Aspect,
    UiAnchorMode AnchorMode,
    SizeI Window,
    SizeI Render,
    SizeI SceneTarget,
    RectI Box16x9,
    RectI UiRegion,
    PolicyKind Policy,
    PolicyReason Reason,
    SceneKind Scene,
    ResolutionSource ResolutionSource) {

    /// <summary>The state before the game has a window.</summary>
    public static readonly WiderscreenState Initial = new(
        0, WiderscreenMode.Full, AspectSetting.SixteenByNine, UiAnchorMode.Edges,
        SizeI.Zero, SizeI.Zero, SizeI.Zero, RectI.Empty, RectI.Empty,
        PolicyKind.Pillarbox16x9, PolicyReason.Unknown, SceneKind.Unknown, ResolutionSource.Game);

    /// <summary>The screen layout the coordinate helpers take.</summary>
    public ScreenLayout Layout => new(Render, Box16x9, UiRegion, AnchorMode);
}

/// <summary>Everything the coordinate helpers need: the render size, the 16:9 box, the UI region and the anchor mode.</summary>
public readonly record struct ScreenLayout(SizeI Render, RectI Box16x9, RectI UiRegion, UiAnchorMode AnchorMode);
