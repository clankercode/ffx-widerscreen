using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 6 (design 2.4): consumer policy requests. The rule decides as before; a request can only turn
///     a Wide or Tall answer into the stock pillarbox, with the reason ForcedByConsumer.</summary>
public class PolicyRequestTests {
    private static readonly SizeI W21 = new(2560, 1080), T43 = new(1440, 1080);
    private static readonly PolicyInputs Scene3D = new(SceneKind.Scene3D, false, false, false);
    private static readonly PolicyInputs Movie = new(SceneKind.Scene3D, true, false, false);
    private static readonly PolicyInputs Room = new(SceneKind.PreRendered, false, false, false);
    private static readonly PolicyInputs Transit = new(SceneKind.PreRendered, false, false, false, MapPresent: false);
    private static readonly PolicyInputs Loading = new(SceneKind.Scene3D, false, false, true);
    private static WsConfig Full => WsConfig.Default;
    private static WsConfig DependencyOnly => WsConfig.Default with { Mode = WiderscreenMode.DependencyOnly };

    private static readonly PolicyPredicate Yes = _ => true;
    private static readonly PolicyPredicate No = _ => false;

    private static PolicyOutcome Resolve(WsConfig cfg, SizeI render, PolicyInputs inp, PolicyRequests? r, int room = 93) =>
        PolicyOutcome.Resolve(cfg, render, inp, true, r, room);

    private static PolicyRequests Requests(params (PolicyPredicate When, int Priority)[] rs) {
        var r = new PolicyRequests();
        foreach ((PolicyPredicate when, int priority) in rs) { r.Add(when, priority); }
        return r;
    }

    [Fact]
    public void without_a_request_the_rule_stands() {
        PolicyOutcome none = Resolve(Full, W21, Scene3D, null);
        Assert.Equal(new PolicyDecision(PolicyKind.Wide, PolicyReason.Wide3D), none.Decision);
        Assert.Equal(none.Decision, none.Rule);
        Assert.Equal(0, none.Priority);
        Assert.Equal(none, Resolve(Full, W21, Scene3D, new PolicyRequests()));            // registered none: the same
        Assert.Equal(none, Resolve(Full, W21, Scene3D, Requests((No, 5))));              // a request that does not hold
        Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.PreRenderedRoom), Resolve(Full, W21, Room, null).Decision);
    }

    [Fact]
    public void a_wide_or_tall_scene_is_held_at_16_9_while_a_request_holds() {
        foreach ((SizeI render, PolicyKind kind, PolicyReason reason) in new[] {
            (W21, PolicyKind.Wide, PolicyReason.Wide3D), (new SizeI(5120, 1440), PolicyKind.Wide, PolicyReason.Wide3D),
            (T43, PolicyKind.Tall, PolicyReason.Tall3D), (new SizeI(1080, 1920), PolicyKind.Tall, PolicyReason.Tall3D),
        }) {
            PolicyOutcome held = Resolve(Full, render, Scene3D, Requests((Yes, 4)));
            Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.ForcedByConsumer), held.Decision);
            Assert.Equal(new PolicyDecision(kind, reason), held.Rule);                   // what the rule said is kept
            Assert.Equal(4, held.Priority);
        }
    }

    [Fact]
    public void a_pillarbox_the_rule_chose_keeps_its_reason() {
        // ForcedByConsumer always means "a consumer changed the picture"
        foreach ((PolicyInputs inp, PolicyReason reason) in new[] {
            (Movie, PolicyReason.Movie), (Room, PolicyReason.PreRenderedRoom), (Loading, PolicyReason.LoadingScreen),
        }) {
            PolicyOutcome o = Resolve(Full, W21, inp, Requests((Yes, 0)));
            Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, reason), o.Decision);
            Assert.Equal(o.Rule, o.Decision);
            Assert.Equal(0, o.Priority);
        }
        // settings that keep 16:9 too
        WsConfig fix_off = WsConfig.Default with { FixWide3D = false };
        Assert.Equal(PolicyReason.Wide3DFixOff, Resolve(fix_off, W21, Scene3D, Requests((Yes, 0))).Decision.Reason);
        Assert.Equal(PolicyReason.WideNotAvailable,
                     PolicyOutcome.Resolve(Full, W21, Scene3D, false, Requests((Yes, 0)), 0).Decision.Reason);
    }

    [Fact]
    public void dependency_only_changes_nothing() {
        PolicyOutcome o = Resolve(DependencyOnly, W21, Scene3D, Requests((Yes, 0)));
        Assert.Equal(new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.DependencyOnly), o.Decision);
        Assert.Equal(0, o.Priority);
    }

    [Fact]
    public void what_a_predicate_is_told() {
        PolicyContext? seen = null;
        PolicyRequests r = Requests((ctx => { seen = ctx; return false; }, 0));
        Resolve(Full, W21, Movie, r, room: 215);
        Assert.NotNull(seen);
        Assert.Equal(SceneKind.Scene3D, seen!.Scene);
        Assert.True(seen.Movie);
        Assert.False(seen.SphereGrid);
        Assert.False(seen.LoadingScreen);
        Assert.Equal(215, seen.RoomId);
        Assert.Equal(PolicyKind.Pillarbox16x9, seen.Rule);                              // the rule before any request ...
        Assert.Equal(PolicyReason.Movie, seen.RuleReason);                              // ... never ForcedByConsumer
        Assert.Equal(W21, seen.Render);

        seen = null;
        Resolve(Full, W21, Scene3D, r, room: 0);
        Assert.Equal((PolicyKind.Wide, PolicyReason.Wide3D), (seen!.Rule, seen.RuleReason));

        seen = null;
        Resolve(Full, W21, Scene3D, Requests((Yes, 0)));
        Assert.Null(seen);                                                               // another request's predicate did not run there
    }

    [Fact]
    public void requests_combine_with_or_and_the_highest_holding_priority_is_recorded() {
        PolicyRequests r = Requests((Yes, 3), (Yes, 7), (No, 9));
        PolicyOutcome o = Resolve(Full, W21, Scene3D, r);
        Assert.Equal(PolicyReason.ForcedByConsumer, o.Decision.Reason);
        Assert.Equal(7, o.Priority);                                                     // the holding ones only: 9 does not hold
        IDisposable d7 = r.Add(Yes, 7);
        Assert.Equal(7, Resolve(Full, W21, Scene3D, r).Priority);
        Assert.Equal(4, r.Count);

        var r2 = Requests((No, 9), (Yes, -2));
        Assert.Equal(-2, Resolve(Full, W21, Scene3D, r2).Priority);
    }

    [Fact]
    public void dispose_releases_the_request() {
        PolicyRequests r = new();
        IDisposable d = r.Add(Yes, 1);
        Assert.Equal(1, r.Count);
        Assert.Equal(PolicyReason.ForcedByConsumer, Resolve(Full, W21, Scene3D, r).Decision.Reason);
        d.Dispose();
        d.Dispose();                                                                     // twice is fine
        Assert.Equal(0, r.Count);
        Assert.Equal(PolicyReason.Wide3D, Resolve(Full, W21, Scene3D, r).Decision.Reason);
        IDisposable again = r.Add(Yes, 1);                                               // a new one can take over
        Assert.Equal(PolicyReason.ForcedByConsumer, Resolve(Full, W21, Scene3D, r).Decision.Reason);
        again.Dispose();
    }

    [Fact]
    public void a_predicate_that_is_null_is_refused() {
        var r = new PolicyRequests();
        Assert.Throws<ArgumentNullException>(() => r.Add(null!, 0));
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void a_throwing_predicate_counts_as_false_and_is_reported_once() {
        var r = new PolicyRequests();
        r.Add(_ => throw new InvalidOperationException("boom"), 0);
        Assert.Equal(PolicyReason.Wide3D, Resolve(Full, W21, Scene3D, r).Decision.Reason); // alone: it does not hold

        var errors = new List<(long Seq, Exception E)>();
        PolicyOutcome a = PolicyOutcome.Resolve(Full, W21, Scene3D, true, r, 0, (seq, e) => errors.Add((seq, e)));
        PolicyOutcome b = PolicyOutcome.Resolve(Full, W21, Scene3D, true, r, 0, (seq, e) => errors.Add((seq, e)));
        Assert.Equal(2, errors.Count);                                                   // reported every time ...
        Assert.Equal("boom", errors[0].E.Message);
        Assert.True(r.FirstError(errors[0].Seq));                                        // ... logged once per request
        Assert.False(r.FirstError(errors[0].Seq));
        Assert.Equal(a, b);

        r.Add(Yes, 0);                                                                   // another request still holds
        Assert.Equal(PolicyReason.ForcedByConsumer, Resolve(Full, W21, Scene3D, r).Decision.Reason);
    }

    [Fact]
    public void the_map_change_hold_does_not_delay_a_forced_pillarbox_or_its_release() {
        var d = new PolicyDebouncer(3);
        PolicyDecision wide = new(PolicyKind.Wide, PolicyReason.Wide3D);
        Assert.True(d.Step(wide, Scene3D));
        // a request starts holding: applied at once
        PolicyDecision held = Resolve(Full, W21, Scene3D, Requests((Yes, 0))).Decision;
        Assert.Equal(PolicyReason.ForcedByConsumer, held.Reason);
        Assert.False(PolicyDebouncer.IsTransit(held, Transit));                // never taken for the "no map loaded" transit
        Assert.True(d.Step(held, Scene3D));
        Assert.Equal(held, d.Applied);
        // a map change while it holds: the rule's transit answer already says pillarbox (the 3D flag reads 0), so
        // the request has nothing to force there; the kind does not change and no frame is wide
        PolicyDecision room = Resolve(Full, W21, Transit, Requests((Yes, 0))).Decision;
        Assert.Equal(PolicyReason.PreRenderedRoom, room.Reason);
        for (int i = 0; i < 5; i++) {
            Assert.False(d.Step(room, Transit));
            Assert.Equal(PolicyKind.Pillarbox16x9, d.Applied.Kind);
        }
        // the next map's 3D scene is up and the request still holds: still pillarbox
        Assert.False(d.Step(held, Scene3D));
        Assert.Equal(held, d.Applied);
        // the request lets go: wide at once
        Assert.True(d.Step(wide, Scene3D));
        Assert.Equal(wide, d.Applied);
        // for contrast, with no request the same transit out of the wide scene is held two updates, as usual
        Assert.False(d.Step(room, Transit));
        Assert.False(d.Step(room, Transit));
        Assert.True(d.Step(room, Transit));
    }

    [Fact]
    public void the_room_id_is_read_in_place() {
        // Globals.save_data is a struct at 0x0112ca90 whose first field is the ushort current_room_id (Fahrenheit
        // gstate.cs: save_data => FhUtil.ptr_at<SaveData>(0xD2CA90)). It is not a pointer to follow: the live check
        // of item 9 hit an access violation on the title screen at boot when the first build did.
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        string policy = File.ReadAllText(Path.Combine(dir, "src", "Xertrov.Widerscreen", "WiderscreenModule.Policy.cs"));
        Assert.Contains("private static int room_id() => *FhUtil.ptr_at<ushort>(OFF_SAVE_DATA);", policy);
        Assert.DoesNotContain("*(byte**)FhUtil.ptr_at<nint>(OFF_SAVE_DATA)", policy);
        Assert.DoesNotContain("*(nint*)FhUtil.ptr_at", policy);
    }

    [Fact]
    public void the_published_state_says_whether_the_view_is_wide() {
        // IsWide (API 1.4): a computed convenience over Policy
        foreach (PolicyKind kind in Enum.GetValues<PolicyKind>()) {
            WiderscreenState s = new() { Policy = kind };
            Assert.Equal(kind == PolicyKind.Wide, s.IsWide);
        }
        PolicyOutcome held = Resolve(Full, W21, Scene3D, Requests((Yes, 0)));
        Assert.False(WsState.Build(1, Full, W21, W21, W21, Scene3D, held.Decision, ResolutionSource.Game).IsWide);
        Assert.True(WsState.Build(1, Full, W21, W21, W21, Scene3D, held.Rule, ResolutionSource.Game).IsWide);
        Assert.False(WsState.Build(1, DependencyOnly, W21, W21, W21, Scene3D,
                                   new PolicyDecision(PolicyKind.Pillarbox16x9, PolicyReason.DependencyOnly), ResolutionSource.Game).IsWide);
        Assert.False(WsState.Build(1, Full, T43, T43, T43, Scene3D, new PolicyDecision(PolicyKind.Tall, PolicyReason.Tall3D), ResolutionSource.Game).IsWide);
    }
}
