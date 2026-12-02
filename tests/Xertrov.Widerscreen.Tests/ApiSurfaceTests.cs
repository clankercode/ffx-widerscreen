using System.Text.RegularExpressions;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

/// <summary>What the mod assembly exposes (design section 3.1, L3). The snapshot test reflects over the *.Pure.cs
///     files the test assembly compiles; this one scans the sources it does not compile (the game-side files) for a
///     public type outside <c>Xertrov.Widerscreen.Api</c>. The module class is the one allowed: consumers name it in
///     <c>FhModuleHandle&lt;WiderscreenModule&gt;</c>.</summary>
public class ApiSurfaceTests {
    private static string SrcDir() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return Path.Combine(dir, "src", "Xertrov.Widerscreen");
    }

    private static readonly Regex RePublicType = new(
        @"^\s*public\s+(?:(?:sealed|abstract|static|unsafe|partial|readonly|ref)\s+)*(class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+(\w+)",
        RegexOptions.Multiline | RegexOptions.Compiled);

    [Fact]
    public void the_game_side_declares_no_public_type_but_the_module() {
        var offenders = new List<string>();
        foreach (string file in Directory.GetFiles(SrcDir(), "*.cs")) {
            string rel = Path.GetRelativePath(SrcDir(), file);
            if (rel.StartsWith("Api" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) { continue; }
            foreach (Match m in RePublicType.Matches(StripComments(File.ReadAllText(file)))) {
                if (m.Groups[2].Value == "WiderscreenModule") { continue; }
                offenders.Add($"{rel}: public {m.Groups[1].Value} {m.Groups[2].Value}");
            }
        }
        Assert.True(offenders.Count == 0,
            "public types outside Xertrov.Widerscreen.Api (make them internal; the module is the only exception):\n" +
            string.Join('\n', offenders));
    }

    [Fact]
    public void the_display_mode_types_are_internal() {
        // design section 3.3: DisplayModeAction, DisplayModePlan and DisplayModePolicy were public outside the Api
        // namespace; nothing references them and the tests compile the Pure files, so no InternalsVisibleTo is needed
        string pure = StripComments(File.ReadAllText(Path.Combine(SrcDir(), "WindowResize.Pure.cs")));
        Assert.DoesNotContain("public enum DisplayModeAction", pure);
        Assert.DoesNotContain("public record struct DisplayModePlan", pure);
        Assert.DoesNotContain("public static class DisplayModePolicy", pure);
        Assert.Contains("internal enum DisplayModeAction", pure);
        Assert.Contains("internal readonly record struct DisplayModePlan", pure);
        Assert.Contains("internal static class DisplayModePolicy", pure);
    }

    [Fact]
    public void the_mod_grants_no_internals_visible_to() {
        // the public API is the only contract: nothing outside the assembly sees internals
        foreach (string file in Directory.GetFiles(SrcDir(), "*.cs", SearchOption.AllDirectories)) {
            Assert.DoesNotContain("InternalsVisibleTo", File.ReadAllText(file));
        }
    }

    private static string StripComments(string src) =>
        Regex.Replace(src, @"//[^\n]*", "");
}
