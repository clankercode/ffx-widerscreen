// Stable UI group ids (census section 4, research/ffx/2026-12-02-widerscreen-census.md in ff33). The layout layer
// (Layout.Pure.cs, API 1.2) places them; the ids are public from v1.0 so consumers can key on them.
// An id is permanent once released. New groups may be added in later minor versions; none is ever renamed.

namespace Xertrov.Widerscreen.Api;

/// <summary>The UI element groups widerscreen knows, by stable string id. Not every id is placed yet: see
///     <see cref="IWiderscreenLayout.IsPlaced"/>.</summary>
public static class UiGroups {
    // battle HUD
    /// <summary>Command window and its sub-lists (Skill, Magic, Item, Summon, Weapon change, gil input). Natural anchor: left.</summary>
    public const string BattleCommand = "battle.command";
    /// <summary>The right page of the command list (TODrawWaitBtlWinRight); by default it moves with
    ///     <see cref="BattleCommand"/>. Natural anchor: left.</summary>
    public const string BattleCommandRight = "battle.command_right";
    /// <summary>Party HP/MP/limit list, bottom right. Natural anchor: right.</summary>
    public const string BattlePartyHp = "battle.party_hp";
    /// <summary>CTB turn-order list, top right. Natural anchor: right.</summary>
    public const string BattleTurnOrder = "battle.turn_order";
    /// <summary>The battle help band at the top. Natural anchor: left (with the command window; API 1.2, was centre).</summary>
    public const string BattleHelp = "battle.help";
    /// <summary>Scan/Sensor window. Natural anchor: centre.</summary>
    public const string BattleScan = "battle.scan";
    /// <summary>Overdrive minigames (timers, reels). Natural anchor: centre.</summary>
    public const string BattleLimit = "battle.limit";
    /// <summary>Aeon summon prompt. Natural anchor: centre.</summary>
    public const string BattleSummon = "battle.summon";
    /// <summary>Damage numbers: placed by projecting 3D points, not anchored.</summary>
    public const string BattleNumbers = "battle.numbers";
    /// <summary>Target and active-character cursors: placed by projecting 3D points, not anchored.</summary>
    public const string BattleCursor = "battle.cursor";
    /// <summary>Post-battle AP/items/gil pages. Natural anchor: centre.</summary>
    public const string BattleResults = "battle.results";

    // field HUD
    /// <summary>Field minimap (scissor and quads). Natural anchor: the game's own minimap corner (left or right).</summary>
    public const string FieldMinimap = "field.minimap";
    /// <summary>Field button prompts and touch markers. Natural anchor: centre.</summary>
    public const string FieldPrompt = "field.prompt";

    // messages
    /// <summary>Event dialogue windows (the game positions each one). Natural anchor: centre.</summary>
    public const string MsgWindow = "msg.window";
    /// <summary>Choice lists and the hand cursor inside a message window. Follows <see cref="MsgWindow"/>.</summary>
    public const string MsgChoice = "msg.choice";
    /// <summary>Subtitles over movies: the message window the event script opens during an FMV. Natural anchor: centre
    ///     (bottom, step 5b). Placed (<see cref="IWiderscreenLayout.IsPlaced"/>): callbacks run for it while a movie
    ///     plays (API 1.4; to 1.3 only with fix.ui on). The movie picture is the 16:9 box, so only an offset, a scale or
    ///     a hide applies there.</summary>
    public const string MsgMovieText = "msg.movie_text";

    // menus
    /// <summary>The main (Triangle) menu and its sub-screens, laid out as one 16:9 page. Natural anchor: centre.</summary>
    public const string MenuMain = "menu.main";
    /// <summary>The menu's top help line. Natural anchor: centre.</summary>
    public const string MenuHelpBar = "menu.help_bar";
    /// <summary>Item and weapon shops. Natural anchor: centre.</summary>
    public const string MenuShop = "menu.shop";
    /// <summary>Customize. Natural anchor: centre.</summary>
    public const string MenuCustomize = "menu.customize";
    /// <summary>Naming screen. Natural anchor: centre.</summary>
    public const string MenuNameEntry = "menu.name_entry";
    /// <summary>Sphere grid (pillarboxed 16:9 by the policy). Natural anchor: centre.</summary>
    public const string MenuSphereGrid = "menu.sphere_grid";
    /// <summary>Airship destination map. Natural anchor: centre.</summary>
    public const string MenuWorldMap = "menu.world_map";
    /// <summary>Full-screen fills: menu and message dimmers, menu backgrounds, dream overlays. Always drawn across the
    ///     whole picture, outside every group: not placed (a placement for it changes nothing).</summary>
    public const string MenuBackdrop = "menu.backdrop";

    // other screens
    /// <summary>Title screen. Natural anchor: centre.</summary>
    public const string Title = "title";
    /// <summary>Iggy screens (Esc menu, settings, save/load): one centred 16:9 rectangle.</summary>
    public const string IggyMenu = "iggy.menu";
    /// <summary>The FMV skip icon. Natural anchor: centre.</summary>
    public const string FmvSkipPrompt = "fmv.skip_prompt";
    /// <summary>Opening credits and other event sprites. Natural anchor: centre.</summary>
    public const string EventSprites = "event.sprites";
    /// <summary>Everything on the Tk path that no other group claims (identity fallback).</summary>
    public const string Other = "ui.other";

    // added in API 1.2 (step 5: the battle help band, the info window and the simple help line anchor differently)
    /// <summary>The battle info window (the target's HP and element lamps under the help band). Natural anchor: centre.
    ///     API 1.2.</summary>
    public const string BattleInfo = "battle.info";
    /// <summary>The battle's simple help line (a one-line plate centred at the top). Natural anchor: centre. API 1.2.</summary>
    public const string BattleSimpleHelp = "battle.simple_help";
    /// <summary>The autosave chocobo (an Iggy movie, chocobo.swf). Natural anchor: right (bottom). API 1.2.</summary>
    public const string SystemAutosaveIcon = "system.autosave_icon";

    // added in API 1.2 (step 5 fix round: the blitzball match HUD, driven by the bltz event scripts)
    /// <summary>Blitzball player plates (bars and digits, and the name windows over them). Natural anchor: right
    ///     (top). API 1.2.</summary>
    public const string BlitzPlates = "blitz.plates";
    /// <summary>Blitzball TIME and score box (and the minimap above it follows the field minimap's anchor, right).
    ///     Natural anchor: right (bottom). API 1.2.</summary>
    public const string BlitzScore = "blitz.score";
    /// <summary>Blitzball narration lines ("... tackles hard!"). Natural anchor: left (bottom). API 1.2.</summary>
    public const string BlitzNarration = "blitz.narration";
    /// <summary>Blitzball command and tech lists (top left; the centred Movement and Forfeit prompts stay
    ///     <see cref="MsgWindow"/>). Natural anchor: left (top). API 1.2.</summary>
    public const string BlitzChoices = "blitz.choices";

    /// <summary>Every group id, in census order.</summary>
    public static IReadOnlyList<string> All { get; } = [
        BattleCommand, BattleCommandRight, BattlePartyHp, BattleTurnOrder, BattleHelp, BattleScan, BattleLimit,
        BattleSummon, BattleNumbers, BattleCursor, BattleResults,
        FieldMinimap, FieldPrompt,
        MsgWindow, MsgChoice, MsgMovieText,
        MenuMain, MenuHelpBar, MenuShop, MenuCustomize, MenuNameEntry, MenuSphereGrid, MenuWorldMap, MenuBackdrop,
        Title, IggyMenu, FmvSkipPrompt, EventSprites, Other,
        BattleInfo, BattleSimpleHelp, SystemAutosaveIcon,
        BlitzPlates, BlitzScore, BlitzNarration, BlitzChoices,
    ];

    /// <summary>The index of <paramref name="id"/> in <see cref="All"/>, or -1.</summary>
    public static int IndexOf(string id) {
        for (int i = 0; i < All.Count; i++) { if (string.Equals(All[i], id, StringComparison.Ordinal)) { return i; } }
        return -1;
    }

    /// <summary>Whether <paramref name="id"/> is one of <see cref="All"/>.</summary>
    public static bool IsKnown(string id) => All.Contains(id, StringComparer.Ordinal);

    // ---- API 1.4: the group facts as data (design 2.3). The layout code reads these too: no second table. ----

    /// <summary>What a placement for <paramref name="id"/> can do in this widerscreen build (API 1.4): a flags value
    ///     from <see cref="UiGroupCaps"/>. <see cref="UiGroupCaps.None"/> for a reserved id or an unknown one (nothing
    ///     moves), <see cref="UiGroupCaps.Offset"/> for the groups that take an offset only, <see cref="UiGroupCaps.All"/>
    ///     for every other placed group (the same groups <see cref="IWiderscreenLayout.IsPlaced"/> names). Build-wide:
    ///     it does not change with the picture. One picture rule sits on top: an offset for <see cref="FieldMinimap"/>
    ///     is drawn only while the UI is widened, elsewhere it is reported not applied (see
    ///     <see cref="IWiderscreenLayout.GetPlacement"/>). Pure, any thread. It lives in the loaded dll, so a consumer
    ///     checks <see cref="IWiderscreen.ApiMinor"/> &gt;= 4 before calling it.</summary>
    public static UiGroupCaps Capabilities(string id) => id switch {
        // Tk groups a hook marks: every quad of the group can be moved, rescaled or hidden
        BattleCommand or BattleCommandRight or BattlePartyHp or BattleTurnOrder or BattleHelp or BattleInfo
            or BattleSimpleHelp or BattleLimit or BattleScan or MsgWindow or MsgChoice or MenuMain => UiGroupCaps.All,
        // the FMV subtitle: its window draw (TODrawWindow / TODrawMessage at top level while a movie plays) reaches the
        // Tk record path (step 6c); the group is on while a movie plays
        MsgMovieText => UiGroupCaps.All,
        BlitzNarration or BlitzChoices => UiGroupCaps.All,
        // the minimap and the autosave icon move through the guide offset, the scissor and the Iggy rect: an offset
        // only, nothing to rescale or collapse; the blitz plates mix Tk names with event sprites (offset only), so
        // plates and score take offsets only and stay together
        FieldMinimap or SystemAutosaveIcon or BlitzPlates or BlitzScore => UiGroupCaps.Offset,
        // reserved ids. menu.backdrop is one: the full-screen fills always draw across the whole picture, outside every
        // group
        _ => UiGroupCaps.None,
    };

    /// <summary>The anchors widerscreen's own placement gives <paramref name="id"/> (API 1.4): the edge the ui.spread
    ///     setting moves it toward, horizontally and on a screen taller than 16:9. Centre means it stays in the 16:9
    ///     box. <see cref="FieldMinimap"/>'s anchor depends on the map (the game's own minimap corner: left or right)
    ///     and an unknown or reserved id's is centre/centre. A layout callback can re-anchor a group (see
    ///     <see cref="UiPlacement.Anchor"/>). Pure, any thread; check <see cref="IWiderscreen.ApiMinor"/> &gt;= 4
    ///     first.</summary>
    public static (Anchor X, VerticalAnchor Y) NaturalAnchor(string id) => id switch {
        BattleCommand or BattleCommandRight => (Anchor.Left, VerticalAnchor.Bottom),
        MsgMovieText => (Anchor.Centre, VerticalAnchor.Bottom),
        BattlePartyHp => (Anchor.Right, VerticalAnchor.Bottom),
        BattleTurnOrder => (Anchor.Right, VerticalAnchor.Top),
        BattleHelp => (Anchor.Left, VerticalAnchor.Top),
        BattleSimpleHelp => (Anchor.Centre, VerticalAnchor.Top),
        BattleInfo => (Anchor.Centre, VerticalAnchor.Top),
        SystemAutosaveIcon => (Anchor.Right, VerticalAnchor.Bottom),
        BlitzPlates => (Anchor.Right, VerticalAnchor.Top),
        BlitzScore => (Anchor.Right, VerticalAnchor.Bottom),
        BlitzNarration => (Anchor.Left, VerticalAnchor.Bottom),
        BlitzChoices => (Anchor.Left, VerticalAnchor.Top),
        _ => (Anchor.Centre, VerticalAnchor.Centre),
    };
}

/// <summary>What a placement for a UI group can do (<see cref="UiGroups.Capabilities"/>, API 1.4).</summary>
[Flags]
public enum UiGroupCaps {
    /// <summary>Nothing: a reserved id. Callbacks still see the group, but nothing moves for it.</summary>
    None = 0,
    /// <summary><see cref="UiPlacement.OffsetX"/> and <see cref="UiPlacement.OffsetY"/> are drawn.</summary>
    Offset = 1,
    /// <summary><see cref="UiPlacement.Scale"/> is drawn.</summary>
    Scale = 2,
    /// <summary><see cref="UiPlacement.Hidden"/> is drawn.</summary>
    Hide = 4,
    /// <summary>Everything a placement can ask.</summary>
    All = Offset | Scale | Hide,
}
