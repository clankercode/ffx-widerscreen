using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 11 (design 5.1): every code snippet in docs/api.md is a region of the sample's source, so
///     the solution builds every line the document shows.</summary>
public class ApiDocsSnippetTests {
    private const string CSHARP = "```csharp", XML = "```xml";

    private static string Repo() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return dir;
    }

    private static string[] DocLines() => File.ReadAllLines(Path.Combine(Repo(), "docs", "api.md"));

    private static string[] SampleFiles() =>
        Directory.GetFiles(Path.Combine(Repo(), "samples", "Xertrov.Widerscreen.Sample")).Where(f => f.EndsWith(".cs") || f.EndsWith(".csproj")).ToArray();

    /// <summary>The block's lines, each without trailing spaces and without the indentation the sample gives the
    ///     whole block (the document shows every snippet at the left margin).</summary>
    private static string Join(IEnumerable<string> lines) {
        string[] all = lines.Select(l => l.TrimEnd()).ToArray();
        int indent = all.Where(l => l.Length > 0).Select(l => l.Length - l.TrimStart(' ').Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', all.Select(l => l.Length == 0 ? l : l[indent..]));
    }

    /// <summary>The document's snippets: a <c>```csharp</c> or <c>```xml</c> block whose first line is its marker
    ///     (<c>// docs:id</c>, or <c>&lt;!-- docs:id --&gt;</c>), and the lines up to the closing fence.</summary>
    private static Dictionary<string, string> Snippets() {
        string[] doc = DocLines();
        var snippets = new Dictionary<string, string>();
        int blocks = 0;
        for (int i = 0; i < doc.Length; i++) {
            if (doc[i].TrimEnd() != CSHARP && doc[i].TrimEnd() != XML) { continue; }
            blocks++;
            Assert.True(i + 1 < doc.Length, $"api.md line {i + 1}: an empty code block");
            Match id = Regex.Match(doc[i + 1], @"^(?://|<!--)\s*docs:([a-z0-9-]+)\s*(?:-->)?\s*$");
            Assert.True(id.Success, $"api.md line {i + 2}: a C# or XML block starts with a `// docs:<id>` marker (the id of a " +
                                    $"region in the sample); use ```text for a block that is not one");
            var lines = new List<string>();
            int j = i + 2;
            for (; j < doc.Length && doc[j].TrimEnd() != "```"; j++) { lines.Add(doc[j]); }
            Assert.True(j < doc.Length, $"api.md line {i + 1}: the block of {id.Groups[1].Value} is not closed");
            Assert.True(snippets.TryAdd(id.Groups[1].Value, Join(lines)), $"api.md: the snippet {id.Groups[1].Value} appears twice");
            i = j;
        }
        Assert.True(blocks > 0, "api.md shows no code");
        return snippets;
    }

    /// <summary>The sample's regions: the lines between <c>// docs:id begin</c> and <c>// docs:id end</c>.</summary>
    private static Dictionary<string, string> Regions() {
        var regions = new Dictionary<string, string>();
        foreach (string file in SampleFiles()) {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++) {
                Match begin = Regex.Match(lines[i], @"^\s*(?://|<!--)\s*docs:([a-z0-9-]+) begin\s*(?:-->)?\s*$");
                if (!begin.Success) { continue; }
                string id = begin.Groups[1].Value;
                int j = i + 1;
                while (j < lines.Length && !Regex.IsMatch(lines[j], $@"^\s*(?://|<!--)\s*docs:{Regex.Escape(id)} end\s*(?:-->)?\s*$")) { j++; }
                Assert.True(j < lines.Length, $"{Path.GetFileName(file)}: the region {id} is not closed");
                Assert.True(regions.TryAdd(id, Join(lines[(i + 1)..j])), $"{Path.GetFileName(file)}: the region {id} appears twice");
                i = j;
            }
        }
        return regions;
    }

    [Fact]
    public void every_snippet_in_the_document_is_a_region_of_the_sample() {
        Dictionary<string, string> snippets = Snippets(), regions = Regions();
        foreach ((string id, string shown) in snippets) {
            Assert.True(regions.ContainsKey(id), $"api.md shows a snippet {id} that the sample no longer has");
            if (shown != regions[id]) {
                int at = FirstDifference(shown, regions[id]);
                Assert.Fail($"api.md's snippet {id} differs from the sample's region at character {at}:\n--- document\n" +
                            shown + "\n--- sample\n" + regions[id]);
            }
        }
    }

    [Fact]
    public void every_region_of_the_sample_is_shown() {
        Dictionary<string, string> snippets = Snippets(), regions = Regions();
        Assert.Equal(regions.Keys.Order(), snippets.Keys.Order());           // no stale region, no missing snippet
        Assert.Contains("csproj", regions.Keys);
        Assert.Contains("is-wide", regions.Keys);                             // the document's first example
    }

    private static int FirstDifference(string a, string b) {
        int i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) { i++; }
        return i;
    }

    [Fact]
    public void the_document_has_its_ten_sections_in_order() {
        string[] headings = DocLines().Where(l => l.StartsWith("## ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(10, headings.Length);
        for (int i = 1; i <= 10; i++) { Assert.StartsWith($"## {i}. ", headings[i - 1]); }
        string doc = File.ReadAllText(Path.Combine(Repo(), "docs", "api.md"));
        foreach (string needed in new[] { "IsWide", "DependencyOnly", "ForcePillarbox", "ForcedByConsumer", "CurrentUiGroup", "Register(",
                                          "PatchStatus.Refused", "ApiMinor", "xertrov.widerscreen-sample", "0x00640660",
                                          "https://github.com/clankercode/ffx-widerscreen/issues/1" }) {
            Assert.Contains(needed, doc);                                       // where the NuGet package is tracked
        }
    }

    [Fact]
    public void the_group_table_lists_every_group_once_with_its_capabilities() {
        // the table of section 5: `id` | what a placement can do | Widerscreen's own anchor | note
        var rows = new Dictionary<string, (string Caps, string Anchor)>();
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(Repo(), "docs", "api.md")),
                                          @"^\|\s*`([a-z][a-z0-9_.]*)`\s*\|\s*([a-z ]+?)\s*\|\s*([A-Za-z/]+)\s*\|", RegexOptions.Multiline)) {
            Assert.True(rows.TryAdd(m.Groups[1].Value, (m.Groups[2].Value, m.Groups[3].Value)), $"api.md lists {m.Groups[1].Value} twice");
        }
        Assert.Equal(UiGroups.All.Count, rows.Count);
        foreach (string id in UiGroups.All) {
            Assert.True(rows.ContainsKey(id), $"api.md's group table lacks {id}");
            UiGroupCaps caps = UiGroups.Capabilities(id);
            Assert.Equal(caps == (UiGroupCaps.Offset | UiGroupCaps.Scale | UiGroupCaps.Hide) ? "whole" : caps == UiGroupCaps.Offset ? "offsets only" : "reserved", rows[id].Caps);
            (Anchor x, VerticalAnchor y) = UiGroups.NaturalAnchor(id);
            Assert.Equal($"{x}/{y}", rows[id].Anchor);
        }
    }

    [Fact]
    public void the_patch_table_lists_widerscreen_seven_patches() {
        string doc = File.ReadAllText(Path.Combine(Repo(), "docs", "api.md"));
        foreach (WsPatches.Site site in WsPatches.All) {
            Assert.Contains($"`{site.Id}`", doc);
            Assert.Contains($"0x{site.Address:x8}", doc);                       // the address as the document prints it
            Assert.Contains($"0x{site.RangeStart:x8}..0x{site.RangeEnd:x8}", doc);   // and the range it reserves
        }
        int listed = Regex.Matches(doc, @"^\|\s*`(?:cull|fills|output)\.[a-z_.]+`\s*\|", RegexOptions.Multiline).Count;
        Assert.Equal(WsPatches.All.Length, listed);
    }
}
