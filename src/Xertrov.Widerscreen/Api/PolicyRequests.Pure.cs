// Policy requests (design section 2.4, API 1.4): a consumer can ask widerscreen to keep a scene at the stock 16:9
// picture. Plain data only, so consumers and tests compile without the game. v1 has one kind of request (force
// pillarbox); later minors may add others, additively.

namespace Xertrov.Widerscreen.Api;

/// <summary>What a policy predicate is told, once per game update (API 1.4). Additive only: read it by property.</summary>
public sealed record PolicyContext {
    /// <summary>The scene kind now (a real-time 3D scene or a pre-rendered room).</summary>
    public required SceneKind Scene { get; init; }
    /// <summary>A full-screen movie or a movie picture is playing.</summary>
    public bool Movie { get; init; }
    /// <summary>The sphere grid is up.</summary>
    public bool SphereGrid { get; init; }
    /// <summary>The loading screen is up.</summary>
    public bool LoadingScreen { get; init; }
    /// <summary>The room the game is in: the save data's current room id (0 before a save is loaded). Whether it
    ///     already names the new room on the update a room change starts is not verified live: a predicate that keys
    ///     on it should expect one update around a room change where the 3D scene is up and the id still says the old
    ///     room (or the other way round).</summary>
    public int RoomId { get; init; }
    /// <summary>What widerscreen's own rule decided before any request: <see cref="PolicyKind.Wide"/> or
    ///     <see cref="PolicyKind.Tall"/> where it would expand the view, else <see cref="PolicyKind.Pillarbox16x9"/>
    ///     with the reason in <see cref="RuleReason"/>. A request only changes the first two.</summary>
    public PolicyKind Rule { get; init; }
    /// <summary>Why <see cref="Rule"/> came out: <see cref="PolicyReason.Wide3D"/>, <see cref="PolicyReason.Tall3D"/>,
    ///     or the reason widerscreen keeps the scene at 16:9 (a pre-rendered room, a movie, dependency-only mode, ...).
    ///     It is never <see cref="PolicyReason.ForcedByConsumer"/>: this is the rule before any request.</summary>
    public PolicyReason RuleReason { get; init; }
    /// <summary>The render size now.</summary>
    public required SizeI Render { get; init; }
}

/// <summary>A policy predicate: true while the request should hold (API 1.4). Runs on the game thread once per game
///     update while its request is registered (and once more in the path that commits a window resize, which covers
///     the frames the Esc menu skips the main loop). Keep it cheap and never throw: one that throws counts as false
///     and is logged once. It runs inside widerscreen's own update: a flag the consumer sets in its own PreUpdate is
///     seen one update late (widerscreen loads first), a direct read of the game is seen at once.</summary>
public delegate bool PolicyPredicate(PolicyContext context);

/// <summary>The policy requests of the live widerscreen module (API 1.4). The module implements this interface next
///     to <see cref="IWiderscreen"/> and <see cref="IWiderscreenLayout"/>; check <see cref="IWiderscreen.ApiMinor"/>
///     &gt;= 4 before casting.</summary>
public interface IWiderscreenPolicy {
    /// <summary>Asks widerscreen to keep the 3D view at the stock 16:9 pillarbox (or letterbox) while
    ///     <paramref name="when"/> returns true and widerscreen's own rule would show the scene wide or tall. The
    ///     state then says <see cref="PolicyKind.Pillarbox16x9"/> with the reason
    ///     <see cref="PolicyReason.ForcedByConsumer"/> (<see cref="WiderscreenState.IsWide"/> false), and the
    ///     <see cref="IWiderscreen.PolicyChanged"/> event fires as for any policy change. Where widerscreen already
    ///     keeps the scene at 16:9 (a pre-rendered room, a movie, the sphere grid) or in dependency-only mode the
    ///     request changes nothing and the reason stays what it was. It takes effect at the next game update, through
    ///     the same path as a settings change; the hold widerscreen applies to a map change does not delay it.
    ///     <para>Several requests combine with OR: any predicate that is true holds the picture.
    ///     <paramref name="priority"/> is reserved for request kinds a later minor version may add that conflict with
    ///     pillarbox; today the highest priority among the holding requests is only logged. Dispose the result to
    ///     release the request (twice is fine). Safe to call from any thread.</para></summary>
    IDisposable ForcePillarbox(PolicyPredicate when, int priority = 0);
}
