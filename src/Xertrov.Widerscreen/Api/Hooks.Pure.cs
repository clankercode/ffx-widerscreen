// Shared hook context (design section 2.5, API 1.4): which UI group's Tk quads are being drawn, for a consumer that
// hooks a draw function of its own next to Widerscreen. A game-thread read of the group stack Widerscreen's hooks
// already push and pop in every mode; it costs nothing until somebody asks.

namespace Xertrov.Widerscreen.Api;

/// <summary>What Widerscreen's hooks know while they run (API 1.4). The module implements this interface next to
///     <see cref="IWiderscreen"/>; check <see cref="IWiderscreen.ApiMinor"/> &gt;= 4 before casting.</summary>
public interface IWiderscreenHooks {
    /// <summary>The UI group (<see cref="UiGroups"/> id) whose Tk quads are being drawn right now, from inside one
    ///     of the placing functions Widerscreen marks: read it on the game thread, from a hook that runs while the
    ///     group is being drawn (for example your own hook on graphicDrawUIElement 0x0063eee0 or graphicFontDraw
    ///     0x00640660). Null outside every marked group.
    ///     <para>Not on this stack: deferred hand cursors, event sprites, the field minimap's 3D map, Iggy menus, and
    ///     every fill (they are pushed as "no group"). The group is what Widerscreen will move, so what your hook
    ///     appends to the draw inside the group comes out placed with it; a consumer later in the load order runs
    ///     outermost and sees the writer's arguments before Widerscreen's shift. Any thread may read this, but the
    ///     answer is only meaningful on the game thread during a draw.</para></summary>
    string? CurrentUiGroup { get; }
}
