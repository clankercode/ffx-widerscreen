using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

/// <summary>settings.tiers.json (ff33-chief's format, 2026-12-02): every key is a setting the module registers (its
///     full id: module type name + ".settings." + setting id) and every value is standard, advanced or dev.</summary>
public class SettingsTiersTests {
    private const string MODULE = "Xertrov.Widerscreen.WiderscreenModule.settings.";

    private static string Src(params string[] parts) {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        Assert.NotNull(dir);
        return Path.Combine([dir!, "src", "Xertrov.Widerscreen", .. parts]);
    }

    /// <summary>The setting ids declared in the module (FhSetting* fields: new("id", ...)), read from the source.</summary>
    private static HashSet<string> Declared() {
        string code = File.ReadAllText(Src("WiderscreenModule.cs"));
        var ids = Regex.Matches(code, @"FhSetting\w*(?:<\w+>)?\s+\w+\s*=\s*new\(""([^""]+)""")
                       .Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(ids.Count >= 20, $"found only {ids.Count} settings");
        return ids;
    }

    [Fact]
    public void every_key_is_a_real_setting_and_every_value_a_tier() {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Src("settings.tiers.json")));
        JsonElement root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        string[] tiers = ["standard", "advanced", "dev"];
        Assert.Contains(root.GetProperty("default").GetString(), tiers);
        HashSet<string> declared = Declared();
        foreach (JsonProperty p in root.GetProperty("tiers").EnumerateObject()) {
            Assert.StartsWith(MODULE, p.Name);
            Assert.Contains(p.Name[MODULE.Length..], declared);
            Assert.Contains(p.Value.GetString(), tiers);
        }
    }

    [Fact]
    public void every_setting_is_tagged() {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Src("settings.tiers.json")));
        var tagged = doc.RootElement.GetProperty("tiers").EnumerateObject().Select(p => p.Name[MODULE.Length..]).ToHashSet();
        Assert.Empty(Declared().Except(tagged));
    }

    /// <summary>Fahrenheit 1.1.0 shows a setting by its full id + ".name" / ".desc", and an enum choice's value by
    ///     id + ".values." + member + ".name"; without the text the F7 menu shows the raw id.</summary>
    [Fact]
    public void every_setting_and_choice_has_menu_text() {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Src("lang", "Xertrov.Widerscreen.WiderscreenModule", "en-US.json")));
        var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        var expected = new HashSet<string> { "settings.name", "settings.desc" };
        foreach (string id in Declared()) { expected.Add($"settings.{id}.name"); expected.Add($"settings.{id}.desc"); }
        foreach ((string id, string[] members) in new[] {
            ("mode", Enum.GetNames<WiderscreenMode>()), ("render.aspect", Enum.GetNames<AspectSetting>()),
            ("ui.anchor", Enum.GetNames<UiAnchorMode>()), ("log.mode", Enum.GetNames<LogMode>()) }) {
            foreach (string m in members) { expected.Add($"settings.{id}.values.{m}.name"); expected.Add($"settings.{id}.values.{m}.desc"); }
        }
        Assert.Equal(expected.Order(), keys.Order());
    }

    [Fact]
    public void tiers_follow_the_agreed_split() {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Src("settings.tiers.json")));
        JsonElement t = doc.RootElement.GetProperty("tiers");
        string tier(string id) => t.GetProperty(MODULE + id).GetString()!;
        Assert.Equal("standard", tier("ui.spread.auto"));
        Assert.Equal("standard", tier("fix.ui"));
        Assert.Equal("advanced", tier("ui.spread"));
        Assert.Equal("advanced", tier("ui.spread.21x9"));
        Assert.Equal("advanced", tier("readout.imgui"));
        Assert.Equal("dev", tier("fills.menubg.rotate"));
        Assert.Equal("dev", tier("dev.hook_timing"));
    }
}
