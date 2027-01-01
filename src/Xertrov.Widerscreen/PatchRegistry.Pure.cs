// The patch registry's logic (step 7 item 7, design 2.6 and Max's change to open question 3): pure over byte arrays.
// The memory itself (FFX.exe's image in the game, byte arrays in the tests) sits behind IPatchMemory and the log
// behind IPatchLog, so this file needs neither the game nor Fahrenheit, and the tests run every rule.
//
// One helper, CodePatch, is what every patch goes through: widerscreen's six imm32 writers and its output slot, and
// a consumer's registered patch. It holds the site's expected bytes, the opcode bytes that must flank it, and the
// status (Original, Applied, Refused, Failed); it never writes over bytes it does not know.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

/// <summary>The bytes a patch reads and writes.</summary>
internal interface IPatchMemory {
    /// <summary>Where the FFX.exe image starts (a virtual address): 0x400000.</summary>
    uint ImageBase { get; }
    /// <summary>The image's size in bytes (the PE header's SizeOfImage): patches stay inside
    ///     [<see cref="ImageBase"/>, <see cref="ImageBase"/> + <see cref="ImageSize"/>).</summary>
    uint ImageSize { get; }
    /// <summary><paramref name="length"/> bytes at <paramref name="address"/>.</summary>
    byte[] Read(uint address, int length);
    /// <summary>Whether exactly <paramref name="bytes"/> are at <paramref name="address"/> (no allocation: the
    ///     repeated "is my value still there" question).</summary>
    bool Matches(uint address, ReadOnlySpan<byte> bytes);
    /// <summary>Writes <paramref name="bytes"/> at <paramref name="address"/>. False when the memory would not take
    ///     them (its protection could not be changed); nothing is written then.</summary>
    bool Write(uint address, ReadOnlySpan<byte> bytes, PatchKind kind);
    /// <summary>The mod's own existing writable float slot. Never used for consumer patches.</summary>
    bool WriteOutputAspect(ReadOnlySpan<byte> bytes) => Write(WsPatches.OutputAspect.Address, bytes, PatchKind.Data);
}

internal interface IPatchLog {
    void Info(string line);
    void Error(string line);
}

/// <summary>Widerscreen's own patch sites, the one table the registry, the writers and the tests read (addresses are
///     virtual addresses: the OFF_* constants of the game side plus the image base).</summary>
internal static class WsPatches {
    public const uint IMAGE_BASE = 0x400000;
    public const string OWNER = "xertrov.widerscreen";

    /// <param name="Id">The patch id (a <see cref="WiderscreenPatchIds"/> constant).</param>
    /// <param name="Address">The site's first byte (a virtual address).</param>
    /// <param name="Kind">Code or data.</param>
    /// <param name="Original">The game's bytes at the site (Steam build 25501027).</param>
    /// <param name="Before">The opcode bytes that must end <paramref name="BeforeDistance"/> bytes before the site
    ///     (none checked when empty).</param>
    /// <param name="BeforeDistance">The gap between those bytes and the site (0: they are right before it).</param>
    /// <param name="After">The opcode bytes that must follow it.</param>
    /// <param name="Purpose">What the patch is for (listed with it).</param>
    internal sealed record Site(string Id, uint Address, PatchKind Kind, byte[] Original, byte[] Before, int BeforeDistance, byte[] After, string Purpose) {
        /// <summary>The reserved range's first byte: the site, the opcode bytes checked before it and the gap between.</summary>
        public uint RangeStart => Address - (uint)(BeforeDistance + Before.Length);
        /// <summary>The reserved range's end (exclusive).</summary>
        public uint RangeEnd => Address + (uint)Original.Length + (uint)After.Length;
    }

    private static byte[] I32(int v) => BitConverter.GetBytes(v);

    public static readonly Site DamageCounter = new(WiderscreenPatchIds.DamageCullCounterX, 0x0079f7f8, PatchKind.Code,
        I32(NumberCull.CounterImm(0)), [0x3D], 0, [], "damage-number cull, x: cmp eax, imm32 (widened while the UI fix applies)");
    public static readonly Site DamagePopup = new(WiderscreenPatchIds.DamageCullPopupX, 0x0079f947, PatchKind.Code,
        I32(NumberCull.PopupImm(0)), [0x81, 0xFB], 0, [], "damage-number cull, x: cmp ebx, imm32 (widened while the UI fix applies)");
    public static readonly Site DamageCounterY = new(WiderscreenPatchIds.DamageCullCounterY, 0x0079f802, PatchKind.Code,
        I32(NumberCull.CounterYImm(0)), [0x3D], 0, [0x77], "damage-number cull, y: cmp eax, imm32 / ja (taller windows)");
    public static readonly Site DamagePopupY = new(WiderscreenPatchIds.DamageCullPopupY, 0x0079f957, PatchKind.Code,
        I32(NumberCull.PopupYImm(0)), [0x81, 0xFF], 0, [0x7F], "damage-number cull, y: cmp edi, imm32 / jg (taller windows)");
    public static readonly Site LimitBar = new(WiderscreenPatchIds.LimitBarCullX, 0x0079538b, PatchKind.Code,
        I32(LimitBarCull.Imm(0)), [0x81, 0xFB], 0, [0x77], "enemy limit-bar cull, x: cmp ebx, imm32 / ja (widened while the UI fix applies)");
    // mov [ebp-0x270], imm32: the opcode and its mod byte, then a 4-byte displacement, then the value
    public static readonly Site DreamAlphas = new(WiderscreenPatchIds.DreamAlphas, 0x0063df89, PatchKind.Code,
        I32(unchecked((int)Dream.ALPHAS)), [0xC7, 0x85], 4, [], "flashback / dream filter: mov [ebp-0x270], imm32 (the layer alphas, zeroed while the fills are widened)");
    public static readonly Site OutputAspect = new(WiderscreenPatchIds.OutputAspect, 0x00c34154, PatchKind.Data,
        I32(BitConverter.SingleToInt32Bits(Wide3DMath.SIXTEEN_BY_NINE_F32)), [], 0, [], "the output copy's aspect slot (f32 16/9; the wide scene target's aspect while wide or tall)");

    /// <summary>Every FFX site, in the order the registry lists them.</summary>
    public static readonly Site[] All = [DamageCounter, DamagePopup, DamageCounterY, DamagePopupY, LimitBar, DreamAlphas, OutputAspect];

    // FFX-2 (FFX-2.exe, Steam build 25501027): mov [ebp-0x250], 0x50c8236e at 0x0044d2bf (c7 85 b0 fd ff ff, imm at +6)
    public static readonly Site Ffx2DreamAlphas = new(WiderscreenPatchIds.DreamAlphas, 0x0044d2c5, PatchKind.Code,
        I32(unchecked((int)Ffx2Dream.ALPHAS)), [0xC7, 0x85], 4, [], "flashback / dream filter (FFX-2): mov [ebp-0x250], imm32 (the layer alphas, zeroed while the fills are widened)");

    /// <summary>Every FFX-2 site, in the order the registry lists them.</summary>
    public static readonly Site[] AllFfx2 = [Ffx2DreamAlphas];
}

/// <summary>One patch site. The checks and the status are pure; the bytes come and go through
///     <see cref="IPatchMemory"/>. A site is written only while it holds what this patch last left there (the game's
///     bytes at first) and its opcode context is intact; once another writer changed it, it is Refused for good
///     (widerscreen stays off it), and once a write did not take, Failed.</summary>
internal sealed class CodePatch {
    private readonly IPatchMemory _memory;
    private readonly byte[] _before, _after;
    private readonly uint _before_distance;        // the gap between the opcode bytes and the site
    private readonly byte[] _written;              // what this patch last put there (initially the game's bytes)
    private readonly bool _output_slot;

    public CodePatch(IPatchMemory memory, string id, uint address, byte[] original, byte[] before, uint beforeDistance, byte[] after, PatchKind kind, string purpose, bool outputSlot = false) {
        _memory = memory;
        Id = id;
        Address = address;
        Original = original;
        _written = (byte[])original.Clone();
        _output_slot = outputSlot;
        _before = before;
        _before_distance = beforeDistance;
        _after = after;
        Kind = kind;
        Purpose = purpose;
    }

    public string Id { get; }
    /// <summary>The first byte of the site (a virtual address).</summary>
    public uint Address { get; }
    /// <summary>The game's bytes at the site.</summary>
    public byte[] Original { get; }
    public int Length => Original.Length;
    public PatchKind Kind { get; }
    public string Purpose { get; }

    /// <summary>The reserved range: the site, the opcode bytes checked around it and the gap between those before it and the site.</summary>
    public uint RangeStart => Address - _before_distance - (uint)_before.Length;
    public uint RangeEnd => Address + (uint)Length + (uint)_after.Length;

    public PatchStatus Status { get; private set; } = PatchStatus.Original;

    /// <summary>Refused or Failed: this patch stays off the site until the game restarts.</summary>
    public bool Dead => Status is PatchStatus.Refused or PatchStatus.Failed;

    /// <summary>The bytes at the site now.</summary>
    public byte[] ReadNow() => _memory.Read(Address, Length);

    /// <summary>The site as a 32-bit integer now.</summary>
    public int ValueNow() => BitConverter.ToInt32(ReadNow());

    /// <summary>Whether the site still holds what this patch last left there and its opcodes are intact. Else it is
    ///     <see cref="PatchStatus.Refused"/> from now on.</summary>
    public bool Intact() {
        bool ok = _memory.Matches(Address, _written);
        if (ok && _before.Length > 0) { ok = _memory.Matches(Address - _before_distance - (uint)_before.Length, _before); }
        if (ok && _after.Length > 0) { ok = _memory.Matches(Address + (uint)Length, _after); }
        if (!ok) { Status = PatchStatus.Refused; }
        return ok;
    }

    /// <summary>Writes <paramref name="bytes"/> (the site's length) if the site is not dead. What is compared is the
    ///     memory, never a remembered value (the game may rewrite a slot itself), so the same bytes already there
    ///     cost a compare and nothing is allocated. False (and <see cref="PatchStatus.Failed"/>) when the memory would
    ///     not take them.</summary>
    public bool Write(ReadOnlySpan<byte> bytes) {
        if (bytes.Length != Length) { throw new ArgumentException($"{Id}: {bytes.Length} bytes for a {Length}-byte site", nameof(bytes)); }
        if (Dead && !(_output_slot && Status == PatchStatus.Failed)) { return false; }
        if (!_memory.Matches(Address, bytes) && !(_output_slot ? _memory.WriteOutputAspect(bytes) : _memory.Write(Address, bytes, Kind))) { Status = PatchStatus.Failed; return false; }
        bytes.CopyTo(_written);
        Status = bytes.SequenceEqual(Original) ? PatchStatus.Original : PatchStatus.Applied;
        return true;
    }

    /// <summary>A write for the way back after a paired write half-failed. It touches a site only while that site
    ///     still holds what this patch last left there (never somebody else's bytes) and while it is not dead (a
    ///     site whose write failed stays Failed, logged once by its writer).</summary>
    public bool WriteRaw(ReadOnlySpan<byte> bytes) {
        if (Dead || !_memory.Matches(Address, _written)) { return false; }
        if (!_memory.Matches(Address, bytes) && !_memory.Write(Address, bytes, Kind)) { Status = PatchStatus.Failed; return false; }
        bytes.CopyTo(_written);
        Status = bytes.SequenceEqual(Original) ? PatchStatus.Original : PatchStatus.Applied;
        return true;
    }

    /// <summary>An i32 site (imm32, an int in data).</summary>
    public bool WriteInt(int value) => Write(MemoryMarshal.AsBytes(new ReadOnlySpan<int>(in value)));
    /// <summary>An i32 site, the way back (see <see cref="WriteRaw"/>).</summary>
    public bool WriteRawInt(int value) => WriteRaw(MemoryMarshal.AsBytes(new ReadOnlySpan<int>(in value)));
    /// <summary>An f32 site.</summary>
    public bool WriteSingle(float value) => Write(MemoryMarshal.AsBytes(new ReadOnlySpan<float>(in value)));

    /// <summary>For a consumer patch at registration: the game's bytes must be there.</summary>
    public bool IsOriginal() {
        if (_memory.Matches(Address, Original)) { return true; }
        Status = PatchStatus.Refused;
        return false;
    }

    public void Refuse() => Status = PatchStatus.Refused;

    /// <summary>The status as it is now: dead stays dead; else it follows the bytes at the site.</summary>
    public PatchStatus StatusNow(byte[]? current = null) {
        if (Dead) { return Status; }
        current ??= ReadNow();
        if (current.AsSpan().SequenceEqual(Original)) { return PatchStatus.Original; }
        return current.AsSpan().SequenceEqual(_written) ? PatchStatus.Applied : PatchStatus.Refused;
    }

    public PatchInfo Info(string owner, byte[]? current = null) => new() {
        Id = Id, Address = Address, Kind = Kind, Original = Original.ToImmutableArray(),
        Current = (current ?? ReadNow()).ToImmutableArray(), Status = StatusNow(current), Purpose = Purpose, Owner = owner,
    };

    public static string Hex(uint address) => $"0x{address:x8}";
}

/// <summary>One listed entry: widerscreen's own site (its writer uses the <see cref="CodePatch"/> directly) or a
///     consumer's registered patch (the registry wrote it and puts it back on release).</summary>
internal sealed class PatchEntry(string owner, CodePatch site, byte[]? replacement) {
    public string Owner { get; } = owner;
    public CodePatch Site { get; } = site;
    /// <summary>What a consumer's patch wrote (null for widerscreen's own: their value depends on the scene).</summary>
    public byte[]? Replacement { get; } = replacement;
    public bool Released;

    /// <summary>Whether the entry keeps its range for itself: widerscreen's own sites always (they are written only
    ///     in some modes and scenes), a consumer's while its patch is in place. A consumer patch that was refused or
    ///     failed holds no bytes and blocks nobody.</summary>
    public bool Reserves => Replacement == null || (!Released && Site.Status is PatchStatus.Applied or PatchStatus.Original);
}

/// <summary>Every runtime patch widerscreen knows (design 2.6): widerscreen's own sites, reserved at start, and the
///     patches consumers register. The list is copy-on-write; the one lock is taken by Register and by a release
///     only, never by a per-frame path (widerscreen's own writers use their CodePatch objects and take no lock).
///     Snapshots read the list without the lock and the bytes without any: a value the game thread changes in the
///     same instant can be one update stale.</summary>
internal sealed class PatchRegistry(IPatchMemory memory, IPatchLog log) : IWiderscreenPatches {
    private const int MAX_BYTES = 4096;
    private readonly object _lock = new();
    private PatchEntry[] _entries = [];

    /// <summary>Widerscreen's own site: listed and reserved from now on; its writer gets the
    ///     <see cref="CodePatch"/>. Nothing is written.</summary>
    internal CodePatch Reserve(WsPatches.Site site) {
        var patch = new CodePatch(memory, site.Id, site.Address, site.Original, site.Before, (uint)site.BeforeDistance, site.After, site.Kind, site.Purpose, outputSlot: ReferenceEquals(site, WsPatches.OutputAspect));
        var entry = new PatchEntry(WsPatches.OWNER, patch, null);
        lock (_lock) {
            foreach (PatchEntry other in _entries) {
                if (other.Site.RangeStart < patch.RangeEnd && patch.RangeStart < other.Site.RangeEnd) {
                    throw new InvalidOperationException($"widerscreen's own patch {site.Id} overlaps {other.Site.Id}");
                }
            }
            Volatile.Write(ref _entries, [.. _entries, entry]);
        }
        return patch;
    }

    public IReadOnlyList<PatchInfo> Patches {
        get {
            PatchEntry[] entries = Volatile.Read(ref _entries);
            var list = new List<PatchInfo>(entries.Length);
            foreach (PatchEntry e in entries) { list.Add(e.Site.Info(e.Owner)); }
            return list;
        }
    }

    public PatchInfo? Find(uint address, int length = 1) {
        if (length < 1) { length = 1; }
        foreach (PatchEntry e in Volatile.Read(ref _entries)) {
            if (e.Reserves && address < e.Site.RangeEnd && e.Site.RangeStart < (ulong)address + (uint)length) { return e.Site.Info(e.Owner); }
        }
        return null;
    }

    public IWiderscreenPatchHandle Register(PatchRequest request) {
        if (string.IsNullOrWhiteSpace(request.Id)) { throw new ArgumentException("the patch id is empty", nameof(request)); }
        if (request.Expected.IsDefaultOrEmpty) { throw new ArgumentException("Expected is empty", nameof(request)); }
        if (request.Replacement.IsDefaultOrEmpty) { throw new ArgumentException("Replacement is empty", nameof(request)); }
        if (request.Replacement.Length != request.Expected.Length) {
            throw new ArgumentException($"Replacement is {request.Replacement.Length} bytes, Expected {request.Expected.Length}", nameof(request));
        }
        if (request.Expected.Length > MAX_BYTES) { throw new ArgumentException($"Expected is {request.Expected.Length} bytes, over the {MAX_BYTES} limit", nameof(request)); }
        if (request.Address < memory.ImageBase || (ulong)request.Address + (ulong)request.Expected.Length > (ulong)memory.ImageBase + memory.ImageSize) {
            throw new ArgumentException($"address {CodePatch.Hex(request.Address)} is outside the FFX.exe image " +
                                        $"({CodePatch.Hex(memory.ImageBase)} + 0x{memory.ImageSize:x})", nameof(request));
        }
        ArgumentNullException.ThrowIfNull(request.Purpose);
        string owner = request.Owner;
        if (string.IsNullOrWhiteSpace(owner) || string.Equals(owner, WsPatches.OWNER, StringComparison.OrdinalIgnoreCase)) {
            throw new ArgumentException("Owner must name the consumer mod, not xertrov.widerscreen", nameof(request));
        }
        var site = new CodePatch(memory, request.Id, request.Address, request.Expected.ToArray(), [], 0, [], request.Kind, request.Purpose);
        var entry = new PatchEntry(owner, site, request.Replacement.ToArray());
        lock (_lock) {
            foreach (PatchEntry other in _entries) {
                if (other.Site.Id == request.Id) {
                    throw new ArgumentException($"patch id \"{request.Id}\" is registered already (owner {other.Owner})", nameof(request));
                }
            }
            Volatile.Write(ref _entries, [.. _entries, entry]);       // listed from here on, whatever happens below
            PatchEntry? clash = _entries.FirstOrDefault(o => o != entry && o.Reserves && o.Site.RangeStart < site.RangeEnd && site.RangeStart < o.Site.RangeEnd);
            if (clash != null) {
                site.Refuse();
                log.Error($"patch registry: {request.Id} (owner {owner}) at {CodePatch.Hex(request.Address)} overlaps {clash.Site.Id} " +
                          $"(owner {clash.Owner}, {clash.Site.Status}); refused, nothing written");
            } else if (!site.IsOriginal()) {
                log.Error($"patch registry: {request.Id} (owner {owner}): the bytes at {CodePatch.Hex(request.Address)} are not the ones it " +
                          $"expected (there: {Convert.ToHexString(site.ReadNow())}); refused, nothing written");
            } else if (!site.Write(entry.Replacement!)) {
                log.Error($"patch registry: {request.Id} (owner {owner}) at {CodePatch.Hex(request.Address)}: the memory would not take the " +
                          $"write; not patched");
            } else {
                log.Info($"patch registry: {request.Id} (owner {owner}) applied at {CodePatch.Hex(request.Address)}, " +
                         $"{entry.Replacement!.Length} byte(s){(request.Purpose.Length > 0 ? $": {request.Purpose}" : "")}");
            }
        }
        return new PatchHandle(this, entry);
    }

    /// <summary>A consumer patch released: the expected bytes go back only while the site holds exactly the
    ///     replacement; the entry leaves the listing and frees the range. Idempotent.</summary>
    internal void Release(PatchEntry entry) {
        lock (_lock) {
            if (entry.Released) { return; }
            entry.Released = true;
            if (entry.Replacement != null && !entry.Site.Dead) {
                byte[] now = entry.Site.ReadNow();
                if (now.AsSpan().SequenceEqual(entry.Replacement)) {
                    entry.Site.Write(entry.Site.Original);
                    log.Info($"patch registry: {entry.Site.Id} (owner {entry.Owner}) released: the game's bytes are back at {CodePatch.Hex(entry.Site.Address)}");
                } else {
                    entry.Site.Refuse();
                    log.Error($"patch registry: {entry.Site.Id} (owner {entry.Owner}) released at {CodePatch.Hex(entry.Site.Address)}, but the bytes " +
                              $"there are not its own any more (there: {Convert.ToHexString(now)}); left as they are");
                }
            }
            Volatile.Write(ref _entries, _entries.Where(e => e != entry).ToArray());
        }
    }

    private sealed class PatchHandle(PatchRegistry owner, PatchEntry entry) : IWiderscreenPatchHandle {
        private int _done;
        public PatchInfo Info => entry.Site.Info(entry.Owner);
        public void Dispose() {
            if (Interlocked.Exchange(ref _done, 1) == 0) { owner.Release(entry); }
        }
    }
}
