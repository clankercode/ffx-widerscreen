using System.Text.RegularExpressions;
using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 4 (design 2.3): the UI group facts are public data (<see cref="UiGroups.Capabilities"/>,
///     <see cref="UiGroups.NaturalAnchor"/>) and the layout code reads that data: there is no second table.</summary>
public class UiGroupFactsTests {
    private static string Repo() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return dir;
    }

    /// <summary>The reserved ids of API 1.4 (design 2.3, review L6): a callback sees them, nothing moves for them.</summary>
    public static readonly string[] Reserved = [
        UiGroups.BattleSummon, UiGroups.BattleNumbers, UiGroups.BattleCursor, UiGroups.BattleResults,
        UiGroups.FieldPrompt, UiGroups.MenuHelpBar, UiGroups.MenuShop, UiGroups.MenuCustomize, UiGroups.MenuNameEntry,
        UiGroups.MenuSphereGrid, UiGroups.MenuWorldMap, UiGroups.MenuBackdrop,
        UiGroups.Title, UiGroups.IggyMenu, UiGroups.FmvSkipPrompt, UiGroups.EventSprites, UiGroups.Other,
    ];

    /// <summary>The groups that take an offset only.</summary>
    public static readonly string[] OffsetOnly = [
        UiGroups.FieldMinimap, UiGroups.SystemAutosaveIcon, UiGroups.BlitzPlates, UiGroups.BlitzScore,
    ];

    private static string[] EverythingElse() =>
        UiGroups.All.Where(id => UiGroups.Capabilities(id) == (UiGroupCaps.Offset | UiGroupCaps.Scale | UiGroupCaps.Hide)).ToArray();

    [Fact]
    public void every_id_is_reserved_offset_only_or_placed_whole() {
        string[] rest = EverythingElse();
        string[] all = [.. Reserved, .. OffsetOnly, .. rest];
        Assert.Equal(UiGroups.All.Count, all.Length);                                // each id in one set, once
        Assert.Equal(UiGroups.All.Order(StringComparer.Ordinal), all.Order(StringComparer.Ordinal));
        Assert.Equal(17, Reserved.Length);
        Assert.Equal(4, OffsetOnly.Length);
        Assert.Equal(36 - 17 - 4, rest.Length);
    }

    [Fact]
    public void every_id_has_the_capabilities_the_layout_code_places_it_with() {
        foreach (string id in UiGroups.All) {
            UiGroupCaps want = Reserved.Contains(id) ? UiGroupCaps.None : OffsetOnly.Contains(id) ? UiGroupCaps.Offset : (UiGroupCaps.Offset | UiGroupCaps.Scale | UiGroupCaps.Hide);
            Assert.Equal(want, UiGroups.Capabilities(id));
            Assert.Equal(want != UiGroupCaps.None, UiGroupSupport.IsPlaced(id));     // IsPlaced is "capabilities != None"
        }
    }

    [Fact]
    public void an_unknown_id_has_no_capabilities_and_centre_anchors() {
        Assert.Equal(UiGroupCaps.None, UiGroups.Capabilities("no.such.group"));
        Assert.Equal(UiGroupCaps.None, UiGroups.Capabilities(null!));
        Assert.Equal(UiGroupCaps.None, UiGroups.Capabilities(""));
        Assert.Equal((Anchor.Centre, VerticalAnchor.Centre), UiGroups.NaturalAnchor("no.such.group"));
        Assert.False(UiGroupSupport.IsPlaced("no.such.group"));
    }

    [Fact]
    public void the_natural_anchors_are_the_default_placements() {
        // No callback, a wide and tall target with room on every side: widerscreen's default for each group carries
        // the public natural anchor, so a spread of 1 moves it exactly toward that edge
        var layout = new ScreenLayout {
            Render = new SizeI(2560, 1440), Box16x9 = new RectI(320, 180, 1920, 1080), UiRegion = new RectI(0, 0, 2560, 1440),
        };
        AnchorPlacer.Result r = AnchorPlacer.Compute(layout, new LayoutPipeline(), false, true, true, 1f, 320f, 180f, 1f, 0, false);
        foreach (string id in UiGroups.All.Where(id => id != UiGroups.FieldMinimap)) {
            (Anchor x, VerticalAnchor y) = UiGroups.NaturalAnchor(id);
            UiPlacement p = r.Placement(id);
            Assert.Equal((x, y), (p.Anchor, p.VerticalAnchor));
            GroupShift s = r.Shift(id);
            Assert.Equal(UiAnchors.Sign(x) * 320f, s.Dx);
            Assert.Equal(UiAnchors.Sign(y) * 180f, s.Dy);
        }
        // the stated ones (census section 4; battle.help left since API 1.2)
        Assert.Equal((Anchor.Left, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.BattleCommand));
        Assert.Equal((Anchor.Right, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.BattlePartyHp));
        Assert.Equal((Anchor.Right, VerticalAnchor.Top), UiGroups.NaturalAnchor(UiGroups.BattleTurnOrder));
        Assert.Equal((Anchor.Left, VerticalAnchor.Top), UiGroups.NaturalAnchor(UiGroups.BattleHelp));
        Assert.Equal((Anchor.Centre, VerticalAnchor.Bottom), UiGroups.NaturalAnchor(UiGroups.MsgMovieText));
    }

    [Fact]
    public void the_minimap_anchor_comes_from_the_map_not_from_the_static_table() {
        Assert.Equal((Anchor.Centre, VerticalAnchor.Centre), UiGroups.NaturalAnchor(UiGroups.FieldMinimap));
        var layout = new ScreenLayout {
            Render = new SizeI(2560, 1080), Box16x9 = new RectI(320, 0, 1920, 1080), UiRegion = new RectI(0, 0, 2560, 1080),
        };
        UiPlacement p = AnchorPlacer.Compute(layout, new LayoutPipeline(), false, true, true, 1f, 320f, 0f, 1f, 2, false)
            .Placement(UiGroups.FieldMinimap);
        Assert.Equal((Anchor.Left, VerticalAnchor.Bottom), (p.Anchor, p.VerticalAnchor));    // type 2: the left corner
    }

    [Fact]
    public void the_flags_are_the_three_things_a_placement_can_ask() {
        Assert.DoesNotContain("All", Enum.GetNames<UiGroupCaps>());
        Assert.Equal(0, (int)UiGroupCaps.None);
        Assert.Equal(1, (int)UiGroupCaps.Offset);
        Assert.Equal(2, (int)UiGroupCaps.Scale);
        Assert.Equal(4, (int)UiGroupCaps.Hide);
    }

    [Fact]
    public void the_layout_code_keeps_no_table_of_its_own() {
        // the tables moved to the API (design 2.3: "internal code calls the public ones"); a copy would drift
        string anchoring = File.ReadAllText(Path.Combine(Repo(), "src", "Xertrov.Widerscreen", "Anchoring.Pure.cs"));
        Assert.DoesNotContain("UiGroupSupport.Caps", anchoring);
        Assert.DoesNotContain("UiAnchors.Natural(", anchoring);
        Assert.DoesNotContain("enum Caps", anchoring);
        Assert.Matches(new Regex(@"UiGroups\.Capabilities\("), anchoring);
        Assert.Matches(new Regex(@"UiGroups\.NaturalAnchor\("), anchoring);
        // and nothing else in the mod lists group ids with their caps
        foreach (string file in Directory.GetFiles(Path.Combine(Repo(), "src", "Xertrov.Widerscreen"), "*.cs")) {
            if (file.EndsWith("UiGroups.Pure.cs", StringComparison.Ordinal)) { continue; }
            Assert.DoesNotContain("=> Caps.All", File.ReadAllText(file));
        }
    }
}
