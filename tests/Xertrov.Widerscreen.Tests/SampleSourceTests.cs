using System.Text;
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
    public void the_sample_syncs_its_patch_in_game_updates_even_without_the_quad_hook() {
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        Assert.Contains("PreUpdate.subscribe(_ => update_patch_demo(ws))", module);
        Assert.Contains("_patch?.Dispose();", module[module.IndexOf("void update_patch_demo", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void the_sample_project_is_the_designed_one() {
        string csproj = File.ReadAllText(Path.Combine(SampleDir, PROJECT + ".csproj"));
        Assert.StartsWith("""<Project Sdk="Fahrenheit.Sdk/1.1.0">""", csproj);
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
    public void the_sample_takes_its_settings_in_its_constructor() {
        // Fahrenheit (src/core/settings.cs): a settings provider "may only be instantiated in a module
        // constructor"; one made in init throws, and the module's settings would never load
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        Assert.Contains("public SampleModule() { _settings = new SampleSettings(); }", module);
        string init = module[module.IndexOf("public override bool init(", StringComparison.Ordinal)..];
        Assert.DoesNotContain("new SampleSettings(", init);
        Assert.Contains("Fahrenheit 1.1.0", File.ReadAllText(Path.Combine(Repo(), "samples", "README.md")));
    }

    [Fact]
    public void the_entry_points_that_run_without_widerscreen_name_none_of_its_types() {
        // The reference to Widerscreen is compile-only. When xertrov.widerscreen.dll is missing, the runtime fails
        // to compile a method that uses one of its types: an `is` or a cast, a field it reads (a null check too), a
        // method it calls through its signature, `new` of a class or generic of the mod, two locals of its types,
        // whatever branch the code would take (.NET 10, checked 2026-12-02 with a compile-only reference whose dll
        // was left out). The sample's dll is x86, so this x64 host cannot compile it: this reads the source of the
        // methods that run without Widerscreen instead, and is stricter than the runtime (any type of the mod
        // mentioned fails it). They may read a plain field and call one of the sample's methods, never inlined,
        // whose signature names no Widerscreen type. Nothing else.
        string module = File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs"));
        Assert.DoesNotContain("\"\"\"", module);                                   // raw strings: blank_literals does not read them
        string code = blank_literals(module);
        HashSet<string> mod_types = mod_type_names();
        foreach (string entry in new[] { "public SampleModule()", "bool init(", "void render_imgui()" }) {
            string body = body_of(code, entry);
            Assert.False(names_one(body, mod_types), $"{entry}: names a Widerscreen type");
            foreach (string callee in callees(body)) {
                Match declaration = declaration_of(code, METHOD_DECLARATION, callee);
                Assert.True(declaration.Success, $"{entry}: calls {callee}, which the sample does not declare here");
                Assert.False(names_one(declaration.Groups["type"].Value + " " + declaration.Groups["rest"].Value, mod_types),
                             $"{entry}: calls {callee}, whose signature names a Widerscreen type");
                Assert.True(code[..(declaration.Index)].TrimEnd().EndsWith("[MethodImpl(MethodImplOptions.NoInlining)]"),
                            $"{entry}: {callee} must be marked NoInlining, so the runtime compiles it only when it is called");
            }
            foreach (string field in Regex.Matches(body, @"\b(_\w+)\b").Select(m => m.Groups[1].Value).Distinct()) {
                Assert.False(names_one(declaration_of(code, FIELD_DECLARATION, field).Groups["type"].Value, mod_types),
                             $"{entry}: reads {field}, whose type is a Widerscreen type");
            }
        }
        // control: the same reading sees the typed code, which runs with Widerscreen loaded only, and the checks
        // above have something to check
        Assert.Equal(["start"], callees(body_of(code, "bool init(")));
        Assert.Equal(["draw_overlay"], callees(body_of(code, "void render_imgui(")));
        Assert.True(names_one("IWiderscreen? x = null;", mod_types));
        Assert.Contains("IWiderscreen", body_of(code, "void start()"));
        Match typed = declaration_of(code, METHOD_DECLARATION, "find_widerscreen");
        Assert.Equal("IWiderscreen? ) =>", typed.Groups["type"].Value + " " + typed.Groups["rest"].Value);
        Assert.Equal("IWiderscreen?", declaration_of(code, FIELD_DECLARATION, "_ws").Groups["type"].Value);
    }

    private const string MODIFIERS =
        @"(?:(?:public|private|internal|protected|static|override|virtual|sealed|async|readonly|volatile|const|new)\s+)+";
    private const string TYPE = @"(?<type>[\w?<>,\[\]\. ]+?)";
    private const string METHOD_DECLARATION = @"^\s*" + MODIFIERS + TYPE + @"\s+{name}\s*\((?<rest>[^\n]*)";
    private const string FIELD_DECLARATION = @"^\s*" + MODIFIERS + TYPE + @"\s+{name}\s*[;=]";

    /// <summary>Every type the mod declares, by name (its own files, any namespace): the sample's entry points may
    ///     name none of them.</summary>
    private static HashSet<string> mod_type_names() {
        var names = new HashSet<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(Repo(), "src", "Xertrov.Widerscreen"), "*.cs", SearchOption.AllDirectories)) {
            foreach (Match m in Regex.Matches(blank_literals(File.ReadAllText(file)),
                                              @"\b(?:class|struct|interface|enum|record|delegate)\s+([A-Z]\w*)")) {
                names.Add(m.Groups[1].Value);
            }
        }
        foreach (string known in new[] { "IWiderscreen", "ApiVersion", "UiPlacement", "PatchRequest", "WiderscreenModule" }) {
            Assert.Contains(known, names);
        }
        return names;
    }

    private static bool names_one(string code, HashSet<string> names) =>
        names.Any(n => Regex.IsMatch(code, @"\b" + Regex.Escape(n) + @"\b"));

    /// <summary>The body of the method or constructor whose declaration text starts with <paramref name="declaration"/>
    ///     (braces counted in code only).</summary>
    private static string body_of(string code, string declaration) {
        int at = code.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{declaration} is not in the sample");
        int close = code.IndexOf('{', at), depth = 0;
        do {
            if (code[close] == '{') { depth++; } else if (code[close] == '}') { depth--; }
            close++;
        } while (close < code.Length && depth > 0);
        return code[code.IndexOf('{', at)..close];
    }

    /// <summary>The sample's own methods a body calls: a name before a parenthesis, not behind a dot and not a
    ///     keyword.</summary>
    private static IEnumerable<string> callees(string body) =>
        Regex.Matches(body, @"(?<![\.\w])([a-z_]\w*)\s*\(").Select(m => m.Groups[1].Value)
            .Where(n => n is not ("if" or "while" or "for" or "foreach" or "switch" or "using" or "catch" or "lock"
                                 or "nameof" or "typeof" or "sizeof" or "default" or "new" or "when" or "fixed"))
            .Distinct();

    /// <summary>The line where the sample declares a method or a field (empty when it does not: `_logger` is
    ///     Fahrenheit's).</summary>
    private static Match declaration_of(string code, string pattern, string name) =>
        Regex.Match(code, pattern.Replace("{name}", Regex.Escape(name)), RegexOptions.Multiline);

    /// <summary>The source with every comment and string literal replaced by spaces (same length, so lines and
    ///     offsets still fit), except the holes of an interpolated string, which are code.</summary>
    private static string blank_literals(string src) {
        var code = new StringBuilder(src.Length);
        var holes = new Stack<int>();              // the brace depth at which each open hole of an interpolated string began
        bool in_string = false, verbatim = false, interp = false;
        int depth = 0, i = 0;
        while (i < src.Length) {
            char c = src[i];
            char n = i + 1 < src.Length ? src[i + 1] : '\0';
            if (in_string) {
                if (interp && c == '{' && n != '{') { holes.Push(depth); in_string = false; code.Append(' '); i++; continue; }
                code.Append(c == '\n' ? '\n' : ' ');
                i++;
                if (c == '"' && !(verbatim && n == '"')) { in_string = false; }
                else if ((c == '\\' && !verbatim) || (verbatim && c == '"' && n == '"')) { code.Append(' '); i++; }
                continue;
            }
            if (c == '/' && n == '/') {
                while (i < src.Length && src[i] != '\n') { code.Append(' '); i++; }
                continue;
            }
            if (c == '/' && n == '*') {
                for (code.Append("  "), i += 2; i < src.Length && !(src[i] == '*' && i + 1 < src.Length && src[i + 1] == '/'); i++) {
                    code.Append(src[i] == '\n' ? '\n' : ' ');
                }
                if (i < src.Length) { code.Append("  "); i += 2; }
                continue;
            }
            if (c is '@' or '$') {
                int j = i;
                while (j < src.Length && (src[j] == '@' || src[j] == '$')) { j++; }
                if (j < src.Length && src[j] == '"') {                   // @"...", $"...", $@"...", @$"..."
                    verbatim = src[i..j].Contains('@'); interp = src[i..j].Contains('$'); in_string = true;
                    while (i <= j) { code.Append(' '); i++; }
                    continue;
                }
            }
            if (c == '"') { in_string = true; verbatim = interp = false; code.Append(' '); i++; continue; }
            if (c == '\'') {                                             // a character literal: skip to its closing quote
                int j = i + 2;
                if (j < src.Length && src[j - 1] == '\\' && Uri.IsHexDigit(src[j])) { while (j < src.Length && Uri.IsHexDigit(src[j])) j++; }
                while (j < src.Length && src[j] != '\'') { j++; }
                while (i <= j && i < src.Length) { code.Append(' '); i++; }
                continue;
            }
            if (c == '{') { depth++; }
            else if (c == '}' && holes.Count > 0 && holes.Peek() == depth) { holes.Pop(); in_string = true; code.Append(' '); i++; continue; }
            else if (c == '}') { depth--; }
            code.Append(c);
            i++;
        }
        return code.ToString();
    }

    /// <summary>The setting ids the sample declares (FhSetting* fields: new("id", ...)), read from its source.</summary>
    private static string[] SettingIds() =>
        Regex.Matches(File.ReadAllText(Path.Combine(SampleDir, "SampleModule.cs")), @"FhSetting(?:Toggle|Number) \w+ = new\(""([a-z_.]+)""")
            .Select(m => m.Groups[1].Value).ToArray();

    [Fact]
    public void every_sample_setting_has_lang_text() {
        // Fahrenheit shows a setting by "settings.{id}.name" and ".desc" from lang/<module type>/en-US.json
        string[] ids = SettingIds();
        Assert.Equal(5, ids.Length);
        using JsonDocument lang = JsonDocument.Parse(File.ReadAllText(Path.Combine(SampleDir, "lang", MODULE_TYPE, "en-US.json")));
        var keys = lang.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Contains("settings.name", keys);
        Assert.Contains("settings.desc", keys);
        foreach (string id in ids) {
            Assert.Contains($"settings.{id}.name", keys);
            Assert.Contains($"settings.{id}.desc", keys);
        }
    }

    [Fact]
    public void every_sample_setting_has_a_tier() {
        // settings.tiers.json (the format the mod's own file uses, for the ff33 web settings UI): every setting
        // tagged, and the two that hook a hot draw function or write a byte are dev
        string[] ids = SettingIds();
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(SampleDir, "settings.tiers.json")));
        JsonElement root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("standard", root.GetProperty("default").GetString());
        JsonElement tiers = root.GetProperty("tiers");
        Assert.Equal(ids.Select(id => MODULE_TYPE + ".settings." + id).Order(), tiers.EnumerateObject().Select(p => p.Name).Order());
        foreach (string id in ids) {
            Assert.Contains(tiers.GetProperty(MODULE_TYPE + ".settings." + id).GetString(), new[] { "standard", "advanced", "dev" });
        }
        Assert.Equal("dev", tiers.GetProperty(MODULE_TYPE + ".settings.sample.quad_counter").GetString());
        Assert.Equal("dev", tiers.GetProperty(MODULE_TYPE + ".settings.sample.patch_demo").GetString());
        Assert.Contains("<None Include=\"settings.tiers.json\" CopyToOutputDirectory=\"PreserveNewest\" CopyToPublishDirectory=\"PreserveNewest\" />",
                        File.ReadAllText(Path.Combine(SampleDir, PROJECT + ".csproj")));
    }

    [Fact]
    public void the_sample_publishes_without_a_copy_of_widerscreen() {
        string mods = Path.Combine(Repo(), "artifacts", "deploy", "rel", "mods");
        if (!Directory.Exists(mods)) { return; }                                   // no Release build here; CI asserts it too
        string dir = Path.Combine(mods, SAMPLE);
        Assert.True(Directory.Exists(dir), "build -c Release first: the sample publishes next to the mod");
        foreach (string f in new[] { SAMPLE + ".dll", SAMPLE + ".manifest.json", SAMPLE + ".deps.json", "settings.tiers.json", $"lang/{MODULE_TYPE}/en-US.json" }) {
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
        Assert.Contains("\"settings.tiers.json\"", File.ReadAllText(Path.Combine(Repo(), "scripts", "package-sample.sh")));
    }
}
