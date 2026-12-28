// Xertrov.Widerscreen.Sample: a consumer of Widerscreen's public API, and the source of the code snippets in
// docs/api.md (each sits between a `// docs:<id> begin` and a `// docs:<id> end` marker; a test keeps the document
// and this file in step). Public API only: everything it uses of Widerscreen is in Xertrov.Widerscreen.Api or is
// the module type.
//
// While Widerscreen is loaded it:
//   - moves the battle party list up by 60 UI units (sample.move_hud),
//   - keeps one room at 16:9 (sample.pillarbox_room, default 93: Djose Highroad),
//   - draws a label "widerscreen sample" at the top right, anchored like the turn-order list (sample.overlay),
//   - with sample.quad_counter on: hooks graphicFontDraw and logs how many quads each UI group drew,
//   - with sample.patch_demo on: registers a patch of its own (a reserved byte of the image's header, which nothing
//     reads while the game runs): a demo of the patch registry.
// Without Widerscreen it logs one line and does nothing.
//
// The reference to Widerscreen is compile-only: init and render_imgui run without xertrov.widerscreen.dll too, so
// they use none of its types (a method that does fails to compile at run time when the assembly is missing).
//
// A public example, not an automated-play mod: it carries no ff33 achievement block.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Sample;

[FhLoad(FhGameId.FFX)]
public sealed class SampleModule : FhModule {
    private const nint OFF_FONT_DRAW = 0x240660;         // FFX.exe 0x00640660 graphicFontDraw: cdecl (rec, name, x, y, slot)
    private const uint HEADER_RESERVED = 0x0040002a;     // a reserved byte of the image's DOS header (zero in the file)
    private const string LABEL = "widerscreen sample";

    private sealed class SampleSettings : FhSettingProvider<SampleModule> {
        public readonly FhSettingToggle move_hud = new("sample.move_hud", true);
        public readonly FhSettingNumber pillarbox_room = new("sample.pillarbox_room", 93, 0, 999, 1, integers_only: true);
        public readonly FhSettingToggle overlay = new("sample.overlay", true);
        public readonly FhSettingToggle quad_counter = new("sample.quad_counter", false);
        public readonly FhSettingToggle patch_demo = new("sample.patch_demo", false);

        protected override IEnumerable<FhSetting> get() => [move_hud, pillarbox_room, overlay, quad_counter, patch_demo];
    }

    private SampleSettings? _settings;
    private bool _loaded;                       // Widerscreen 1.4 or newer was found and started: entry points read this
    private IWiderscreen? _ws;                  // typed state: only methods that run with Widerscreen loaded touch it
    private IDisposable? _layout, _forced;
    private IWiderscreenPatchHandle? _patch;
    private readonly Dictionary<string, int> _quads = [];
    private int _updates;
    private FontDrawFn? _font_draw_next;

    // ---- 2. finding Widerscreen ----

    /// <summary>Fahrenheit takes a settings provider from the module's constructor only: it loads the saved values
    ///     before any init runs, and refuses a provider made later.</summary>
    public SampleModule() { _settings = new SampleSettings(); }

    public override bool init(FhModContext mod_context, FileStream global_state_file) {
        // docs:absent begin
        // The reference to Widerscreen is compile-only. A method that uses one of its types anywhere (an `is`, a
        // field it reads, the signature of a method it calls: docs/api.md, section 2, has the list) fails to compile
        // at run time when xertrov.widerscreen.dll is missing, whatever branch the code would have taken. init runs
        // without Widerscreen too, so it uses none: it looks the mod up by id, then calls start(), whose signature
        // is type-free.
        bool loaded = FhApi.Mods.get_mods().Any(m => m.Manifest.Id == "xertrov.widerscreen");
        if (!loaded) {
            _logger.Info("widerscreen absent: it is not loaded, so the sample does nothing; " +
                         "list xertrov.widerscreen in mods/loadorder");
            return true;
        }
        try { start(); }
        catch (Exception e) {                           // not the Widerscreen this was compiled against: say so, run on
            _logger.Error($"widerscreen sample: could not start with the Widerscreen that is loaded: {e}");
        }
        return true;
        // docs:absent end
    }

    /// <summary>Everything that names a Widerscreen type, one call away from the entry points that run without it
    ///     (and never inlined into them): the version check, then the registrations of sections 3 to 8.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void start() {
        IWiderscreen? ws = find_widerscreen();
        if (ws == null) {                               // in the load order, but no module with API 1.4 or newer
            _logger.Info("widerscreen is loaded but does not offer API 1.4 (too old, or its module did not load): " +
                         "the sample does nothing");
            return;
        }
        _ws = ws;
        _loaded = true;                                 // from here render_imgui() draws (section 4)
        try {
            // docs:subscribe begin
            ws.StateChanged += on_state_changed;                           // section 3: the handler, on the game thread
            // docs:subscribe end
            ws.Resized += change => _logger.Info($"resized #{change.New.Sequence}: {change.Old.Render} -> {change.New.Render}");
            move_party_list(ws);
            force_pillarbox_in_room(ws);
            if (ws is IWiderscreenPatches patches && patches.Find(0x0079f7f8, 4) is { } site) {
                _logger.Info($"0x0079f7f8 is {site.Id} ({site.Status}); the sample does not patch it");
            }
            FhApi.Events.Common.GameLoop.PreUpdate.subscribe(_ => update_patch_demo(ws));
            if (_settings?.quad_counter.get() == true) { queue_quad_counter(); }
        } catch (Exception e) {
            _logger.Error($"widerscreen sample: {e}");
        }
    }

    // docs:find-widerscreen begin
    /// <summary>The module by its type, then its version: Widerscreen 1.4 or newer, or null. Only start() calls
    ///     this, so it never runs without xertrov.widerscreen.dll.</summary>
    private IWiderscreen? find_widerscreen() =>
        new FhModuleHandle<Xertrov.Widerscreen.WiderscreenModule>(this).try_get_module(out var module)
        && module.ApiMajor == ApiVersion.Major && module.ApiMinor >= 4 ? module : null;
    // docs:find-widerscreen end

    /// <summary>How a consumer lets go (its own switch, a scene it is done with): dispose what it registered.
    ///     Nothing of it needs to run at a particular time, and an undisposed request simply stays. Nothing calls
    ///     this in the sample (Fahrenheit has no unload hook); it is here so the documented release path compiles.</summary>
    // docs:let-go begin
    private void release_all() {
        _layout?.Dispose();                                 // the callback is gone at the next game update
        _layout = null;
        _forced?.Dispose();                                 // Widerscreen decides the picture again
        _forced = null;
        _patch?.Dispose();                                  // the expected bytes go back while the site still holds ours
        _patch = null;
    }
    // docs:let-go end

    // ---- 3. reading the screen ----

    // docs:is-wide begin
    private void on_state_changed(StateChange change) {
        // IsWide says whether the view is wide now (Policy == Wide): read it any time from ws.State, or react
        // here, where it changed. In dependency-only mode it is never true: the policy stays Pillarbox16x9 and the
        // reason says why (DependencyOnly), whatever the window's shape.
        if (change.New.IsWide != change.Old.IsWide) {
            _logger.Info($"the view is {(change.New.IsWide ? "wide" : "16:9")} now: {change.New.Policy}, {change.New.Reason}");
        }
        if (change.PolicyChanged) { log_party_list_placement(); }
    }
    // docs:is-wide end

    // ---- 4. an overlay anchored like a HUD group ----

    // docs:overlay begin
    public override void render_imgui() {
        // The same rule as in init (section 2): this runs every frame with or without Widerscreen, so it reads a
        // bool and calls draw_overlay(), which is never inlined into it.
        if (!_loaded || _settings?.overlay.get() != true) { return; }
        draw_overlay();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void draw_overlay() {
        if (_ws is not IWiderscreenLayout layout) { return; }                   // API older than 1.2
        // The 1080p UI point (1880, 40), anchored Right/Top like the turn-order list and moved by the spread in
        // force: where that list's corner is, in every aspect (2560x1080: (2440, 40)).
        PointF corner = Coordinates.ToScreen(_ws.State.Layout, UiSpace.Ui1080, new PointF(1880f, 40f),
                                             Anchor.Right, VerticalAnchor.Top, layout.UiSpread);
        ImDrawListPtr dl = ImGui.GetForegroundDrawList();
        Vector2 size = ImGui.CalcTextSize(LABEL);
        var top_right = new Vector2((float)Math.Round(corner.X), (float)Math.Round(corner.Y));
        Vector2 pos = top_right - new Vector2(size.X, 0f);                      // the label's top-right corner
        dl.AddRectFilled(pos - new Vector2(4, 2), pos + size + new Vector2(4, 2), 0xA0000000);
        dl.AddText(pos, 0xFFFFFFFF, LABEL);
    }
    // docs:overlay end

    // ---- 5. moving a HUD group ----

    // docs:register-layout begin
    private void move_party_list(IWiderscreen ws) {
        if (ws is not IWiderscreenLayout layout) { return; }                    // API older than 1.2
        // a reserved id (no hook marks it yet) cannot move: ask before you bother
        if ((UiGroups.Capabilities(UiGroups.BattlePartyHp) & UiGroupCaps.Offset) == 0) { return; }
        _layout = layout.RegisterLayout(party_list_higher);                     // takes effect at the next game update
    }
    // docs:register-layout end

    // docs:move-hud begin
    // A layout callback: the group's context and the placement Widerscreen computed for it. Return what you want;
    // return `current` unchanged for every other group.
    private UiPlacement party_list_higher(UiLayoutContext context, UiPlacement current) =>
        context.GroupId == UiGroups.BattlePartyHp && _settings?.move_hud.get() == true
            ? current with { OffsetY = current.OffsetY - 60f }                   // 60 UI units (of 1080) up
            : current;
    // docs:move-hud end

    /// <summary>The other edits a placement takes (docs/api.md, "Moving a HUD group"): <paramref name="which"/> one
    ///     of them, 0 the last.</summary>
    private static UiPlacement edit(UiPlacement current, int which) {
        // docs:placement-edits begin
        UiPlacement at_right_edge = current with { Anchor = Anchor.Right };           // the other edge; the group keeps its pixels
        UiPlacement smaller       = current with { Scale = 0.9f };                   // 90 % of the game's size (one factor for x and y)
        UiPlacement hidden        = current with { Hidden = true };                  // nothing of the group is drawn
        UiPlacement half_way      = current with { Spread = 0.5f };                  // this group only: half way to the edge
        UiPlacement nudged        = current with { OffsetX = current.OffsetX + 40f };    // 40 UI units (of 1920) to the right, on top of the rest
        // docs:placement-edits end
        return which switch { 1 => at_right_edge, 2 => smaller, 3 => hidden, 4 => half_way, _ => nudged };
    }

    // docs:placement-readback begin
    private void log_party_list_placement() {
        if (_ws is not IWiderscreenLayout layout) { return; }
        UiPlacement drawn = layout.GetPlacement(UiGroups.BattlePartyHp);         // what the next frame draws the group with
        _logger.Info($"battle.party_hp: offset y {drawn.OffsetY} UI units; applied: {drawn.IsApplied}");
        // IsApplied false: Widerscreen's UI writer hooks are not installed, or the group cannot do what was asked
    }
    // docs:placement-readback end

    // ---- 6. forcing pillarbox in one room ----

    // docs:force-pillarbox begin
    private void force_pillarbox_in_room(IWiderscreen ws) {
        if (ws is not IWiderscreenPolicy policy) { return; }                     // API older than 1.4
        // The predicate runs when Widerscreen decides the policy for a frame; true keeps the stock 16:9 picture.
        _forced = policy.ForcePillarbox(ctx => ctx.Scene == SceneKind.Scene3D && ctx.RoomId == room());
        // While it holds, WiderscreenState says Pillarbox16x9 with the reason ForcedByConsumer. Dispose _forced (or
        // never ask) to let Widerscreen decide again.
    }

    private int room() => (int)(_settings?.pillarbox_room.get() ?? 93);
    // docs:force-pillarbox end

    // ---- 7. a hook of our own next to Widerscreen's ----

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FontDrawFn(nint rec, nint name, float x, float y, int slot);

    private void queue_quad_counter() {
        if (!new FhCallHandle<FontDrawFn>(new FhCallLocation("FFX.exe", OFF_FONT_DRAW)).hook(this, h_font_draw)) {
            _logger.Error("could not queue the graphicFontDraw hook; no quad counts");
            return;
        }
        FhApi.Events.Common.GameLoop.PreUpdate.subscribe(_ => on_update());
    }

    private void h_font_draw(nint rec, nint name, float x, float y, int slot) {
        // docs:current-group begin
        // Inside a hook of your own on a Tk draw function (the game thread): the group this call draws for.
        string? group = (_ws as IWiderscreenHooks)?.CurrentUiGroup;              // null outside every marked group
        if (group != null) { _quads[group] = _quads.GetValueOrDefault(group) + 1; }   // one glyph of this group: count it
        // docs:current-group end
        // docs:chain begin
        (_font_draw_next ??= new FhCallHandle<FontDrawFn>(new FhCallLocation("FFX.exe", OFF_FONT_DRAW)).chain_from(h_font_draw).fnptr!)(rec, name, x, y, slot);
        // docs:chain end
    }

    private void on_update() {
        if (++_updates < 120) { return; }
        _updates = 0;
        _logger.Info(_quads.Count == 0 ? "Tk quads: none inside a marked group"
            : "Tk quads in 120 updates: " + string.Join(", ", _quads.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")));
        _quads.Clear();
    }

    // ---- 8. patches ----

    // docs:patches begin
    private void update_patch_demo(IWiderscreen ws) {
        if (ws is not IWiderscreenPatches patches) { return; }                   // API older than 1.4

        if (_settings?.patch_demo.get() != true) {
            _patch?.Dispose();                      // restores the expected bytes, if the replacement is still there
            _patch = null;
            return;
        }
        if (_patch != null) { return; }              // do not register again on the next update
        // A patch of our own, through Widerscreen's checks. This one is a demo: a reserved byte of the image's DOS
        // header, which nothing reads while the game runs.
        _patch = patches.Register(new PatchRequest {
            Id = "xertrov.widerscreen-sample.header_byte", Address = HEADER_RESERVED,
            Expected = [0x00], Replacement = [0x5a], Kind = PatchKind.Data,
            Owner = "xertrov.widerscreen-sample", Purpose = "demo only: a reserved header byte",
        });
        PatchInfo info = _patch.Info;                    // live: Status is Applied, Refused (nothing written) or Failed
        _logger.Info($"patch {info.Id} (owner {info.Owner}): {info.Status}");
    }
    // docs:patches end
}
