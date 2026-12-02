using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 12 (design 5.2): the sample is a model consumer. It sees the public API only, and it
///     publishes without a second copy of Widerscreen's assembly (Fahrenheit shares one mod's assembly with every
///     mod that references it).</summary>
public class SampleSourceTests {
    private const string SAMPLE = "xertrov.widerscreen-sample";
    private const string MOD = "xertrov.widerscreen";
    private const string PROJECT = "Xertrov.Widerscreen.Sample";
    private const string MODULE_TYPE = "Xertrov.Widerscreen.Sample.SampleModule";

    private static string Repo() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return dir;
    }

    private static string SampleDir => Path.Combine(Repo(), "samples", PROJECT);

    [Fact]
    public void the_sample_project_is_the_designed_one() {
        string csproj = File.ReadAllText(Path.Combine(SampleDir, PROJECT + ".csproj"));
        Assert.StartsWith("""<Project Sdk="Fahrenheit.Sdk/1.0.0-alpha12">""", csproj);
        Assert.Contains($"<AssemblyName>{SAMPLE}</AssemblyName>", csproj);
        Assert.Contains("<Private>false</Private>", csproj);
        Assert.Contains("<ExcludeAssets>runtime;native</ExcludeAssets>", csproj);
        Assert.Contains("ProjectReference Include=\"../../src/Xertrov.Widerscreen/Xertrov.Widerscreen.csproj\"", csproj);
        Assert.Contains("<wsismod>true</wsismod>", csproj.ToLowerInvariant());     // the SDK publishes it next to the mod
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        Assert.Contains("[FhLoad(FhGameId.FFX)]", module);
        Assert.Contains($"public sealed class SampleModule : FhModule", module);
        Assert.Contains($"namespace {PROJECT};", module);
        Assert.Contains($"samples/{PROJECT}/{PROJECT}.csproj", File.ReadAllText(Path.Combine(Repo(), "Xertrov.Widerscreen.slnx")));
    }

    [Fact]
    public void the_sample_uses_the_public_api_only() {
        // no internal type, no reflection into Widerscreen, and no friend access in the mod
        string[] sources = Directory.GetFiles(SampleDir, "*.cs");
        Assert.NotEmpty(sources);
        Assert.Contains(sources, f => File.ReadAllText(f).Contains("using Xertrov.Widerscreen.Api;", StringComparison.Ordinal));
        foreach (string file in sources) {
            string src = File.ReadAllText(file);
            string rel = Path.GetRelativePath(Repo(), file);
            Assert.DoesNotContain("using Xertrov.Widerscreen;", src);                         // the module's namespace: only Api is imported
            foreach (Match m in Regex.Matches(src, @"Xertrov\.Widerscreen\.([A-Za-z_]+)")) {
                string first = m.Groups[1].Value;
                Assert.True(first is "Api" or "Sample" or "WiderscreenModule", $"{rel}: Xertrov.Widerscreen.{first} is not public API");
            }
            foreach (string banned in new[] { "System.Reflection", "BindingFlags", "GetField(", "GetMethod(", "GetModule(", "Marshal.", "unsafe " }) {
                Assert.False(src.Contains(banned, StringComparison.Ordinal), $"{rel}: {banned} (a consumer stays on the API)");
            }
        }
        foreach (string file in Directory.GetFiles(Path.Combine(Repo(), "src", "Xertrov.Widerscreen"), "*.cs", SearchOption.AllDirectories)) {
            Assert.DoesNotContain("InternalsVisibleTo", File.ReadAllText(file));
        }
    }

    [Fact]
    public void the_sample_logs_one_line_when_widerscreen_is_absent() {
        // and carries no ff33 achievement block: a public example, not an automated-play mod
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        Assert.Contains("\"widerscreen absent: it is not loaded", module);
        Assert.DoesNotContain("SteamUserStats", module);
    }

    [Fact]
    public void every_sample_setting_has_lang_text() {
        // Fahrenheit shows a setting by "{id}.name" and "{id}.desc" from lang/<module type>/en-US.json
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        string[] ids = Regex.Matches(module, @"FhSetting(?:Toggle|Number<int>) \w+ = new\(""([a-z_.]+)""").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(5, ids.Length);
        using JsonDocument lang = JsonDocument.Parse(File.ReadAllText(Path.Combine(SampleDir, "lang", MODULE_TYPE, "en-US.json")));
        var keys = lang.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Contains("name", keys);
        Assert.Contains("desc", keys);
        foreach (string id in ids) {
            Assert.Contains($"{id}.name", keys);
            Assert.Contains($"{id}.desc", keys);
        }
    }

    [Fact]
    public void the_sample_publishes_without_a_copy_of_widerscreen() {
        string mods = Path.Combine(Repo(), "artifacts", "deploy", "rel", "mods");
        if (!Directory.Exists(mods)) { return; }                                   // no Release build here; CI asserts it too
        string dir = Path.Combine(mods, SAMPLE);
        Assert.True(Directory.Exists(dir), "build -c Release first: the sample publishes next to the mod");
        foreach (string f in new[] { SAMPLE + ".dll", SAMPLE + ".manifest.json", SAMPLE + ".deps.json", $"lang/{MODULE_TYPE}/en-US.json" }) {
            Assert.True(File.Exists(Path.Combine(dir, f)), $"{f} is missing from the sample's publish folder");
        }
        Assert.Empty(Directory.GetFiles(dir, MOD + ".*"));                        // compile-only: never a second copy
        string deps = File.ReadAllText(Path.Combine(dir, SAMPLE + ".deps.json"));
        Assert.Contains(SAMPLE + ".dll", deps);
        Assert.DoesNotContain(MOD + ".dll", deps);                                // not a runtime dependency either
        Assert.DoesNotContain(MOD + "/", deps);
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, SAMPLE + ".manifest.json")));
        Assert.Equal(SAMPLE, manifest.RootElement.GetProperty("Id").GetString());
        Assert.Equal(0, manifest.RootElement.GetProperty("Dependencies").GetArrayLength());
    }

    [Fact]
    public void ci_and_release_treat_the_sample_as_a_separate_mod() {
        string ci = File.ReadAllText(Path.Combine(Repo(), ".github", "workflows", "ci.yml"));
        Assert.Contains($"test ! -e artifacts/deploy/rel/mods/{SAMPLE}/{MOD}.dll", ci);
        Assert.Contains("scripts/package-sample.sh 0.0.0-ci", ci);               // the release path, on every push
        string release = File.ReadAllText(Path.Combine(Repo(), ".github", "workflows", "release.yml"));
        Assert.Contains("scripts/package-sample.sh \"$VERSION\"", release);      // its own zip, next to the mod's
        string package = File.ReadAllText(Path.Combine(Repo(), "scripts", "package.sh"));
        Assert.DoesNotContain(SAMPLE, package);                                   // the mod's zip stays the mod's
    }
}
