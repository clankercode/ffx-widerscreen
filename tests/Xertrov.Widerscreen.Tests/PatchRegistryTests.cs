using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Xertrov.Widerscreen.Api;
using Xunit;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Step 7 item 7 (design 2.6, and Max's answer to open question 3): the patch registry and its one helper,
///     <see cref="CodePatch"/>, over byte arrays. Every rule of <see cref="IWiderscreenPatches.Register"/> runs here.</summary>
public class PatchRegistryTests {
    private const uint BASE = WsPatches.IMAGE_BASE;                    // 0x400000
    private const uint END = BASE + 0x237D000;
    private static uint Va(WsPatches.Site s) => s.Address;
    private static byte[] I32(int v) => BitConverter.GetBytes(v);
    private static PatchRequest Req(string id, uint address, byte[] expected, byte[] replacement, string owner = "mymod") =>
        new() { Id = id, Address = address, Expected = expected.ToImmutableArray(), Replacement = replacement.ToImmutableArray(), Owner = owner };

    /// <summary>FFX.exe's image as byte arrays: what was put is there, everything else reads 0xCC (int3). Every
    ///     write is recorded; with <see cref="Writable"/> off the memory refuses them all.</summary>
    private sealed class Ram : IPatchMemory {
        private readonly Dictionary<uint, byte> _bytes = [];
        public bool Writable = true;
        public readonly List<(uint Address, int Length)> Writes = [];
        public uint ImageBase => BASE;
        public uint ImageSize { get; init; } = END - BASE;

        public void Put(uint address, params ReadOnlySpan<byte> bytes) {
            for (int i = 0; i < bytes.Length; i++) { _bytes[address + (uint)i] = bytes[i]; }
        }
        private byte Get(uint a) => _bytes.GetValueOrDefault(a, (byte)0xCC);
        public byte[] Read(uint address, int length) {
            var r = new byte[length];
            for (int i = 0; i < length; i++) { r[i] = Get(address + (uint)i); }
            return r;
        }
        public bool Matches(uint address, ReadOnlySpan<byte> bytes) {
            for (int i = 0; i < bytes.Length; i++) { if (Get(address + (uint)i) != bytes[i]) { return false; } }
            return true;
        }
        public bool Write(uint address, ReadOnlySpan<byte> bytes, PatchKind kind) {
            if (!Writable) { return false; }
            Writes.Add((address, bytes.Length));
            Put(address, bytes);
            return true;
        }
    }

    /// <summary>The log, in order.</summary>
    private sealed class Log : IPatchLog {
        public readonly List<(bool Error, string Line)> Lines = [];
        public void Info(string line) => Lines.Add((false, line));
        public void Error(string line) => Lines.Add((true, line));
        public int Errors => Lines.Count(l => l.Error);
        public int Infos => Lines.Count(l => !l.Error);
    }

    /// <summary>The game's bytes at widerscreen's seven sites (opcodes included), as build 25501027 has them.</summary>
    private static Ram Stock() {
        var ram = new Ram();
        foreach (WsPatches.Site s in WsPatches.All) {
            ram.Put(s.RangeStart, s.Before);                                                // the opcode bytes end BeforeDistance before it
            ram.Put(s.Address, s.Original);
            ram.Put(s.Address + (uint)s.Original.Length, s.After);
        }
        return ram;
    }

    private static (PatchRegistry Registry, Ram Ram, Log Log) Widerscreen() {
        var log = new Log();
        var ram = Stock();
        var registry = new PatchRegistry(ram, log);
        foreach (WsPatches.Site s in WsPatches.All) { registry.Reserve(s); }
        return (registry, ram, log);
    }

    private static string[] GameSource() {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Xertrov.Widerscreen.slnx"))) { dir = Path.GetDirectoryName(dir)!; }
        return Directory.GetFiles(Path.Combine(dir, "src", "Xertrov.Widerscreen"), "WiderscreenModule*.cs").Select(File.ReadAllText).ToArray();
    }

    // ---- the table ----

    [Fact]
    public void the_site_table_is_the_game_side_and_the_reversed_bytes() {
        // one offset per site, read from the game side's constants: the table has no address of its own
        var offsets = new Dictionary<string, uint>();
        foreach (string file in GameSource()) {
            foreach (Match m in Regex.Matches(file, @"(OFF_[A-Z_]+)\s*=\s*(0x[0-9A-Fa-f]+)")) { offsets[m.Groups[1].Value] = Convert.ToUInt32(m.Groups[2].Value[2..], 16); }
        }
        (WsPatches.Site Site, string Constant, int Original, PatchKind Kind)[] rows = [
            (WsPatches.DamageCounter, "OFF_CULL_COUNTER", 0x209, PatchKind.Code),
            (WsPatches.DamagePopup, "OFF_CULL_POPUP", 0x200, PatchKind.Code),
            (WsPatches.DamageCounterY, "OFF_CULL_COUNTER_Y", 0x1b1, PatchKind.Code),
            (WsPatches.DamagePopupY, "OFF_CULL_POPUP_Y", 0x1a0, PatchKind.Code),
            (WsPatches.LimitBar, "OFF_CULL_LIMIT_BAR", 0x200, PatchKind.Code),
            (WsPatches.DreamAlphas, "OFF_DREAM_ALPHAS", unchecked((int)0x5ac81e6e), PatchKind.Code),
            (WsPatches.OutputAspect, "OFF_OUTPUT_ASPECT", BitConverter.SingleToInt32Bits(16f / 9f), PatchKind.Data),
        ];
        Assert.Equal(rows.Length, WsPatches.All.Length);
        Assert.Equal(WsPatches.All.Length, WsPatches.All.Select(s => s.Id).Distinct().Count());
        for (int i = 0; i < rows.Length; i++) {
            (WsPatches.Site site, string constant, int original, PatchKind kind) = rows[i];
            Assert.Same(site, WsPatches.All[i]);                                        // the listing order is the table's
            Assert.True(offsets.ContainsKey(constant), constant);                       // the game side names the site too
            Assert.Equal(BASE + offsets[constant], site.Address);
            Assert.Equal(I32(original), site.Original);
            Assert.Equal(4, site.Original.Length);
            Assert.Equal(kind, site.Kind);
            Assert.False(string.IsNullOrWhiteSpace(site.Purpose));
        }
        string[] ids = [
            WiderscreenPatchIds.DamageCullCounterX, WiderscreenPatchIds.DamageCullPopupX, WiderscreenPatchIds.DamageCullCounterY,
            WiderscreenPatchIds.DamageCullPopupY, WiderscreenPatchIds.LimitBarCullX, WiderscreenPatchIds.DreamAlphas, WiderscreenPatchIds.OutputAspect,
        ];
        Assert.Equal(ids, WsPatches.All.Select(s => s.Id).ToArray());
        // the originals are what the writers' zero bias gives (they restore these values)
        Assert.Equal(I32(NumberCull.CounterImm(0)), WsPatches.DamageCounter.Original);
        Assert.Equal(I32(NumberCull.PopupImm(0)), WsPatches.DamagePopup.Original);
        Assert.Equal(I32(NumberCull.CounterYImm(0)), WsPatches.DamageCounterY.Original);
        Assert.Equal(I32(NumberCull.PopupYImm(0)), WsPatches.DamagePopupY.Original);
        Assert.Equal(I32(LimitBarCull.Imm(0)), WsPatches.LimitBar.Original);
        Assert.Equal(I32(unchecked((int)Dream.ALPHAS)), WsPatches.DreamAlphas.Original);
        Assert.Equal(I32(BitConverter.SingleToInt32Bits(Wide3DMath.SIXTEEN_BY_NINE_F32)), WsPatches.OutputAspect.Original);
    }

    [Fact]
    public void the_opcode_context_is_the_one_the_writers_checked() {
        // cmp eax, imm32 / cmp ebx, imm32 / cmp edi, imm32; ja (0x77) / jg (0x7F) after the Y compares;
        // mov [ebp-0x270], imm32 (C7 85) before the alphas; nothing around the data slot
        Assert.Equal(new byte[] { 0x3D }, WsPatches.DamageCounter.Before);
        Assert.Equal(new byte[] { 0x81, 0xFB }, WsPatches.DamagePopup.Before);
        Assert.Equal(new byte[] { 0x3D }, WsPatches.DamageCounterY.Before);
        Assert.Equal(new byte[] { 0x77 }, WsPatches.DamageCounterY.After);
        Assert.Equal(new byte[] { 0x81, 0xFF }, WsPatches.DamagePopupY.Before);
        Assert.Equal(new byte[] { 0x7F }, WsPatches.DamagePopupY.After);
        Assert.Equal(new byte[] { 0x81, 0xFB }, WsPatches.LimitBar.Before);
        Assert.Equal(new byte[] { 0x77 }, WsPatches.LimitBar.After);
        Assert.Equal(new byte[] { 0xC7, 0x85 }, WsPatches.DreamAlphas.Before);
        Assert.Equal(4, WsPatches.DreamAlphas.BeforeDistance);                           // the displacement sits between
        Assert.Empty(WsPatches.DreamAlphas.After);
        Assert.Empty(WsPatches.DamageCounter.After);
        Assert.Empty(WsPatches.DamagePopup.After);
        Assert.Empty(WsPatches.OutputAspect.Before);
        Assert.Empty(WsPatches.OutputAspect.After);
        // the reserved ranges do not overlap each other
        foreach ((WsPatches.Site a, WsPatches.Site b) in from a in WsPatches.All from b in WsPatches.All where a != b select (a, b)) {
            Assert.False(a.RangeStart < b.RangeEnd && b.RangeStart < a.RangeEnd, $"{a.Id} / {b.Id}");
            Assert.Equal(a.Address + 4 + (uint)a.After.Length, a.RangeEnd);              // the range is the site's, around it
        }
    }

    // ---- the listing ----

    [Fact]
    public void widerscreen_sites_are_listed_as_original_with_widerscreen_as_the_owner() {
        var (reg, ram, log) = Widerscreen();
        Assert.Equal(7, reg.Patches.Count);
        Assert.Empty(ram.Writes);                                                       // reserving writes nothing
        Assert.Empty(log.Lines);
        for (int i = 0; i < WsPatches.All.Length; i++) {
            PatchInfo p = reg.Patches[i];
            Assert.Equal(WsPatches.All[i].Id, p.Id);
            Assert.Equal(Va(WsPatches.All[i]), p.Address);
            Assert.Equal(WsPatches.OWNER, p.Owner);
            Assert.Equal(PatchStatus.Original, p.Status);
            Assert.Equal(WsPatches.All[i].Original, p.Current.ToArray());
            Assert.Equal(WsPatches.All[i].Original, p.Original.ToArray());
            Assert.Equal(WsPatches.All[i].Purpose, p.Purpose);
            Assert.Equal(p.Id, ((IWiderscreenPatches)reg).Find(Va(WsPatches.All[i]), 4)!.Id);
            Assert.Equal(p.Id, reg.Find(WsPatches.All[i].RangeStart, 1)!.Id);                     // the first byte of its range
            Assert.Equal(WsPatches.All[i].RangeEnd, (uint)WsPatches.All[i].Address + 4 + (uint)WsPatches.All[i].After.Length);
            Assert.Equal(p.Id, reg.Find(WsPatches.All[i].RangeStart, 1)!.Id);
            Assert.Null(reg.Find(WsPatches.All[i].RangeStart - 1, 1));                        // just outside: nobody's
        }
        Assert.Null(reg.Find(BASE));
        Assert.Null(reg.Find(END - 1));
        Assert.Equal("0x0079f7f8", CodePatch.Hex(WsPatches.DamageCounter.Address));
    }

    [Fact]
    public void a_consumer_patch_is_written_listed_and_put_back_on_dispose() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        IWiderscreenPatchHandle h = reg.Register(new PatchRequest {
            Id = "mymod.nop", Address = 0x00500000, Expected = [0x90, 0x90, 0x90, 0x90], Replacement = [0xC3, 0x90, 0x90, 0x90],
            Purpose = "skip the fade", Owner = "mymod",
        });
        Assert.Equal(PatchStatus.Applied, h.Info.Status);
        Assert.Equal("mymod", h.Info.Owner);
        Assert.Equal("mymod.nop", h.Info.Id);
        Assert.Equal("skip the fade", h.Info.Purpose);
        Assert.Equal(PatchKind.Code, h.Info.Kind);
        Assert.Equal(new byte[] { 0x90, 0x90, 0x90, 0x90 }, h.Info.Original.ToArray());
        Assert.Equal(new byte[] { 0xC3, 0x90, 0x90, 0x90 }, h.Info.Current.ToArray());
        Assert.Equal(new byte[] { 0xC3, 0x90, 0x90, 0x90 }, ram.Read(0x00500000, 4));
        Assert.Single(ram.Writes);
        Assert.Equal((0x00500000u, 4), ram.Writes[0]);
        Assert.Equal(8, reg.Patches.Count);
        Assert.Equal("mymod.nop", reg.Patches[^1].Id);
        Assert.Equal("mymod.nop", reg.Find(0x00500002, 1)!.Id);
        Assert.Single(log.Lines);
        Assert.Contains("mymod.nop", log.Lines[0].Line);
        Assert.Contains("0x00500000", log.Lines[0].Line);
        Assert.False(log.Lines[0].Error);

        h.Dispose();
        Assert.Equal(new byte[] { 0x90, 0x90, 0x90, 0x90 }, ram.Read(0x00500000, 4));   // the expected bytes are back
        Assert.Equal(7, reg.Patches.Count);
        Assert.Null(reg.Find(0x00500000, 4));
        Assert.Equal(2, log.Lines.Count);
        Assert.Contains("released", log.Lines[1].Line);
        Assert.Contains("mymod.nop", log.Lines[1].Line);
    }

    [Fact]
    public void an_explicit_owner_is_listed_as_given() {
        var (reg, ram, _) = Widerscreen();
        ram.Put(0x00500000, 0x90);
        using IWiderscreenPatchHandle h = reg.Register(Req("some.name", 0x00500000, [0x90], [0xC3], owner: "xertrov.mymod"));
        Assert.Equal("xertrov.mymod", h.Info.Owner);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(WsPatches.OWNER)]
    public void consumers_must_supply_their_own_owner(string owner) {
        var (reg, ram, _) = Widerscreen();
        Assert.Throws<ArgumentException>(() => reg.Register(Req("mymod.patch", 0x00500000, [0xCC], [0x90], owner)));
        Assert.Empty(ram.Writes);
        Assert.Equal(7, reg.Patches.Count);
    }

    [Fact]
    public void owner_must_be_set_in_a_request_initializer() => Assert.True(
        typeof(PatchRequest).GetProperty(nameof(PatchRequest.Owner))!.IsDefined(
            typeof(System.Runtime.CompilerServices.RequiredMemberAttribute), false));

    // ---- refusals ----

    [Fact]
    public void bytes_other_than_the_expected_ones_refuse_the_patch_and_nothing_is_written() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 1, 2, 3, 5);
        IWiderscreenPatchHandle h = reg.Register(Req("mymod.patch", 0x00500000, [1, 2, 3, 4], [9, 9, 9, 9]));
        Assert.NotNull(h);                                                              // a handle comes back whatever happened
        Assert.Equal(PatchStatus.Refused, h.Info.Status);
        Assert.Equal(new byte[] { 1, 2, 3, 5 }, h.Info.Current.ToArray());
        Assert.Empty(ram.Writes);
        Assert.Single(log.Lines);
        Assert.True(log.Lines[0].Error);
        Assert.Contains("mymod.patch", log.Lines[0].Line);
        Assert.Contains("01020305", log.Lines[0].Line);                                // what is there, to compare
        Assert.Equal("mymod.patch", reg.Patches[^1].Id);                               // listed, refused
        Assert.Equal(PatchStatus.Refused, reg.Patches[^1].Status);
        Assert.Contains("not", log.Lines[0].Line);
    }

    [Theory]
    [InlineData(0x00500000u, 4)]     // the same range
    [InlineData(0x00500000u, 1)]     // its first byte
    [InlineData(0x004ffffeu, 4)]     // up to its last byte
    [InlineData(0x00500003u, 2)]     // its last byte and one past it
    [InlineData(0x00500002u, 4)]     // from inside, past it
    [InlineData(0x004ffff0u, 32)]    // around it
    public void a_range_another_owners_patch_holds_is_refused(uint address, int length) {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x004ffff0, Enumerable.Repeat((byte)0x90, 32).ToArray());
        using IWiderscreenPatchHandle first = reg.Register(Req("one.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0xC3, 0xC3, 0xC3]));
        Assert.Equal(PatchStatus.Applied, first.Info.Status);
        int writes = ram.Writes.Count;
        byte[] theirs = ram.Read(0x004ffff0, 32);

        using IWiderscreenPatchHandle second = reg.Register(Req("two.patch", address, Enumerable.Repeat((byte)0x90, length).ToArray(),
                                                                 Enumerable.Repeat((byte)0xC3, length).ToArray()));
        Assert.Equal(PatchStatus.Refused, second.Info.Status);
        Assert.Equal(writes, ram.Writes.Count);                                         // nothing written ...
        Assert.Equal(theirs, ram.Read(0x004ffff0, 32));                                // ... the first patch is intact
        Assert.Equal(PatchStatus.Applied, first.Info.Status);
        Assert.Equal(2, log.Lines.Count);                                               // the first's "applied", then one line naming both
        Assert.True(log.Lines[1].Error);
        Assert.Contains("two.patch", log.Lines[1].Line);
        Assert.Contains("one.patch", log.Lines[1].Line);
        Assert.Equal("two.patch", reg.Patches[^1].Id);
        Assert.Equal("one.patch", reg.Find(0x00500001)!.Id);                           // the one that holds the range
    }

    [Fact]
    public void an_overlap_is_refused_whatever_the_owner_and_its_first_patch_may_be_original() {
        var (reg, ram, _) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        // a patch whose replacement is the game's own bytes: applied, and it holds its range
        using IWiderscreenPatchHandle same = reg.Register(Req("mymod.a", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0x90, 0x90, 0x90, 0x90]));
        Assert.Equal(PatchStatus.Original, same.Info.Status);
        Assert.Equal(PatchStatus.Refused, reg.Register(Req("mymod.b", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90])).Info.Status);
    }

    [Theory]
    [InlineData(WsPatchesIds.DamageCounter, 0x0079f7f8u, 4)]   // the imm32 itself
    [InlineData(WsPatchesIds.DamageCounter, 0x0079f7f7u, 1)]   // the opcode byte widerscreen checks before it
    [InlineData(WsPatchesIds.DamagePopup, 0x0079f945u, 2)]     // both opcode bytes
    [InlineData(WsPatchesIds.DamageCounterY, 0x0079f806u, 1)]  // the ja after it
    [InlineData(WsPatchesIds.LimitBar, 0x0079538au, 1)]        // one of the two opcode bytes
    [InlineData(WsPatchesIds.DreamAlphas, 0x0063df83u, 1)]     // the mov's opcode, 6 bytes before the value
    [InlineData(WsPatchesIds.DreamAlphas, 0x0063df86u, 1)]     // the displacement's last byte: between, reserved too
    [InlineData(WsPatchesIds.OutputAspect, 0x00c34154u, 4)]    // the data slot
    public void a_widerscreen_site_is_reserved_while_it_holds_the_games_bytes(string id, uint address, int length) {
        var (reg, ram, log) = Widerscreen();
        Assert.Equal(WsPatches.OWNER, reg.Find(address, length)!.Owner);                // nothing of widerscreen's is written now
        Assert.All(reg.Patches, p => Assert.Equal(PatchStatus.Original, p.Status));
        byte[] there = ram.Read(address, length);
        using IWiderscreenPatchHandle h = reg.Register(Req("mymod.near", address, there, Enumerable.Repeat((byte)0xC3, length).ToArray()));
        Assert.Equal(PatchStatus.Refused, h.Info.Status);
        Assert.Empty(ram.Writes);
        Assert.Single(log.Lines);
        Assert.Contains("mymod.near", log.Lines[0].Line);
        Assert.Contains(id, log.Lines[0].Line);
    }

    [Fact]
    public void a_write_the_memory_refuses_is_failed() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        ram.Writable = false;
        using IWiderscreenPatchHandle h = reg.Register(Req("mymod.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0xC3, 0xC3, 0xC3]));
        Assert.Equal(PatchStatus.Failed, h.Info.Status);
        Assert.Equal(new byte[] { 0x90, 0x90, 0x90, 0x90 }, ram.Read(0x00500000, 4));
        Assert.Single(log.Lines);
        Assert.True(log.Lines[0].Error);
        Assert.Equal("mymod.patch", reg.Patches[^1].Id);
    }

    [Fact]
    public void a_refused_or_failed_registration_reserves_nothing() {
        var (reg, ram, _) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        using IWiderscreenPatchHandle refused = reg.Register(Req("mymod.wrong", 0x00500000, [1, 2, 3, 4], [9, 9, 9, 9]));
        ram.Writable = false;
        using IWiderscreenPatchHandle failed = reg.Register(Req("mymod.unlucky", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0xC3, 0xC3, 0xC3]));
        ram.Writable = true;
        Assert.Equal(PatchStatus.Refused, refused.Info.Status);
        Assert.Equal(PatchStatus.Failed, failed.Info.Status);
        Assert.Null(reg.Find(0x00500000, 4));                                           // they hold no bytes there
        using IWiderscreenPatchHandle ok = reg.Register(Req("mymod.ok", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
        Assert.Equal(PatchStatus.Applied, ok.Info.Status);                              // so the range is free for a patch that can hold it
        Assert.Equal("mymod.ok", reg.Find(0x00500000, 4)!.Id);
    }

    // ---- release ----

    [Fact]
    public void dispose_puts_the_bytes_back_only_while_they_are_still_its_own() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        IWiderscreenPatchHandle h = reg.Register(Req("mymod.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
        Assert.Equal(PatchStatus.Applied, h.Info.Status);
        ram.Put(0x00500002, 0x91);                                                      // somebody else writes into the site
        Assert.Equal(PatchStatus.Refused, h.Info.Status);                               // the live snapshot says so
        int writes = ram.Writes.Count;
        h.Dispose();
        Assert.Equal(writes, ram.Writes.Count);                                         // left as they are ...
        Assert.Equal(new byte[] { 0xC3, 0x90, 0x91, 0x90 }, ram.Read(0x00500000, 4));
        Assert.Equal(2, log.Lines.Count);                                               // "applied", then one line about it
        Assert.True(log.Lines[1].Error);
        Assert.Contains("mymod.patch", log.Lines[1].Line);
        Assert.Equal(7, reg.Patches.Count);                                             // ... and gone from the listing all the same
        h.Dispose();                                                                    // nothing more happens
        Assert.Equal(2, log.Lines.Count);
    }

    [Fact]
    public void dispose_twice_is_fine_and_the_id_is_free_again() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        IWiderscreenPatchHandle h = reg.Register(Req("mymod.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
        h.Dispose();
        h.Dispose();
        Assert.Equal(2, log.Lines.Count);
        Assert.Equal(new byte[] { 0x90, 0x90, 0x90, 0x90 }, ram.Read(0x00500000, 4));
        using IWiderscreenPatchHandle again = reg.Register(Req("mymod.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
        Assert.Equal(PatchStatus.Applied, again.Info.Status);                           // the id and the range are free again
    }

    [Fact]
    public void game_memory_writes_never_request_non_executable_protection_for_data() {
        string writer = Assert.Single(GameSource(), s => s.Contains("class GamePatchMemory"));
        Assert.Contains("VirtualProtect(at, first, PAGE_EXECUTE_READWRITE, out uint old)", writer);
        Assert.DoesNotContain("PAGE_READWRITE", writer);
        Assert.Contains("if (kind == PatchKind.Code) { FlushInstructionCache", writer);
    }

    [Fact]
    public void a_null_consumer_owner_is_an_argument_error() {
        var (reg, _, _) = Widerscreen();
        Assert.ThrowsAny<ArgumentException>(() => reg.Register(Req("mymod.patch", 0x00500000, [0xCC], [0x90], null!)));
    }

    [Fact]
    public void a_null_consumer_purpose_is_an_argument_error_before_writing() {
        var (reg, ram, _) = Widerscreen();
        PatchRequest request = Req("mymod.patch", 0x00500000, [0xCC], [0x90]) with { Purpose = null! };
        Assert.ThrowsAny<ArgumentException>(() => reg.Register(request));
        Assert.Empty(ram.Writes);
    }

    [Fact]
    public void find_can_cross_the_top_of_the_uint_range_without_wrapping() {
        var mem = new Ram { ImageSize = uint.MaxValue - BASE };
        var registry = new PatchRegistry(mem, new Log());
        using var h = registry.Register(Req("mymod.high", 0xfffffff0, [0xCC], [0x90]));
        Assert.Equal(h.Info.Id, registry.Find(0xffffffef, 32)?.Id);
    }

    [Fact]
    public void changed_output_aspects_do_not_allocate() {
        var ram = Stock();
        ram.Writes.EnsureCapacity(512);
        var site = WsPatches.OutputAspect;
        var patch = new CodePatch(ram, site.Id, site.Address, site.Original, [], 0, [], PatchKind.Data, site.Purpose);
        patch.WriteSingle(2f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 256; i++) { patch.WriteSingle(2.5f + i); }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.Equal(PatchStatus.Applied, patch.StatusNow());
    }

    [Fact]
    public void the_output_slot_can_retry_a_failed_store() {
        var ram = Stock();
        CodePatch patch = new PatchRegistry(ram, new Log()).Reserve(WsPatches.OutputAspect);
        ram.Writable = false;
        Assert.False(patch.WriteSingle(2f));
        Assert.Equal(PatchStatus.Failed, patch.StatusNow());
        ram.Writable = true;
        Assert.True(patch.WriteSingle(2f));
        Assert.Equal(PatchStatus.Applied, patch.StatusNow());
    }

    // ---- bad requests ----

    [Fact]
    public void a_duplicate_id_is_an_error_before_anything_is_listed_or_written() {
        var (reg, ram, log) = Widerscreen();
        ram.Put(0x00500000, 0x90, 0x90, 0x90, 0x90);
        ram.Put(0x00501000, 0x90, 0x90, 0x90, 0x90);
        using IWiderscreenPatchHandle first = reg.Register(Req("mymod.patch", 0x00500000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
        ArgumentException e = Assert.Throws<ArgumentException>(() =>
            reg.Register(Req("mymod.patch", 0x00501000, [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90])));
        Assert.Contains("mymod.patch", e.Message);
        Assert.Contains("mymod", e.Message);                                            // who holds it
        Assert.Throws<ArgumentException>(() => reg.Register(Req(WiderscreenPatchIds.DamageCullCounterX, 0x00501000,
                                                                [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90])));
        Assert.Equal(8, reg.Patches.Count);
        Assert.Single(log.Lines);
        Assert.Single(ram.Writes);
        Assert.Equal(PatchStatus.Applied, first.Info.Status);                           // the first is untouched
    }

    public static TheoryData<string, uint, byte[], byte[]> BadRequests => new() {
        { "", 0x00500000, new byte[] { 1 }, new byte[] { 2 } },                        // no id
        { "  ", 0x00500000, new byte[] { 1 }, new byte[] { 2 } },
        { "mymod.patch", 0x00500000, [], new byte[] { 2 } },                           // no expected bytes
        { "mymod.patch", 0x00500000, new byte[] { 1 }, [] },                           // no replacement
        { "mymod.patch", 0x00500000, new byte[] { 1, 2 }, new byte[] { 3 } },          // another length
        { "mymod.patch", 0x00500000, new byte[] { 1 }, new byte[] { 3, 4 } },
        { "mymod.patch", BASE - 1, new byte[] { 1 }, new byte[] { 2 } },               // below the image
        { "mymod.patch", END - 2, new byte[] { 1, 2, 3 }, new byte[] { 2, 3, 4 } },    // past its end
        { "mymod.patch", END, new byte[] { 1 }, new byte[] { 2 } },
        { "mymod.patch", 0, new byte[] { 1 }, new byte[] { 2 } },
        { "mymod.patch", 0x00500000, new byte[4097], new byte[4097] },                 // over the size limit
    };

    [Theory, MemberData(nameof(BadRequests))]
    public void a_bad_request_is_an_error_and_changes_nothing(string id, uint address, byte[] expected, byte[] replacement) {
        var (reg, ram, log) = Widerscreen();
        Assert.Throws<ArgumentException>(() => reg.Register(Req(id, address, expected, replacement)));
        Assert.Equal(7, reg.Patches.Count);
        Assert.Empty(ram.Writes);
        Assert.Empty(log.Lines);
    }

    // ---- the helper widerscreen's own writers use ----

    [Fact]
    public void a_site_is_written_only_while_it_holds_what_the_patch_left_there() {
        var ram = Stock();
        var counter = new CodePatch(ram, WsPatches.DamageCounter.Id, WsPatches.DamageCounter.Address, WsPatches.DamageCounter.Original,
                                    WsPatches.DamageCounter.Before, (uint)WsPatches.DamageCounter.BeforeDistance, WsPatches.DamageCounter.After, PatchKind.Code, "");
        Assert.Equal(PatchStatus.Original, counter.Status);
        Assert.False(counter.Dead);
        Assert.True(counter.Intact());
        Assert.Equal(0x209, counter.ValueNow());

        Assert.True(counter.WriteInt(NumberCull.CounterImm(40)));
        Assert.Equal(NumberCull.CounterImm(40), counter.ValueNow());
        Assert.Equal(PatchStatus.Applied, counter.Status);
        Assert.Equal(PatchStatus.Applied, counter.StatusNow());
        Assert.True(counter.Intact());                                                  // its own value: fine to go on
        Assert.True(counter.WriteInt(NumberCull.CounterImm(60)));
        int writes = ram.Writes.Count;
        Assert.Equal(2, writes);
        Assert.True(counter.WriteInt(NumberCull.CounterImm(60)));                       // the same value again: no write
        Assert.Equal(writes, ram.Writes.Count);
        Assert.True(counter.WriteInt(NumberCull.CounterImm(0)));                        // back to the game's bytes
        Assert.Equal(PatchStatus.Original, counter.Status);
        Assert.True(counter.Intact());

        ram.Put(WsPatches.DamageCounter.Address - 1, 0x3C);                             // another mod patches the compare's opcode
        Assert.False(counter.Intact());
        Assert.Equal(PatchStatus.Refused, counter.Status);
        Assert.True(counter.Dead);
        Assert.False(counter.WriteInt(NumberCull.CounterImm(40)));                      // widerscreen stays off it
        Assert.Equal(writes + 1, ram.Writes.Count);
        Assert.Equal(PatchStatus.Refused, counter.StatusNow());                         // and the listing says so from now on
        Assert.Equal(PatchStatus.Refused, counter.Info("xertrov.widerscreen").Status);
    }

    [Fact]
    public void a_foreign_value_at_the_site_is_refused_and_a_write_that_does_not_take_fails() {
        var ram = Stock();
        var popup = new CodePatch(ram, WsPatches.DamagePopup.Id, WsPatches.DamagePopup.Address, WsPatches.DamagePopup.Original,
                                  WsPatches.DamagePopup.Before, (uint)WsPatches.DamagePopup.BeforeDistance, WsPatches.DamagePopup.After, PatchKind.Code, "");
        ram.Put(WsPatches.DamagePopup.Address, 0xFF, 0xFF, 0xFF, 0xFF);
        Assert.False(popup.Intact());
        Assert.True(popup.Dead);
        Assert.Equal(I32(unchecked((int)0xFFFFFFFF)), popup.ReadNow());

        var ram2 = Stock();
        var bar = new CodePatch(ram2, WsPatches.LimitBar.Id, WsPatches.LimitBar.Address, WsPatches.LimitBar.Original,
                                WsPatches.LimitBar.Before, (uint)WsPatches.LimitBar.BeforeDistance, WsPatches.LimitBar.After, PatchKind.Code, "");
        // the dream filter's opcode bytes: 6 before the value, not right before it (mov [ebp-0x270], imm32)
        var ram3 = Stock();
        var dream = new CodePatch(ram3, WsPatches.DreamAlphas.Id, WsPatches.DreamAlphas.Address, WsPatches.DreamAlphas.Original,
                                  WsPatches.DreamAlphas.Before, (uint)WsPatches.DreamAlphas.BeforeDistance, WsPatches.DreamAlphas.After, PatchKind.Code, "");
        Assert.True(dream.Intact());
        Assert.Equal(WsPatches.DreamAlphas.Address - 6, dream.RangeStart);              // the whole instruction is reserved
        ram3.Put(WsPatches.DreamAlphas.Address - 6, 0xC7, 0x86);                        // another displacement: another mod's patch
        Assert.False(dream.Intact());
        Assert.True(dream.Dead);
        var ram4 = Stock();
        var dream4 = new CodePatch(ram4, WsPatches.DreamAlphas.Id, WsPatches.DreamAlphas.Address, WsPatches.DreamAlphas.Original,
                                   WsPatches.DreamAlphas.Before, (uint)WsPatches.DreamAlphas.BeforeDistance, WsPatches.DreamAlphas.After, PatchKind.Code, "");
        Assert.True(dream4.WriteInt(0));                                                 // zeroed while the fills are widened
        Assert.Equal(0, BitConverter.ToInt32(ram4.Read(WsPatches.DreamAlphas.Address, 4)));
        Assert.True(dream4.WriteInt(unchecked((int)Dream.ALPHAS)));
        ram2.Writable = false;
        Assert.False(bar.WriteInt(0x220));
        Assert.Equal(PatchStatus.Failed, bar.Status);
        Assert.True(bar.Dead);
        Assert.Throws<ArgumentException>(() => bar.Write(new byte[] { 1, 2, 3 }));
        Assert.Throws<ArgumentException>(() => bar.Write(new byte[] { 1, 2, 3, 4, 5 }));
    }

    [Fact]
    public void a_paired_write_that_half_fails_goes_back_to_what_it_held() {
        // the way apply_cull_patch uses two sites: both written, or the first one put back
        var ram = Stock();
        var counter = new CodePatch(ram, WsPatches.DamageCounter.Id, WsPatches.DamageCounter.Address, WsPatches.DamageCounter.Original,
                                    WsPatches.DamageCounter.Before, (uint)WsPatches.DamageCounter.BeforeDistance, WsPatches.DamageCounter.After, PatchKind.Code, "");
        var popup = new CodePatch(ram, WsPatches.DamagePopup.Id, WsPatches.DamagePopup.Address, WsPatches.DamagePopup.Original,
                                  WsPatches.DamagePopup.Before, (uint)WsPatches.DamagePopup.BeforeDistance, WsPatches.DamagePopup.After, PatchKind.Code, "");
        Assert.True(counter.WriteInt(NumberCull.CounterImm(40)));                       // the first of the pair goes in ...
        ram.Writable = false;                                                           // ... the second cannot
        Assert.False(popup.WriteInt(NumberCull.PopupImm(40)));
        ram.Writable = true;
        Assert.True(counter.WriteRawInt(NumberCull.CounterImm(0)));                     // the pair's way back
        Assert.Equal(I32(NumberCull.CounterImm(0)), ram.Read(WsPatches.DamageCounter.Address, 4));
        Assert.Equal(I32(NumberCull.PopupImm(0)), ram.Read(WsPatches.DamagePopup.Address, 4));
        Assert.Equal(PatchStatus.Failed, popup.Status);
        Assert.True(popup.Dead);
        Assert.Equal(PatchStatus.Original, counter.Status);
        Assert.True(counter.Intact());
        // a write that never took is not revived by the way back: the site stays Failed (its writer logs once)
        var ram5 = Stock();
        var dead = new CodePatch(ram5, WsPatches.LimitBar.Id, WsPatches.LimitBar.Address, WsPatches.LimitBar.Original,
                                 WsPatches.LimitBar.Before, (uint)WsPatches.LimitBar.BeforeDistance, WsPatches.LimitBar.After, PatchKind.Code, "");
        ram5.Writable = false;
        Assert.False(dead.WriteInt(0x220));
        ram5.Writable = true;
        Assert.False(dead.WriteInt(0x220));                                            // still dead: no second attempt, ever
        Assert.Empty(ram5.Writes);
        Assert.Equal(PatchStatus.Failed, dead.Status);
        dead.WriteRaw(new byte[] { 0xCC, 0xCC, 0xCC, 0xCC });                           // the way back does not revive it
        Assert.Equal(PatchStatus.Failed, dead.Status);
        Assert.Empty(ram5.Writes);
        dead.Refuse();
        Assert.False(dead.WriteRaw(new byte[] { 0xCC, 0xCC, 0xCC, 0xCC }));            // a refused site is never written over
        Assert.Empty(ram5.Writes);
        Assert.Equal(I32(0x200), ram5.Read(WsPatches.LimitBar.Address, 4));
    }

    [Fact]
    public void a_site_is_compared_with_the_memory_never_with_a_remembered_value() {
        // the output aspect slot: the game may write 16/9 into it between two of widerscreen's writes
        var ram = Stock();
        var reg = new PatchRegistry(ram, new Log());
        CodePatch slot = reg.Reserve(WsPatches.OutputAspect);                          // the writer's own object, as in the game
        float wide = 2560f / 1080f;
        Assert.True(slot.WriteSingle(wide));
        Assert.Equal(PatchStatus.Applied, slot.Status);
        Assert.Equal(PatchStatus.Applied, reg.Patches[0].Status);
        ram.Put(WsPatches.OutputAspect.Address, WsPatches.OutputAspect.Original);       // the game's own 16/9 again
        Assert.Equal(PatchStatus.Original, reg.Patches[0].Status);                      // the listing follows the memory
        int writes = ram.Writes.Count;
        Assert.True(slot.WriteSingle(wide));                                            // and the same value is written again
        Assert.Equal(writes + 1, ram.Writes.Count);
        Assert.Equal(BitConverter.GetBytes(wide), ram.Read(WsPatches.OutputAspect.Address, 4));
        Assert.Equal(PatchStatus.Applied, reg.Patches[0].Status);
        Assert.Equal(PatchStatus.Original, slot.StatusNow(WsPatches.OutputAspect.Original));
    }

    [Fact]
    public async Task snapshots_can_be_read_while_another_thread_registers() {
        var (reg, ram, _) = Widerscreen();
        for (uint a = 0x00500000; a < 0x00500000 + 8 * 128; a += 8) { ram.Put(a, 0x90, 0x90, 0x90, 0x90); }
        var kept = new List<IWiderscreenPatchHandle>();
        var registering = Task.Run(() => {
            for (int i = 0; i < 128; i++) {
                IWiderscreenPatchHandle h = reg.Register(Req($"mymod.p{i}", 0x00500000 + (uint)(8 * i), [0x90, 0x90, 0x90, 0x90], [0xC3, 0x90, 0x90, 0x90]));
                Assert.Equal(PatchStatus.Applied, h.Info.Status);
                lock (kept) { kept.Add(h); }                                             // listed until they are disposed, below
            }
        });
        int seen = 0;
        while (!registering.IsCompleted) {
            IReadOnlyList<PatchInfo> list = reg.Patches;                                // no lock, no exception
            Assert.InRange(list.Count, 7, 7 + 128);
            Assert.True(list.Count >= seen);
            seen = list.Count;
            if (reg.Find(0x00500000 + 8) is { } p) { Assert.Contains("mymod.p1", p.Id); }
        }
        await registering;
        Assert.Equal(7 + 128, reg.Patches.Count);
        foreach (IWiderscreenPatchHandle h in kept) { h.Dispose(); }
        Assert.Equal(7, reg.Patches.Count);
    }

    private static class WsPatchesIds {
        public const string DamageCounter = WiderscreenPatchIds.DamageCullCounterX;
        public const string DamagePopup = WiderscreenPatchIds.DamageCullPopupX;
        public const string DamageCounterY = WiderscreenPatchIds.DamageCullCounterY;
        public const string LimitBar = WiderscreenPatchIds.LimitBarCullX;
        public const string DreamAlphas = WiderscreenPatchIds.DreamAlphas;
        public const string OutputAspect = WiderscreenPatchIds.OutputAspect;
    }
}
