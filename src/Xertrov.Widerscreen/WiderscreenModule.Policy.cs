using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>Consumer policy requests (step 7, design 2.4): the module side. The requests sit last in the policy: the
///     rule decides as before (PolicyDecision.Decide) and a request can only turn a Wide or Tall answer into the
///     stock pillarbox (PolicyOutcome). Called from the game update and from the resize commit path (which covers the
///     frames the Esc menu skips the main loop).</summary>
public sealed unsafe partial class WiderscreenModule : IWiderscreenPolicy {
    private const nint OFF_SAVE_DATA = 0xD2CA90;    // 0x0112ca90 Globals.save_data (pointer): current_room_id, a ushort, at +0x0

    private readonly PolicyRequests _policy_requests = new();
    private bool _forced_logged;
    private int _forced_priority_logged;

    /// <inheritdoc />
    public IDisposable ForcePillarbox(PolicyPredicate when, int priority = 0) => _policy_requests.Add(when, priority);

    /// <summary>The save data's current room id (<see cref="PolicyContext.RoomId"/>); 0 before a save is loaded.</summary>
    private static int room_id() {
        byte* save = *(byte**)FhUtil.ptr_at<nint>(OFF_SAVE_DATA);
        return save == null ? 0 : *(ushort*)save;
    }

    /// <summary>The decision for this update: widerscreen's rule, then the consumer requests (their predicates run
    ///     here, once). One log line when a request starts or stops holding the picture, and one when the holding
    ///     priority changes.</summary>
    private PolicyDecision decide_policy(WsConfig cfg, SizeI render, PolicyInputs inp) {
        PolicyOutcome outcome = PolicyOutcome.Resolve(cfg, render, inp, _wide3d_hooks, _policy_requests, room_id(), policy_request_error);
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
