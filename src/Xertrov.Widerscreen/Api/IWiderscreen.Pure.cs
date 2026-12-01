// The public interface of the live widerscreen module. A consumer mod references xertrov.widerscreen.dll compile-only
// (<Private>false</Private>, <ExcludeAssets>runtime;native</ExcludeAssets>), loads after it, and finds it with
// FhModuleHandle<Xertrov.Widerscreen.WiderscreenModule>.try_get_module (the module implements this interface). It must
// keep working, with less, when widerscreen is absent.
//
// Later steps add members (layout callbacks, policy overrides, shared hook points, the patch registry) as new
// interfaces or default-implemented members, never by changing these.

namespace Xertrov.Widerscreen.Api;

/// <summary>A state change: the snapshot before and after.</summary>
/// <remarks>Additive only, like <see cref="WiderscreenState"/>: read it by property; later minor versions may add
///     properties (e.g. why the change happened).</remarks>
public sealed record StateChange {
    /// <summary>The snapshot before the change.</summary>
    public required WiderscreenState Old { get; init; }
    /// <summary>The snapshot after the change (the one <see cref="IWiderscreen.State"/> now returns).</summary>
    public required WiderscreenState New { get; init; }

    /// <summary>The window, render or scene-target size changed (the scene target also changes on a wide/pillarbox
    ///     flip).</summary>
    public bool Resized => Old.Render != New.Render || Old.Window != New.Window || Old.SceneTarget != New.SceneTarget;
    /// <summary>The policy or its reason changed.</summary>
    public bool PolicyChanged => Old.Policy != New.Policy || Old.Reason != New.Reason;
    /// <summary>The scene kind changed.</summary>
    public bool SceneChanged => Old.Scene != New.Scene;
}

/// <summary>Widerscreen's state, events and helpers for other mods.</summary>
public interface IWiderscreen {
    /// <summary>The API major version of the loaded widerscreen (compare with <see cref="ApiVersion.Major"/>).</summary>
    int ApiMajor { get; }

    /// <summary>The API minor version of the loaded widerscreen.</summary>
    int ApiMinor { get; }

    /// <summary>The current state. Safe to read from any thread (an immutable snapshot).</summary>
    WiderscreenState State { get; }

    /// <summary>Raised on the game thread after any change of <see cref="State"/>.</summary>
    event Action<StateChange>? StateChanged;

    /// <summary>Raised on the game thread when the window, render or scene-target size changed.</summary>
    event Action<StateChange>? Resized;

    /// <summary>Raised on the game thread when the policy or its reason changed.</summary>
    event Action<StateChange>? PolicyChanged;

    /// <summary>Raised on the game thread when the scene kind changed.</summary>
    event Action<StateChange>? SceneChanged;
}
