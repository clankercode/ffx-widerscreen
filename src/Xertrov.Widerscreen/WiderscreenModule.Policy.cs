using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>Consumer policy requests (step 7, design 2.4): the module side. The requests sit last in the policy: the
///     rule decides as before (PolicyDecision.Decide) and a request can only turn a Wide or Tall answer into the
///     stock pillarbox (PolicyOutcome). Called from the game update and from the resize commit path (which covers the
///     frames the Esc menu skips the main loop).</summary>
public sealed unsafe partial class WiderscreenModule : IWiderscreenPolicy {
    // 0x0112ca90: Globals.save_data, a struct in place (not a pointer to one): current_room_id, a ushort, is its
    // first field. Fahrenheit's own gstate.cs reads it the same way: save_data => FhUtil.ptr_at<SaveData>(0xD2CA90)
    private const nint OFF_SAVE_DATA = 0xD2CA90;

    private readonly PolicyRequests _policy_requests = new();
    private bool _forced_logged;
    private int _forced_priority_logged;

    /// <inheritdoc />
    public IDisposable ForcePillarbox(PolicyPredicate when, int priority = 0) => _policy_requests.Add(when, priority);

    /// <summary>The save data's current room id (<see cref="PolicyContext.RoomId"/>): a ushort inside the image,
    ///     so it reads 0 before the game sets it. (The first build of this lane read the struct's first 8 bytes as a
    ///     pointer and followed it: an access violation on the title screen at boot, which stopped the readout for
    ///     the session. Found by the live check of item 9.)</summary>
    private static int room_id() => *FhUtil.ptr_at<ushort>(OFF_SAVE_DATA);
    private static int current_room_id() => is_ffx2 ? x2_room_id() : room_id();

    /// <summary>The decision for this update: widerscreen's rule, then the consumer requests (their predicates run
    ///     here, once). One log line when a request starts or stops holding the picture, and one when the holding
    ///     priority changes.</summary>
    private PolicyDecision decide_policy(WsConfig cfg, SizeI render, PolicyInputs inp) {
        PolicyOutcome outcome = PolicyOutcome.Resolve(cfg, render, inp, _wide3d_hooks, _policy_requests, current_room_id(), policy_request_error);
        bool forced = outcome.Decision.Reason == PolicyReason.ForcedByConsumer;
        if (forced != _forced_logged || (forced && outcome.Priority != _forced_priority_logged)) {
            _forced_logged = forced;
            _forced_priority_logged = forced ? outcome.Priority : 0;
            _logger.Info(forced
                ? $"policy: a consumer request holds this scene at 16:9 (the rule said {WsState.Name(outcome.Rule.Kind)}, " +
                  $"{WsState.Name(outcome.Rule.Reason)}; highest priority {outcome.Priority}; {_policy_requests.Count} request(s) registered)"
                : "policy: no consumer request holds the scene now");
        }
        return outcome.Decision;
    }

    /// <summary>A predicate that throws counts as false and is logged once per request (it is skipped each time it
    ///     throws).</summary>
    private void policy_request_error(long seq, Exception e) {
        if (_policy_requests.FirstError(seq)) {
            _logger.Error($"policy request #{seq} threw (logged once per request; it counts as false each time it " +
                          $"throws): {e.GetType().Name}: {e.Message}");
        }
    }
}
