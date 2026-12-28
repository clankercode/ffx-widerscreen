# The Widerscreen API (1.4)

Widerscreen (`xertrov.widerscreen`) lets FINAL FANTASY X HD fill wide and tall windows, and keeps its HUD placed.
Other Fahrenheit mods can read what it computes and take part. `Xertrov.Widerscreen.Api` is a namespace of plain
data types and small interfaces that the live module implements; this page is its reference.

Every code example here is a line of the sample mod in [`samples/`](../samples/Xertrov.Widerscreen.Sample), so the
repository's build compiles all of them, and a test fails when this page and the sample drift apart. The sample is
one file, `SampleModule.cs`, and is small enough to read whole: start there, and come back for the rules. Its
[README](../samples/README.md) says how to build and install it, and what its settings do.

1. [Overview](#1-overview): versions and threads
2. [Referencing Widerscreen](#2-referencing-widerscreen): the compile-only reference, and what to do without it
3. [Reading the screen](#3-reading-the-screen): is the picture wide now?
4. [Placing an overlay](#4-placing-an-overlay): your own drawing where the HUD is
5. [Moving a HUD group](#5-moving-a-hud-group): the layout callback, and the groups
6. [Forcing pillarbox in a scene](#6-forcing-pillarbox-in-a-scene)
7. [Hooking the Tk writers yourself](#7-hooking-the-tk-writers-yourself): the group being drawn, and chain order
8. [Patches](#8-patches): what Widerscreen patched, `Find`, `Register`
9. [Dependency-only mode](#9-dependency-only-mode)
10. [Changelog of the API](#10-changelog-of-the-api)

## 1. Overview

### What there is

| Type | Since | For |
|---|---|---|
| `IWiderscreen` | 1.0 | the version, the state of the screen, events on change |
| `Coordinates` | 1.0 | the 16:9 box, anchor shifts, conversions between the game's UI spaces and screen pixels |
| `UiGroups` | 1.0 | the stable ids of the UI groups |
| `IWiderscreenLayout` | 1.2 | moving, rescaling, re-anchoring or hiding a UI group |
| `IWiderscreenPolicy` | 1.4 | asking Widerscreen to keep a scene at 16:9 |
| `IWiderscreenPatches` | 1.4 | the runtime patches: listing, `Find`, `Register` |
| `IWiderscreenHooks` | 1.4 | what Widerscreen's hooks know while they run (the group being drawn) |

The data types are records you build with an object initializer and read by property: `StateChange`,
`WiderscreenState`, `ScreenLayout`, `PolicyContext`, `UiLayoutContext`, `UiPlacement`, `PatchRequest`, `PatchInfo`,
and the geometric values `SizeI`, `RectI` and `PointF`.

The module is `Xertrov.Widerscreen.WiderscreenModule`. It implements every interface in the table, so cast the one
you need: `ws is IWiderscreenPolicy policy`.

### Versions

The API is 1.4: `ApiVersion.Major` is 1 and `ApiVersion.Minor` is 4. Within major 1 it only grows: new types, new
interfaces, new enum values, new optional properties, new static members, new overloads. Nothing is removed, renamed
or retyped, and nothing this page promises is narrowed. So a mod compiled against 1.0 loads with every 1.x. The repository keeps a snapshot of the public surface per minor version, and a test fails on any other kind of
change.

`ApiVersion` is compiled into your mod, so compare it with the loaded module:

```text
module.ApiMajor == ApiVersion.Major && module.ApiMinor >= 4
```

Ask for the minor of the newest member you use, as section 10 lists it, before you call any static member of that
minor too (the statics live in the loaded dll, not in your mod). A cast to an interface is a second guard, at the
type level.

The records have no positional constructor. A member added later is optional, so an initializer written against 1.0
still compiles and loads; read by property, never by position.

### Threads

Widerscreen computes in the game update (Fahrenheit's `GameLoop.PreUpdate`) and in its render hooks. The table says
where each member belongs.

| Member | From | Note |
|---|---|---|
| `ApiMajor`, `ApiMinor`, `State` | any thread | `State` is an immutable snapshot |
| `StateChanged`, `Resized`, `PolicyChanged`, `SceneChanged` | raised on the game thread | subscribe from your `init`; runs synchronously during a game update or just after a Widerscreen resize commits (even while Esc is open); unchanged snapshots are not republished |
| `RegisterLayout`, and the `IDisposable` it returns | any thread | takes effect at the next game update |
| `UiSpread`, `GetPlacement`, `IsPlaced` | any thread | no allocation, no lock |
| a `UiLayoutCallback` | game thread, once per game update per group | keep it cheap; one that throws is skipped and logged once |
| `ForcePillarbox`, and the `IDisposable` it returns | any thread | takes effect at the next game update |
| a `PolicyPredicate` | game thread, once per game update | keep it cheap; one that throws counts as false and is logged once |
| `CurrentUiGroup` | any thread; it means something on the game thread, inside a draw | null outside every marked group |
| `Patches`, `Find`, a patch handle's `Info` | any thread | each allocates a snapshot: not per frame |
| `Register`, a patch handle's `Dispose` | game thread, or your `init` | it writes memory |
| `Coordinates`, `UiGroups` | any thread | pure functions and constants |

A throwing event subscriber is logged once and skipped. On the first failure to enter this slow path, earlier
subscribers to that event receive the same change a second time; after that, dispatch calls them individually.

## 2. Referencing Widerscreen

Your mod references `xertrov.widerscreen.dll` to compile, and does not ship it. Fahrenheit shares one mod's assembly
with every mod that references it. A second copy in your mod's folder must never ship: your mod would then be
talking to a `WiderscreenModule` type other than the loaded one. And your mod has to start when Widerscreen is not
there (next section).

Inside this repository the sample uses a project reference. The two lines that matter are `Private=false` and
`ExcludeAssets=runtime;native`.

```xml
<!-- docs:csproj -->
<!--
    xertrov.widerscreen-sample: a consumer of Widerscreen's public API (docs/api.md). The reference to
    Widerscreen is compile-only: Fahrenheit shares a mod's assembly with every mod that references it, so a
    second copy of xertrov.widerscreen.dll must never ship here (the types would differ). Without Widerscreen
    loaded, this mod logs one line and does nothing.
-->
<PropertyGroup>
    <WsIsMod>true</WsIsMod>
    <AssemblyName>xertrov.widerscreen-sample</AssemblyName>
    <AssemblyTitle>Widerscreen sample</AssemblyTitle>
    <Description>An example mod on Widerscreen's public API: a moved HUD group, a forced pillarbox, an overlay, a registered patch.</Description>
    <Version>0.1.0</Version>
    <Authors>XertroV</Authors>
    <FhManifestFlags>NONE</FhManifestFlags>
    <RootNamespace>Xertrov.Widerscreen.Sample</RootNamespace>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
</PropertyGroup>

<ItemGroup>
    <!-- in this repository: the project. Elsewhere: a Reference to the release zip's xertrov.widerscreen.dll
         with the same two lines (docs/api.md, "Referencing Widerscreen") -->
    <ProjectReference Include="../../src/Xertrov.Widerscreen/Xertrov.Widerscreen.csproj">
        <Private>false</Private>
        <ExcludeAssets>runtime;native</ExcludeAssets>
    </ProjectReference>
</ItemGroup>
```

Anywhere else, reference the dll from a Widerscreen release zip, with the same two lines:

```text
<ItemGroup>
  <Reference Include="xertrov.widerscreen">
    <HintPath>path\to\xertrov.widerscreen\xertrov.widerscreen.dll</HintPath>
    <Private>false</Private>
    <ExcludeAssets>runtime;native</ExcludeAssets>
  </Reference>
</ItemGroup>
```

Checked on 2026-12-28 with Fahrenheit 1.1.0: the sample's sources, built as a mod with this reference,
publish without a copy of `xertrov.widerscreen.dll`, and the mod's `deps.json` does not list it. The Fahrenheit SDK
already packs a NuGet package on build, but none is published for Widerscreen yet; that is tracked in
[clankercode/ffx-widerscreen#1](https://github.com/clankercode/ffx-widerscreen/issues/1).

List your mod after `xertrov.widerscreen` in `mods/loadorder` (above it in the launcher's list, which is written to
that file from the bottom up). The handle below works in any order (Fahrenheit
constructs every module before any `init` runs), but the order decides how your hooks nest with Widerscreen's
(section 7).

### When Widerscreen is absent

A compile-only reference is not in your mod's `deps.json`. When Widerscreen is not loaded, the runtime cannot compile
a method that uses a Widerscreen type: it throws `FileNotFoundException` the first time that method runs. The runtime
compiles a whole method before its first line, so the use fails it wherever it sits, branch taken or not:

- an `is`, an `as` or a cast;
- a method you call, through its return type, or through its parameter type once it is called;
- a field of yours whose type is a Widerscreen type, even for a null check;
- `new` of a Widerscreen class, or of a generic over its types;
- two or more locals of Widerscreen types in one method. (A single local that is only ever null got through in the
  check below, and failed in one of its cases: do not build on that.)

An `if` around the code changes nothing: the branch is not what fails, the compiling is. Your fields and methods
may *have* Widerscreen types; only a method that *runs* without the assembly must not use them.

So each method of yours that runs without Widerscreen, which `init` and `render_imgui` do, keeps to two things: a
plain flag (a `bool`, or an `object?` field) and a call to a method whose signature names no Widerscreen type.
Everything typed goes into that method. Mark it `NoInlining`, so it is compiled when it is called, never as part of
the caller. The sample's `init`:

```csharp
// docs:absent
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
```

`start()` is that method in the sample: `void start()`, marked `NoInlining`. It is where the typed lookup sits, and
where everything below is registered. The `try` around it is for a Widerscreen that is not the one this was compiled
against: whatever it throws, the sample says so and does nothing.

The module by its type, then its version, inside `start()`:

```csharp
// docs:find-widerscreen
/// <summary>The module by its type, then its version: Widerscreen 1.4 or newer, or null. Only start() calls
///     this, so it never runs without xertrov.widerscreen.dll.</summary>
private IWiderscreen? find_widerscreen() =>
    new FhModuleHandle<Xertrov.Widerscreen.WiderscreenModule>(this).try_get_module(out var module)
    && module.ApiMajor == ApiVersion.Major && module.ApiMinor >= 4 ? module : null;
```

Ask for the minor of the newest member you use (section 10). The sample uses members of 1.4, so it stops at an older
Widerscreen with one line in the log. When `start()` has its Widerscreen, it sets `_loaded`, and that flag is all
that `render_imgui` reads (section 4).

Checked on 2026-12-02 with a small .NET 10 x64 Linux program (a compile-only reference whose dll was left out; tiered
compilation on and off gave the same results): every case in the list above threw `FileNotFoundException`, and the
flag-plus-call shape ran without the assembly, also after 200 000 calls (tier-1 compilation), with and without
`NoInlining`. A typed method that is reached throws, and the type-free caller can catch it: that is what the `try`
in the sample's `init` is for. Live matrix row D on 2026-12-02 also confirmed that this sample's `init` and
`render_imgui` run without Widerscreen in the x86 game under Wine.

## 3. Reading the screen

`IWiderscreen.State` is an immutable snapshot of what Widerscreen knows about the screen. Read it from any thread.

| Field | What it says |
|---|---|
| `Policy`, `Reason` | what the 3D view does now (the stock 16:9 box, wide, tall), and why |
| `IsWide` | true while `Policy` is `PolicyKind.Wide` |
| `Scene` | a real-time 3D scene, or a pre-rendered room |
| `Mode` | full or dependency-only |
| `Window`, `Render`, `SceneTarget` | sizes in pixels: the window's client area, the back buffer, the 3D scene's render target |
| `Box16x9` | the centred 16:9 box inside the render, in screen pixels; the UI spaces map onto it |
| `OutputViewport` | where the game's output copy draws the scene; compare pixels against this, not against the box |
| `UiRegion` | the part of the screen the UI may use |
| `Aspect`, `AnchorMode` | the `render.aspect` and `ui.anchor` settings in force |
| `ResolutionSource` | whether the render size is the game's own, Widerscreen's override, a player-sized window, or a monitor size |
| `Layout` | `Render`, `Box16x9`, `UiRegion` and `AnchorMode` in one value, for the `Coordinates` helpers |
| `Sequence` | counts the published changes |

The first question most mods have is whether the picture is wide right now. Subscribe once your lookup has its
Widerscreen, in `start()` in the sample (section 2):

```csharp
// docs:subscribe
ws.StateChanged += on_state_changed;                           // section 3: the handler, on the game thread
```

```csharp
// docs:is-wide
private void on_state_changed(StateChange change) {
    // IsWide says whether the view is wide now (Policy == Wide): read it any time from ws.State, or react
    // here, where it changed. In dependency-only mode it is never true: the policy stays Pillarbox16x9 and the
    // reason says why (DependencyOnly), whatever the window's shape.
    if (change.New.IsWide != change.Old.IsWide) {
        _logger.Info($"the view is {(change.New.IsWide ? "wide" : "16:9")} now: {change.New.Policy}, {change.New.Reason}");
    }
    if (change.PolicyChanged) { log_party_list_placement(); }
}
```

`IsWide` is true only while the policy is `Wide`. It is false for a tall view, for every 16:9 picture, and always in
dependency-only mode. There the policy is `Pillarbox16x9` with the reason `DependencyOnly`, whatever the window's
shape, because Widerscreen changes no pixel of its own in that mode (section 9). So a mod that draws at the far left
or right of the window, where a 16:9 picture has black bars, asks `State.IsWide` and not what the window's aspect
is; a 21:9 window is not a 21:9 picture.

`Reason` tells why the policy is what it is:

| `Policy` | `Reason` | Because |
|---|---|---|
| `Pillarbox16x9` | `DependencyOnly` | the mode is dependency-only |
| | `Wide3DFixOff` | the `fix.wide3d` switch is off |
| | `AspectSetting16x9` | the `render.aspect` setting is 16:9 |
| | `NotWiderThan16x9` | the target is 16:9 already (the name predates tall windows) |
| | `LoadingScreen` | a loading screen is up |
| | `Movie` | a movie or a movie picture is playing |
| | `SphereGrid` | the sphere grid is up |
| | `PreRenderedRoom` | the room has a pre-rendered background |
| | `WideNotAvailable` | the scene would be wide, but Widerscreen's wide-3D hooks are not installed |
| | `ForcedByConsumer` | a mod asked for 16:9 (section 6) |
| `Wide` | `Wide3D` | a 3D scene, and the setting asks for a wider aspect |
| `Tall` | `Tall3D` | a 3D scene with a taller-than-16:9 target |
| any | `Unknown` | nothing is known yet (before the first game frame) |

The four events are raised on the game thread right after a new state is published: `StateChanged` for every
change, then `Resized`, `PolicyChanged` or `SceneChanged` for the change in hand. Inside a handler, `State` is
already `change.New`; `change.Old` is what it was before. They keep coming while the Esc menu is open: the menu
stops the game's main loop, not Fahrenheit's update, and a window resized then is published within a second, with
the menu still up (checked live on 2026-12-02). `Resized` means the game took the new size (window, render or scene
target), not that the window frame was dragged.

Elsewhere, read `State` whenever you need it. Section 4 reads `State.Layout` while it draws.

## 4. Placing an overlay

To put your own drawing where the HUD is, beside the turn-order list or over the help band, convert a UI point with
the anchors and the spread Widerscreen gives that group. `render_imgui` runs every frame with or without
Widerscreen, so it follows the rule of section 2: it reads a flag, and the typed drawing is in `draw_overlay()`.

```csharp
// docs:overlay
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
```

- `State.Layout` is the screen layout in force. `draw_overlay` runs on the render thread, from `render_imgui`; the
  snapshot is safe to read there.
- `UiSpace.Ui1080` says the point is in 1920x1080 UI units of the 16:9 box (`Ui720` and `Ps2` are the game's other
  UI spaces).
- `Anchor.Right` and `VerticalAnchor.Top` are the corner's anchors, as Widerscreen anchors `battle.turn_order`;
  `layout.UiSpread` is the spread in force.

In a 16:9 picture the label's top-right corner is at (1880, 40). At 2560x1080 with spread 0.75 it is at (2440, 40):
the UI reaches 320 UI units past the box on each side, and the label moves three quarters of the way, which is
exactly how far the turn-order list moves. In dependency-only mode, or wherever the UI is not widened, the shift is
0 and the label stays in the box.

What else the helpers do:

- `AnchorShiftPx(layout, x, y, spread)` is the shift alone, in pixels.
- `FromScreen` with the same arguments is the inverse of the `ToScreen` above.
- The 1.0 members `ToScreen` and `FromScreen`, with one `Anchor`, keep their first meaning: spread 1, horizontal
  only.
- The shift is 0 for a centre anchor, at spread 0, with `ui.anchor = centre16x9`, and wherever the UI region is
  the 16:9 box. In a tall picture a `Top` or `Bottom` anchor moves with the vertical extent.

These statics are 1.4. Check `ApiMinor >= 4` before you call them.

## 5. Moving a HUD group

Widerscreen computes a placement for each UI group it places: the group's natural anchor, moved toward the edge of
the screen by the spread. A layout callback gets that placement and returns the one to draw. Three steps: see
whether the group can move, register, and read back what was applied.

```csharp
// docs:register-layout
private void move_party_list(IWiderscreen ws) {
    if (ws is not IWiderscreenLayout layout) { return; }                    // API older than 1.2
    // a reserved id (no hook marks it yet) cannot move: ask before you bother
    if ((UiGroups.Capabilities(UiGroups.BattlePartyHp) & UiGroupCaps.Offset) == 0) { return; }
    _layout = layout.RegisterLayout(party_list_higher);                     // takes effect at the next game update
}
```

- `UiGroups.Capabilities(id)` says what a placement for the group can do in this build. `Offset | Scale | Hide`: move,
  scale and hide. `UiGroupCaps.Offset`: move only. `UiGroupCaps.None`: a reserved id; callbacks still see it, but
  nothing moves. It is a fact of the build and does not change with the picture.
- `RegisterLayout` returns an `IDisposable`. A lower `priority` runs first; equal priorities run in registration
  order. Widerscreen's own placement is computed before every callback.

The callback moves the party list 60 UI units up:

```csharp
// docs:move-hud
// A layout callback: the group's context and the placement Widerscreen computed for it. Return what you want;
// return `current` unchanged for every other group.
private UiPlacement party_list_higher(UiLayoutContext context, UiPlacement current) =>
    context.GroupId == UiGroups.BattlePartyHp && _settings?.move_hud.get() == true
        ? current with { OffsetY = current.OffsetY - 60f }                   // 60 UI units (of 1080) up
        : current;
```

It runs on the game thread once per game update per group, in every picture and mode: wide, tall, pillarboxed,
full or dependency-only. `current` is the placement so far: Widerscreen's default, then what each earlier callback
returned. Return it unchanged for every group that is not yours. Keep the callback cheap, and never throw: one that
throws is skipped for that update and logged once.

An offset is in UI units of the 16:9 box (1920 across, 1080 down, y downward), on top of the anchor shift.

The same record takes the other edits:

```csharp
// docs:placement-edits
UiPlacement at_right_edge = current with { Anchor = Anchor.Right };           // the other edge; the group keeps its pixels
UiPlacement smaller       = current with { Scale = 0.9f };                   // 90 % of the game's size (one factor for x and y)
UiPlacement hidden        = current with { Hidden = true };                  // nothing of the group is drawn
UiPlacement half_way      = current with { Spread = 0.5f };                  // this group only: half way to the edge
UiPlacement nudged        = current with { OffsetX = current.OffsetX + 40f };    // 40 UI units (of 1920) to the right, on top of the rest
```

What applies where:

- An offset, a scale or a hide is drawn in every picture, dependency-only mode included.
- A spread moves a group only while the UI is widened: full mode, `fix.ui` on, a wide or tall 3D scene. Elsewhere
  the extents and the spread are 0.
- An offset for `field.minimap` applies only while the UI is widened: its 3D map follows its panel through the
  widened minimap camera, which does not exist in a 16:9 picture.
- The minimap, the autosave icon and the blitz plates and score take offsets only.

To know what was asked for and what is really drawn:

```csharp
// docs:placement-readback
private void log_party_list_placement() {
    if (_ws is not IWiderscreenLayout layout) { return; }
    UiPlacement drawn = layout.GetPlacement(UiGroups.BattlePartyHp);         // what the next frame draws the group with
    _logger.Info($"battle.party_hp: offset y {drawn.OffsetY} UI units; applied: {drawn.IsApplied}");
    // IsApplied false: Widerscreen's UI writer hooks are not installed, or the group cannot do what was asked
}
```

`IsApplied` is false while Widerscreen's writer hooks are not installed, and when a callback asked for something
the group cannot do in this picture (the list above). The placement reported is then the one that is applied.

To let go (your mod's own switch, a scene it is done with), dispose what you registered. Nothing of it has to
happen at a particular time, and a registration nobody disposes simply stays.

```csharp
// docs:let-go
private void release_all() {
    _layout?.Dispose();                                 // the callback is gone at the next game update
    _layout = null;
    _forced?.Dispose();                                 // Widerscreen decides the picture again
    _forced = null;
    _patch?.Dispose();                                  // the expected bytes go back while the site still holds ours
    _patch = null;
}
```

### The UI groups

Every id, and what a placement for it can do. The anchor column is the edge the `ui.spread` setting moves the group
toward, horizontally and on a screen taller than 16:9; `Centre` keeps it in the 16:9 box. A callback can re-anchor a
group.

| Id | A placement can | Anchor | Where it is |
|---|---|---|---|
| `battle.command` | whole | Left/Bottom | Command window and its sub-lists (Skill, Magic, Item, ...) |
| `battle.command_right` | whole | Left/Bottom | The right page of the command list |
| `battle.party_hp` | whole | Right/Bottom | Party HP, MP and overdrive list |
| `battle.turn_order` | whole | Right/Top | CTB turn-order list |
| `battle.help` | whole | Left/Top | The battle help band at the top |
| `battle.info` | whole | Centre/Top | The target's HP and element lamps under the help band |
| `battle.simple_help` | whole | Centre/Top | The one-line help plate at the top |
| `battle.scan` | whole | Centre/Centre | Scan and Sensor window |
| `battle.limit` | whole | Centre/Centre | Overdrive minigames (timers, reels) |
| `msg.window` | whole | Centre/Centre | Event dialogue windows |
| `msg.choice` | whole | Centre/Centre | Choice lists and the hand cursor inside a message window |
| `msg.movie_text` | whole | Centre/Bottom | Subtitles over movies; placed while a movie plays |
| `menu.main` | whole | Centre/Centre | The Triangle menu and its sub-screens, as one 16:9 page |
| `blitz.narration` | whole | Left/Bottom | Blitzball narration lines |
| `blitz.choices` | whole | Left/Top | Blitzball command and tech lists |
| `field.minimap` | offsets only | Centre/Centre | Field minimap. An offset applies only while the UI is widened; its corner is the map's own (left or right) |
| `system.autosave_icon` | offsets only | Right/Bottom | The autosave chocobo |
| `blitz.plates` | offsets only | Right/Top | Blitzball player plates, and the name windows over them |
| `blitz.score` | offsets only | Right/Bottom | Blitzball TIME and score box |
| `battle.summon` | reserved | Centre/Centre | Aeon summon prompt |
| `battle.numbers` | reserved | Centre/Centre | Damage numbers (placed by projecting 3D points) |
| `battle.cursor` | reserved | Centre/Centre | Target and active-character cursors |
| `battle.results` | reserved | Centre/Centre | Post-battle AP, items and gil pages |
| `field.prompt` | reserved | Centre/Centre | Field button prompts and touch markers |
| `menu.help_bar` | reserved | Centre/Centre | The menu's top help line |
| `menu.shop` | reserved | Centre/Centre | Item and weapon shops |
| `menu.customize` | reserved | Centre/Centre | Customize |
| `menu.name_entry` | reserved | Centre/Centre | Naming screen |
| `menu.sphere_grid` | reserved | Centre/Centre | Sphere grid |
| `menu.world_map` | reserved | Centre/Centre | Airship destination map |
| `menu.backdrop` | reserved | Centre/Centre | Full-screen fills: always drawn across the whole picture, outside every group |
| `title` | reserved | Centre/Centre | Title screen |
| `iggy.menu` | reserved | Centre/Centre | Iggy screens (Esc menu, settings, save and load) |
| `fmv.skip_prompt` | reserved | Centre/Centre | The FMV skip icon |
| `event.sprites` | reserved | Centre/Centre | Opening credits and other event sprites |
| `ui.other` | reserved | Centre/Centre | Everything on the Tk path that no other group claims |

An id is permanent once released; later minor versions only add ids. `UiGroups.All` lists them and
`UiGroups.IsKnown(id)` checks one. `IsPlaced(id)` and `Capabilities(id) != UiGroupCaps.None` say the same thing.

## 6. Forcing pillarbox in a scene

A scene can be better at 16:9: one where your mod has its own widescreen fix, or a room where a wide view shows
something the game was not meant to show. Ask Widerscreen to keep the stock picture there.

```csharp
// docs:force-pillarbox
private void force_pillarbox_in_room(IWiderscreen ws) {
    if (ws is not IWiderscreenPolicy policy) { return; }                     // API older than 1.4
    // The predicate runs when Widerscreen decides the policy for a frame; true keeps the stock 16:9 picture.
    _forced = policy.ForcePillarbox(ctx => ctx.Scene == SceneKind.Scene3D && ctx.RoomId == room());
    // While it holds, WiderscreenState says Pillarbox16x9 with the reason ForcedByConsumer. Dispose _forced (or
    // never ask) to let Widerscreen decide again.
}

private int room() => (int)(_settings?.pillarbox_room.get() ?? 93);
```

- The predicate runs on the game thread once per game update while its request is registered, and once more in the
  path that commits a window resize. Keep it cheap and never throw: one that throws counts as false and is logged
  once per request.
- It runs inside Widerscreen's update. A flag your mod sets in its own `PreUpdate` is seen one update late
  (Widerscreen is listed first); a direct read of the game is seen at once.
- `PolicyContext` has the scene (`Scene`, `Movie`, `SphereGrid`, `LoadingScreen`), `RoomId`, `Render`, and what
  Widerscreen's own rule decided (`Rule`, `RuleReason`). `RuleReason` is never `ForcedByConsumer`: it is the rule
  before any request.
- `RoomId` is the save data's current room id, 0 before a save is loaded. On the update a room change starts it may
  still name the old room, or already the new one: a predicate that keys on it should expect one update of either.

What the request does:

- It only turns a `Wide` or `Tall` answer into the stock 16:9 picture. Where Widerscreen already keeps 16:9 (a
  pre-rendered room, a movie, the sphere grid, a loading screen) or in dependency-only mode, it changes nothing and
  the reason stays what it was.
- While it holds, `State` says `Pillarbox16x9` with the reason `ForcedByConsumer`, so `IsWide` is false, and
  `PolicyChanged` fires as for any policy change. One log line says when a request starts or stops holding.
- It takes effect at the next game update, through the same path as a settings change.
- Several requests combine with OR: any predicate that is true holds the picture. `priority` is reserved for request
  kinds a later minor version may add that conflict with pillarbox. Today the highest priority among the holding
  requests is only logged.
- Dispose the result to release the request; disposing twice is fine. `ForcePillarbox` is safe to call from any
  thread and works in any load order.

## 7. Hooking the Tk writers yourself

Fahrenheit chains the hooks of several mods on one function, so your mod can hook a Tk draw function next to
Widerscreen. Two things to know: which group a call draws for, and what the call's arguments mean at your place in
the chain.

The sample's optional quad counter (`sample.quad_counter`, off by default) hooks `graphicFontDraw` (FFX.exe
0x00640660) and counts the glyphs each group draws.

```csharp
// docs:current-group
// Inside a hook of your own on a Tk draw function (the game thread): the group this call draws for.
string? group = (_ws as IWiderscreenHooks)?.CurrentUiGroup;              // null outside every marked group
if (group != null) { _quads[group] = _quads.GetValueOrDefault(group) + 1; }   // one glyph of this group: count it
```

Widerscreen's hooks push and pop the group around each placing function, in every mode; `CurrentUiGroup` is the top
of that stack. It is null outside every marked group. Deferred hand cursors, event sprites, the field minimap's 3D
map, Iggy menus and every fill are not on that stack. The group is what Widerscreen will move, so what your hook
appends to the draw inside the group comes out placed with it.

Always chain to the next hook. The sample resolves the next link on first use and keeps it:

```csharp
// docs:chain
(_font_draw_next ??= new FhCallHandle<FontDrawFn>(new FhCallLocation("FFX.exe", OFF_FONT_DRAW)).chain_from(h_font_draw).fnptr!)(rec, name, x, y, slot);
```

Order. Fahrenheit runs the hooks of later-loaded modules outermost. A mod listed after Widerscreen sees the writer's
arguments before Widerscreen's shift, and whatever its call appends to the draw is moved by the group's placement:
an edit of a colour or a texture coordinate carries through, and positions end up shifted. A mod listed before
Widerscreen sees the arguments already shifted.

3D-anchored elements (damage numbers, the battle cursors) are placed by projecting 3D points. A mod that calls
`PhyreScene_Project3DPointOntoScreen` (FFX.exe 0x006526a0) through its own `FhCallHandle` gets Widerscreen's
corrected x, because a call through the function's entry runs the whole chain.

`IWiderscreenHooks` is 1.4: check `ApiMinor >= 4` before the cast.

## 8. Patches

Widerscreen writes a few bytes into FFX.exe while the game runs. `IWiderscreenPatches` lists them, tells whether an
address you want to patch is inside one, and takes a patch of your own through the same checks Widerscreen's go
through.

```csharp
// docs:patches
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
```

The sample logs a `Find` on a Widerscreen-owned site during `init` as a reminder to stay off reserved ranges.
It calls `update_patch_demo` from `GameLoop.PreUpdate`: `sample.patch_demo` (off by default) registers once when
on, and disposes the handle when off. Toggle it off and back on to retry a registration that was refused or failed.

### Looking before you patch

`Find(address, length)` returns the registered patch whose range overlaps `[address, address + length)`, or null.
For a Widerscreen patch the range is the site plus the opcode bytes Widerscreen checks around its own. A hit means
stay off it, whatever its status: Widerscreen applies some of its patches only in some modes and scenes, so a site
that holds the game's bytes now (`Original`) may be written later. `Patches` lists every registered patch,
Widerscreen's own and every consumer's. On each, `Current` is what was at the site when the snapshot was taken;
without a lock, so a value the game thread changes in the same instant can be one update stale.

### Registering a patch

`Register` writes at once and returns a handle whatever happened. `handle.Info.Status` says how it went.

| `Status` | What happened |
|---|---|
| `PatchStatus.Applied` | the replacement bytes are in place |
| `PatchStatus.Refused` | nothing was written: the range overlaps a registered patch, or the bytes there were not the expected ones (another mod?). One log line names the reason |
| `PatchStatus.Failed` | the memory would not take the write (its protection could not be changed) |

The rules:

- A bad request throws `ArgumentException` and writes nothing: an empty id, empty expected or replacement bytes, a
  replacement longer or shorter than the expected bytes, more than 4096 bytes, an address outside the FFX.exe image,
  or an id that is registered already (Widerscreen's own included).
- Addresses are virtual addresses of FFX.exe (image base 0x400000). `Expected` must be exactly what is at the
  address now: the game's own bytes (Steam build 25501027).
- `PatchKind.Code`, the default, flushes the instruction cache after writing. `PatchKind.Data` does not flush.
  Both make image pages temporarily executable and writable, then restore each page’s previous protection.
- `Id` is unique among all registered patches. Start it with your mod id, like `"mymod.skip_fade"`.
- `Owner` is required. Set it to your mod id (including all dots); it cannot be empty or `xertrov.widerscreen`.
  `Purpose` is listed with the patch.
- Widerscreen's own sites are reserved from the first call on, and refused to any other patch also while they hold
  the game's bytes. So is the range of every consumer patch.
- Call it on the game thread, or from your `init`. It works in any load order.

To release a patch, dispose its handle. The expected bytes go back only if the site still holds exactly the
replacement; else the site is left alone and logged. The entry leaves the listing and its range is free again.
Disposing twice is fine.

There is no restore on unload. Fahrenheit has no unload hook, so a patch nobody disposes stays until the game
exits, and unloading a mod leaves its patches in place.

On Widerscreen's first game update, one log line lists every registered patch: `patches (N): id (owner ...) at
0x... status`.

### Widerscreen's own patches

All code unless marked data. The stock value is what the game's bytes hold.

| Id | Site | Range it reserves | Stock value | For |
|---|---|---|---|---|
| `cull.damage.counter_x` | 0x0079f7f8 | 0x0079f7f7..0x0079f7fc | 0x209 | Damage-number cull, x: the counter compare's imm32, widened while the UI fix applies |
| `cull.damage.popup_x` | 0x0079f947 | 0x0079f945..0x0079f94b | 0x200 | Damage-number cull, x: the popup compare's imm32, widened while the UI fix applies |
| `cull.damage.counter_y` | 0x0079f802 | 0x0079f801..0x0079f807 | 0x1b1 | Damage-number cull, y: the counter compare's imm32, for taller windows |
| `cull.damage.popup_y` | 0x0079f957 | 0x0079f955..0x0079f95c | 0x1a0 | Damage-number cull, y: the popup compare's imm32, for taller windows |
| `cull.limit_bar_x` | 0x0079538b | 0x00795389..0x00795390 | 0x200 | Enemy limit-bar cull, x: the compare's imm32, widened while the UI fix applies |
| `fills.dream_alphas` | 0x0063df89 | 0x0063df83..0x0063df8d | 0x5ac81e6e | Flashback and dream filter: the layer alphas' imm32, zeroed while the fills are widened |
| `output.aspect_slot` | 0x00c34154 | 0x00c34154..0x00c34158 | 16/9 (f32), data | The output copy's aspect slot: the wide scene target's aspect while a scene is wide or tall |

The ids are the `WiderscreenPatchIds` constants. In any other picture the site holds the game's bytes and the status
is `Original`.

## 9. Dependency-only mode

With `mode = dependency-only`, Widerscreen is a library: it changes no pixel of its own. The state, the events and
the helpers still work.

What still acts:

- `State`, the events, `Coordinates` and `UiGroups`. The state reports the stock picture: `Pillarbox16x9` with the
  reason `DependencyOnly`, `IsWide` false, the 16:9 box, extents 0.
- Layout callbacks. They run as in full mode, and a non-identity placement for a placed group is drawn: the group
  moves, scales or hides. That is the one thing that changes the picture. Widerscreen's own default placement is
  the identity there, as its spread and the extents are 0.
- `ForcePillarbox`. The request holds, but changes nothing: the picture is the stock one already, and the reason
  stays `DependencyOnly`.
- The patch listing, `Find` and `Register`, and `CurrentUiGroup`.

What does not act: no resolution override, no wide or tall 3D, no UI cameras, fills, cull or dream patches, no
change to the output aspect slot, no live resize, no Alt+Enter, no on-screen policy readout.

The Video-page crash guard (`fix.videopage`) keeps running, as it does today. It is a crash fix, not a look change.

The minimap is the one group that reports `IsApplied` false for a good offset there: its 3D map follows its panel
only through the widened minimap camera, which dependency-only mode does not have.

## 10. Changelog of the API

Members are listed under the minor version that added them. Changes of behaviour that are not changes of
signature are in the mod's [CHANGELOG](../CHANGELOG.md) under Changed.

### 1.0

- `ApiVersion`. `IWiderscreen`: `ApiMajor`, `ApiMinor`, `State`, the events `StateChanged`, `Resized`,
  `PolicyChanged`, `SceneChanged`. `StateChange`.
- `WiderscreenState` (`Sequence`, `Mode`, `Aspect`, `AnchorMode`, `Window`, `Render`, `SceneTarget`, `Box16x9`,
  `OutputViewport`, `UiRegion`, `Policy`, `Reason`, `Scene`, `ResolutionSource`, `Layout`), `ScreenLayout`,
  `SizeI`, `RectI`, `PointF`.
- Enums: `UiSpace`, `Anchor`, `WiderscreenMode`, `AspectSetting`, `UiAnchorMode`, `PolicyKind` (`Pillarbox16x9`,
  `Wide`), `PolicyReason` (`Unknown`, `DependencyOnly`, `AspectSetting16x9`, `NotWiderThan16x9`, `PreRenderedRoom`,
  `Movie`, `SphereGrid`, `LoadingScreen`, `WideNotAvailable`, `ForcedByConsumer` (declared from the start, first
  returned in 1.4), `Wide3D`), `SceneKind`, `ResolutionSource` (`Game`, `Override`, `OverrideNotApplied`).
- `Coordinates`: `GameSixteenByNine`, `SpaceSize`, `Fit16x9`, `Box16x9`, `OutputViewport(window)`, `FitAspect`,
  `WiderThan16x9`, `AnchorOffsetPx`, `AnchorOffset`, `Convert`, `ToScreen` and `FromScreen` with one `Anchor`,
  `Scale`.
- `UiGroups`: the first 29 ids, `All`, `IsKnown`.

### 1.1

- `PolicyReason.Wide3DFixOff`. `Coordinates.OutputViewport(window, slot_aspect)`.

### 1.2

- `IWiderscreenLayout`: `UiSpread`, `RegisterLayout`, `GetPlacement`, `IsPlaced`. `UiLayoutCallback`,
  `UiLayoutContext` (`ExtentX`, `ExtentY`), `UiPlacement` and `UiPlacement.Identity`, `VerticalAnchor`.
- `UiGroups`: `battle.info`, `battle.simple_help`, `system.autosave_icon`, `blitz.plates`, `blitz.score`,
  `blitz.narration`, `blitz.choices`, and `IndexOf`.

### 1.3

- `PolicyKind.Tall`, `PolicyReason.Tall3D`, `ResolutionSource.Window`. `ExtentY` is live in a tall UI target.

### 1.4

- `WiderscreenState.IsWide`.
- `IWiderscreenPolicy.ForcePillarbox(predicate, priority)`, with `PolicyContext` and `PolicyPredicate`. A held scene
  reports the reason `PolicyReason.ForcedByConsumer`.
- `IWiderscreenPatches` (`Patches`, `Find`, `Register`), `IWiderscreenPatchHandle.Info`, `PatchRequest`, `PatchInfo`,
  `PatchKind`, `PatchStatus`, and `WiderscreenPatchIds` (`DamageCullCounterX`, `DamageCullPopupX`,
  `DamageCullCounterY`, `DamageCullPopupY`, `LimitBarCullX`, `DreamAlphas`, `OutputAspect`).
- `IWiderscreenHooks.CurrentUiGroup`.
- `UiGroupCaps`, `UiGroups.Capabilities(id)`, `UiGroups.NaturalAnchor(id)`.
- `Coordinates.AnchorShiftPx`, and `ToScreen` / `FromScreen` with an `Anchor`, a `VerticalAnchor` and a spread.
