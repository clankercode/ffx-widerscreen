// Pure logic behind the module: the settings normalised, the resolution plan, the wide/pillarbox policy, the state
// snapshot and the readout line. No Fahrenheit or game types; the game side (WiderscreenModule.cs) reads the game and
// calls these.

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>The settings, normalised: every enum in range, every number clamped.</summary>
internal sealed record WsConfig(
    WiderscreenMode Mode,
    int RenderWidth,
    int RenderHeight,
    AspectSetting Aspect,
    int AspectW,
    int AspectH,
    UiAnchorMode AnchorMode,
    bool FixResolution,
    bool ReadoutImgui,
    bool FixWide3D = true,
    bool FixUi = true,
    bool FixFills = true,
    bool FixVideoPage = true,
    float UiSpread = 1f,
    bool UiSpreadAuto = true,
    float UiSpread21x9 = 0.75f,
    float UiSpread32x9 = 0.5f) {

    public bool FixResize { get; init; } = true;
    public bool RememberResize { get; init; } = true;
    public bool LogVerbose { get; init; }
    public float UiSpreadSweepSeconds { get; init; }
    public float AspectSweepSeconds { get; init; }
    public int UiSpreadCurve { get; init; }

    /// <summary>Render width/height limits. 0 means "the game's own Resolution setting". The upper limit keeps the
    ///     post-process glow targets (2W x 2H, PGlow_resizeTargets 0x00a233f0 via PostProcessManager_resizeTargets
    ///     0x00697f20) inside D3D11's 16384 texture limit.</summary>
    public const int SIZE_MIN = 320;
    public const int SIZE_MAX = 8192;
    public const int ASPECT_PART_MIN = 1;
    public const int ASPECT_PART_MAX = 100;

    public static readonly WsConfig Default = new(
        WiderscreenMode.Full, 0, 0, AspectSetting.Window, 21, 9, UiAnchorMode.Edges, true, false, true, true, true, true, 1f, true, 0.75f, 0.5f);

    /// <summary>Normalises raw setting values (Fahrenheit 1.1.0 clamps to the setting's min..max on load, but knows nothing of the 0-or-at-least-320 rule).</summary>
    public static WsConfig From(int mode, int width, int height, int aspect, int aspect_w, int aspect_h, int anchor,
                                bool fix_resolution, bool readout_imgui, bool fix_wide3d = true,
                                bool fix_ui = true, bool fix_fills = true, bool fix_videopage = true,
                                float ui_spread = 1f, bool ui_spread_auto = true, float ui_spread_21x9 = 0.75f,
                                float ui_spread_32x9 = 0.5f) => new(
        mode == 1 ? WiderscreenMode.DependencyOnly : WiderscreenMode.Full,
        clamp_size(width),
        clamp_size(height),
        aspect switch { 0 => AspectSetting.SixteenByNine, 2 => AspectSetting.Custom, _ => AspectSetting.Window },
        Math.Clamp(aspect_w, ASPECT_PART_MIN, ASPECT_PART_MAX),
        Math.Clamp(aspect_h, ASPECT_PART_MIN, ASPECT_PART_MAX),
        anchor == 1 ? UiAnchorMode.Centre16x9 : UiAnchorMode.Edges,
        fix_resolution,
        readout_imgui,
        fix_wide3d,
        fix_ui,
        fix_fills,
        fix_videopage,
        clamp_spread(ui_spread),
        ui_spread_auto,
        clamp_spread(ui_spread_21x9, 0.75f),
        clamp_spread(ui_spread_32x9, 0.5f));

    /// <summary>A spread setting clamped to 0..1; NaN reads as <paramref name="dflt"/>.</summary>
    public static float clamp_spread(float v, float dflt = 1f) => float.IsNaN(v) ? dflt : Math.Clamp(v, 0f, 1f);

    /// <summary>0 (or less) stays 0 = "use the game's size"; anything else is clamped to [SIZE_MIN, SIZE_MAX].</summary>
    public static int clamp_size(int v) => v <= 0 ? 0 : Math.Clamp(v, SIZE_MIN, SIZE_MAX);

    /// <summary>The custom aspect as width / height.</summary>
    public double CustomAspect => (double)AspectW / AspectH;
}

/// <summary>What the resolution override does at window creation.</summary>
internal readonly record struct ResolutionPlan(bool Apply, SizeI Size, string Why) {
    /// <summary>Decides the start size. <paramref name="game"/> is the size the game chose (application +0x26c/+0x270,
    ///     from GameSetting.ini Resolution or the -resolution= argument).</summary>
    public static ResolutionPlan For(WsConfig cfg, SizeI game) {
        if (cfg.Mode == WiderscreenMode.DependencyOnly) { return new(false, game, "dependency-only mode"); }
        if (!cfg.FixResolution) { return new(false, game, "fix.resolution is off"); }
        if (cfg.RenderWidth == 0 && cfg.RenderHeight == 0) { return new(false, game, "render size 0x0 = the game's Resolution"); }
        // one side 0: keep the game's value for that side
        int w = cfg.RenderWidth != 0 ? cfg.RenderWidth : WsConfig.clamp_size(game.W);
        int h = cfg.RenderHeight != 0 ? cfg.RenderHeight : WsConfig.clamp_size(game.H);
        if (w == 0 || h == 0) { return new(false, game, "the game's size is unknown"); }
        var size = new SizeI(w, h);
        return new(true, size, size == game ? "override equals the game's Resolution" : "override");
    }
}

/// <summary>Live inputs to the policy, read from the game each frame. <paramref name="MapPresent"/>: the scene holds
///     the clusters of a loaded map (3D or 2D); false between a map unload and the next map's first cluster, when
///     the 3D flag reads 0 whatever comes next (used by <see cref="PolicyDebouncer"/>, not by the rule).</summary>
internal readonly record struct PolicyInputs(SceneKind Scene, bool Movie, bool SphereGrid, bool Loading, bool MapPresent = true);

/// <summary>The wide/pillarbox decision.</summary>
internal readonly record struct PolicyDecision(PolicyKind Kind, PolicyReason Reason) {
    /// <summary>Use Hor+ or Vert+ for a non-16:9 real-time 3D target, unless a setting, scene, or missing hook
    ///     requires the stock fit.</summary>
    public static PolicyDecision Decide(WsConfig cfg, SizeI render, PolicyInputs inp, bool wide3d_available) {
        if (cfg.Mode == WiderscreenMode.DependencyOnly) { return new(PolicyKind.Pillarbox16x9, PolicyReason.DependencyOnly); }
        if (!cfg.FixWide3D) { return new(PolicyKind.Pillarbox16x9, PolicyReason.Wide3DFixOff); }
        if (cfg.Aspect == AspectSetting.SixteenByNine) { return new(PolicyKind.Pillarbox16x9, PolicyReason.AspectSetting16x9); }
        if (render.IsEmpty || (cfg.Aspect == AspectSetting.Custom && (long)cfg.AspectW * 9 == (long)cfg.AspectH * 16)) {
            return new(PolicyKind.Pillarbox16x9, PolicyReason.NotWiderThan16x9);
        }
        float target_aspect = Wide3DMath.Ratio(Wide3DMath.WideTarget(cfg, render));
        if (target_aspect == Wide3DMath.SIXTEEN_BY_NINE_F32) {
            return new(PolicyKind.Pillarbox16x9, PolicyReason.NotWiderThan16x9);
        }
        if (inp.Loading) { return new(PolicyKind.Pillarbox16x9, PolicyReason.LoadingScreen); }
        if (inp.Movie) { return new(PolicyKind.Pillarbox16x9, PolicyReason.Movie); }
        if (inp.SphereGrid) { return new(PolicyKind.Pillarbox16x9, PolicyReason.SphereGrid); }
        if (inp.Scene != SceneKind.Scene3D) { return new(PolicyKind.Pillarbox16x9, PolicyReason.PreRenderedRoom); }
        if (!wide3d_available) { return new(PolicyKind.Pillarbox16x9, PolicyReason.WideNotAvailable); }
        return target_aspect > Wide3DMath.SIXTEEN_BY_NINE_F32
            ? new(PolicyKind.Wide, PolicyReason.Wide3D) : new(PolicyKind.Tall, PolicyReason.Tall3D);
    }
}

/// <summary>The decision after the consumer requests (design 2.4). The rule runs as today (<see cref="Rule"/>); last,
///     if the answer is Wide or Tall and a request's predicate is true, the <see cref="Decision"/> becomes
///     Pillarbox16x9 / ForcedByConsumer. A pillarbox the rule already chose keeps its own reason (DependencyOnly,
///     Movie, ...), so ForcedByConsumer always means "a consumer changed the picture". <see cref="Priority"/> is the
///     highest priority among the holding requests (0 when none holds; logged, nothing reads it in v1).</summary>
internal readonly record struct PolicyOutcome(PolicyDecision Decision, PolicyDecision Rule, int Priority) {
    public static PolicyOutcome After(PolicyDecision rule, bool requested, int priority) =>
        requested && Wide3DMath.Expands(rule.Kind)
            ? new(new(PolicyKind.Pillarbox16x9, PolicyReason.ForcedByConsumer), rule, priority)
            : new(rule, rule, 0);

    /// <summary>The rule and then the requests, for <paramref name="cfg"/> at <paramref name="render"/>. The predicates
    ///     run only when <paramref name="requests"/> has any (none: the rule alone, no context built). A predicate that
    ///     throws counts as false and goes to <paramref name="on_error"/> with its registration number.
    ///     <paramref name="room_id"/> is the save data's current room id.</summary>
    public static PolicyOutcome Resolve(WsConfig cfg, SizeI render, PolicyInputs inp, bool wide3d_available,
                                        PolicyRequests? requests, int room_id, Action<long, Exception>? on_error = null) {
        PolicyDecision rule = PolicyDecision.Decide(cfg, render, inp, wide3d_available);
        if (requests == null || requests.Count == 0) { return new(rule, rule, 0); }
        var ctx = new PolicyContext {
            Scene = inp.Scene, Movie = inp.Movie, SphereGrid = inp.SphereGrid, LoadingScreen = inp.Loading,
            RoomId = room_id, Rule = rule.Kind, RuleReason = rule.Reason, Render = render,
        };
        (bool holds, int priority) = requests.Any(ctx, on_error);
        return After(rule, holds, priority);
    }
}

/// <summary>The consumer policy requests (design 2.4): the same copy-on-write list as the layout callbacks
///     (<see cref="LayoutPipeline"/>). Add and remove from any thread; the predicates run on the game thread, once per
///     game update, in priority order (then registration order; the order does not matter to the result: any true
///     predicate holds).</summary>
internal sealed class PolicyRequests {
    private readonly record struct Entry(int Priority, long Seq, PolicyPredicate When);

    private readonly object _lock = new();
    private Entry[] _entries = [];
    private long _seq;

    public int Count => Volatile.Read(ref _entries).Length;

    public IDisposable Add(PolicyPredicate when, int priority) {
        ArgumentNullException.ThrowIfNull(when);
        Entry e;
        lock (_lock) {
            e = new(priority, ++_seq, when);
            Volatile.Write(ref _entries, _entries.Append(e).OrderBy(x => x.Priority).ThenBy(x => x.Seq).ToArray());
        }
        return new Registration(this, e.Seq);
    }

    private void remove(long seq) {
        lock (_lock) { Volatile.Write(ref _entries, _entries.Where(x => x.Seq != seq).ToArray()); }
    }

    /// <summary>Runs every predicate with <paramref name="ctx"/>: whether any request holds, and the highest priority
    ///     among the holding ones. A predicate that throws counts as false (reported to <paramref name="on_error"/>
    ///     with its registration number).</summary>
    public (bool Holds, int Priority) Any(PolicyContext ctx, Action<long, Exception>? on_error = null) {
        bool holds = false;
        int top = 0;
        foreach (Entry e in Volatile.Read(ref _entries)) {
            bool h;
            try { h = e.When(ctx); }
            catch (Exception ex) { on_error?.Invoke(e.Seq, ex); h = false; }
            if (h && (!holds || e.Priority > top)) { holds = true; top = e.Priority; }
        }
        return (holds, holds ? top : 0);
    }

    /// <summary>Whether an error from registration <paramref name="seq"/> should be logged: the first one of each
    ///     registration only (a predicate runs once per update).</summary>
    public bool FirstError(long seq) { lock (_logged) { return _logged.Add(seq); } }

    private readonly HashSet<long> _logged = [];

    private sealed class Registration(PolicyRequests owner, long seq) : IDisposable {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) { owner.remove(seq); } }
    }
}

/// <summary>Builds state snapshots and the readout text.</summary>
internal static class WsState {
    /// <summary>The UI region: the 16:9 box when pillarboxed; when wide, where the output copy puts the wide target:
    ///     the whole render size (window aspect) or the custom-aspect box, placed with the game's own float maths
    ///     (<see cref="Coordinates.OutputViewport(SizeI, float)"/> with the slot the hook writes), not a rounded fit.</summary>
    public static RectI UiRegion(WsConfig cfg, SizeI render, PolicyKind kind) {
        if (!Wide3DMath.Expands(kind)) { return Coordinates.Box16x9(render); }
        return Coordinates.OutputViewport(render, Wide3DMath.SlotAspect(cfg, render, kind));
    }

    public static RectI UiBox(WsConfig cfg, SizeI render, PolicyKind kind) {
        // Wide targets keep the stock box (including stock centring when the copy truncates by one pixel).
        if (kind != PolicyKind.Tall) { return Coordinates.Box16x9(render); }
        RectI output = UiRegion(cfg, render, kind);
        RectI band = Coordinates.Box16x9(output.Size);
        return new RectI(output.X + band.X, output.Y + band.Y, band.W, band.H);
    }

    /// <summary>The output copy's rectangle in the window under the applied policy (review M1): the stock 16:9 copy
    ///     when pillarboxed, the slot-aware one while wide (2560x1080 wide: the whole window).</summary>
    public static RectI OutputViewport(WsConfig cfg, SizeI window, PolicyKind kind) =>
        Coordinates.OutputViewport(window, Wide3DMath.SlotAspect(cfg, window, kind));

    /// <summary>A new snapshot from the live readings; <paramref name="seq"/> is the sequence number to give it.</summary>
    public static WiderscreenState Build(long seq, WsConfig cfg, SizeI window, SizeI render, SizeI target,
                                         PolicyInputs inp, bool wide3d_available, ResolutionSource source) =>
        Build(seq, cfg, window, render, target, inp, PolicyDecision.Decide(cfg, render, inp, wide3d_available), source);

    /// <summary>A new snapshot with the policy decision in force (<paramref name="d"/>: the applied one, which may lag
    ///     the rule's answer while a map change is held).</summary>
    public static WiderscreenState Build(long seq, WsConfig cfg, SizeI window, SizeI render, SizeI target,
                                         PolicyInputs inp, PolicyDecision d, ResolutionSource source) {
        return new WiderscreenState {
            Sequence = seq, Mode = cfg.Mode, Aspect = cfg.Aspect, AnchorMode = cfg.AnchorMode,
            Window = window, Render = render, SceneTarget = target,
            Box16x9 = UiBox(cfg, render, d.Kind), OutputViewport = OutputViewport(cfg, window, d.Kind),
            UiRegion = UiRegion(cfg, render, d.Kind), Policy = d.Kind, Reason = d.Reason, Scene = inp.Scene,
            ResolutionSource = source,
        };
    }

    /// <summary>Where the render size comes from (review L4): <see cref="ResolutionSource.Game"/> when no override is
    ///     asked for, <see cref="ResolutionSource.Override"/> only while the window is the size asked for, else
    ///     <see cref="ResolutionSource.OverrideNotApplied"/> (a hook missing, or the window resized since).</summary>
    public static ResolutionSource Source(SizeI requested, SizeI window, SizeI monitor = default) =>
        requested.IsEmpty ? (!monitor.IsEmpty && window == monitor ? ResolutionSource.Monitor : ResolutionSource.Game)
        : window == requested ? ResolutionSource.Override
        : ResolutionSource.OverrideNotApplied;

    /// <summary>Whether two snapshots differ in anything but the sequence number.</summary>
    public static bool SameContent(WiderscreenState a, WiderscreenState b) => a with { Sequence = 0 } == b with { Sequence = 0 };

    public static StateChange? Change(WiderscreenState old, WiderscreenState candidate) =>
        SameContent(old, candidate) ? null : new StateChange {
            Old = old, New = candidate with { Sequence = old.Sequence + 1 },
        };

    public static string Name(PolicyReason r) => r switch {
        PolicyReason.Unknown => "unknown",
        PolicyReason.DependencyOnly => "dependency_only",
        PolicyReason.AspectSetting16x9 => "aspect_setting_16x9",
        PolicyReason.NotWiderThan16x9 => "not_wider_than_16x9",
        PolicyReason.PreRenderedRoom => "prerendered_room",
        PolicyReason.Movie => "movie",
        PolicyReason.SphereGrid => "sphere_grid",
        PolicyReason.LoadingScreen => "loading_screen",
        PolicyReason.WideNotAvailable => "wide_not_available",
        PolicyReason.ForcedByConsumer => "forced_by_consumer",
        PolicyReason.Tall3D => "tall_3d",
        PolicyReason.Wide3D => "wide_3d",
        PolicyReason.Wide3DFixOff => "fix_wide3d_off",
        _ => r.ToString(),
    };

    public static string Name(PolicyKind k) => k switch { PolicyKind.Wide => "wide", PolicyKind.Tall => "tall", _ => "pillarbox16x9" };

    public static string Name(SceneKind s) => s switch { SceneKind.Scene3D => "3d", SceneKind.PreRendered => "prerendered", _ => "unknown" };

    public static string Name(WiderscreenMode m) => m == WiderscreenMode.DependencyOnly ? "dependency-only" : "full";

    public static string Name(AspectSetting a) => a switch { AspectSetting.SixteenByNine => "16:9", AspectSetting.Custom => "custom", _ => "window" };

    /// <summary>One readout line: what is drawn, how big, and why.</summary>
    public static string Readout(WiderscreenState s, WsConfig cfg) {
        string aspect = cfg.Aspect == AspectSetting.Custom ? $"custom {cfg.AspectW}:{cfg.AspectH}" : Name(cfg.Aspect);
        string src = s.ResolutionSource switch {
            ResolutionSource.Override => "override",
            ResolutionSource.Window => "window",
            ResolutionSource.Monitor => "monitor",
            ResolutionSource.OverrideNotApplied => "override NOT applied",
            _ => "game",
        };
        return $"widerscreen: render {s.Render} ({src}), window {s.Window}, scene target {s.SceneTarget}, " +
               $"box {s.Box16x9}, output {s.OutputViewport}, policy {Name(s.Policy)} ({Name(s.Reason)}), scene {Name(s.Scene)}, " +
               $"mode {Name(s.Mode)}, aspect {aspect}";
    }
}
