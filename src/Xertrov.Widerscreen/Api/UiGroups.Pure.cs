// Stable UI group ids (census section 4, research/ffx/2026-12-02-widerscreen-census.md in ff33). The layout layer
// that places these groups comes in a later step; the ids are public from v1.0 so consumers can key on them now.
// An id is permanent once released. New groups may be added in later minor versions; none is ever renamed.

namespace Xertrov.Widerscreen.Api;

/// <summary>The UI element groups widerscreen knows, by stable string id.</summary>
public static class UiGroups {
    // battle HUD
    /// <summary>Command window and its sub-lists (Skill, Magic, Item, Summon, Weapon change, gil input). Natural anchor: left.</summary>
    public const string BattleCommand = "battle.command";
    /// <summary>The right page of the command list; stays attached to <see cref="BattleCommand"/>. Natural anchor: left.</summary>
    public const string BattleCommandRight = "battle.command_right";
    /// <summary>Party HP/MP/limit list, bottom right. Natural anchor: right.</summary>
    public const string BattlePartyHp = "battle.party_hp";
    /// <summary>CTB turn-order list, top right. Natural anchor: right.</summary>
    public const string BattleTurnOrder = "battle.turn_order";
    /// <summary>Help/info bar, top centre. Natural anchor: centre.</summary>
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
    /// <summary>Subtitles over movies. Natural anchor: centre.</summary>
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
    /// <summary>Full-screen fills: menu and message dimmers, menu backgrounds, dream overlays.</summary>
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

    /// <summary>Every group id, in census order.</summary>
    public static IReadOnlyList<string> All { get; } = [
        BattleCommand, BattleCommandRight, BattlePartyHp, BattleTurnOrder, BattleHelp, BattleScan, BattleLimit,
        BattleSummon, BattleNumbers, BattleCursor, BattleResults,
        FieldMinimap, FieldPrompt,
        MsgWindow, MsgChoice, MsgMovieText,
        MenuMain, MenuHelpBar, MenuShop, MenuCustomize, MenuNameEntry, MenuSphereGrid, MenuWorldMap, MenuBackdrop,
        Title, IggyMenu, FmvSkipPrompt, EventSprites, Other,
    ];

    /// <summary>Whether <paramref name="id"/> is one of <see cref="All"/>.</summary>
    public static bool IsKnown(string id) => All.Contains(id, StringComparer.Ordinal);
}
