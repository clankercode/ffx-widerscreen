// Runtime code patches (design section 2.6, API 1.4): which bytes widerscreen changed in FFX.exe, and a way for a
// consumer to register a patch of its own through the same checks. Plain data only. Read-only listing for every
// owner; registration is the one write a consumer can ask for.

using System.Collections.Immutable;

namespace Xertrov.Widerscreen.Api;

/// <summary>What a patch writes into.</summary>
public enum PatchKind {
    /// <summary>Flush the instruction cache after writing. Page protection does not depend on the patch kind.</summary>
    Code = 0,
    /// <summary>Do not flush the instruction cache after writing.</summary>
    Data = 1,
}

/// <summary>What is in place at a patch site.</summary>
public enum PatchStatus {
    /// <summary>The game's own bytes are there: the patch is not needed now (another mode, another scene), or it was
    ///     released.</summary>
    Original = 0,
    /// <summary>The patch's bytes are in place.</summary>
    Applied = 1,
    /// <summary>Nothing was written: the bytes were not what the patch expected (another mod changed them?), or the
    ///     range belongs to another registered patch. Widerscreen stays off its own refused sites until restart; consumers can dispose and register again.</summary>
    Refused = 2,
    /// <summary>The write did not take (the memory's protection could not be changed).</summary>
    Failed = 3,
}

/// <summary>One registered patch, as a snapshot (API 1.4).</summary>
/// <remarks>Additive only: read it by property.</remarks>
public sealed record PatchInfo {
    /// <summary>The patch id: a <see cref="WiderscreenPatchIds"/> constant for widerscreen's own, the request's id for
    ///     a consumer's.</summary>
    public required string Id { get; init; }
    /// <summary>Where it writes, a virtual address of FFX.exe (image base 0x400000).</summary>
    public required uint Address { get; init; }
    /// <summary>Code or data.</summary>
    public required PatchKind Kind { get; init; }
    /// <summary>The game's own bytes at the site (Steam build 25501027): what a patch expects before it writes.</summary>
    public required ImmutableArray<byte> Original { get; init; }
    /// <summary>The bytes at the site when this snapshot was taken (read without a lock: a value the game thread
    ///     changes in the same instant can be one update stale).</summary>
    public required ImmutableArray<byte> Current { get; init; }
    /// <summary>What is in place.</summary>
    public PatchStatus Status { get; init; }
    /// <summary>What the patch is for.</summary>
    public string Purpose { get; init; } = "";
    /// <summary>The mod that registered it: "xertrov.widerscreen" for widerscreen's own patches, otherwise the owner id supplied by the consumer.</summary>
    public string Owner { get; init; } = "";
}

/// <summary>The ids of widerscreen's own runtime patches (API 1.4). Widerscreen applies some of them only in some
///     modes and scenes, so their sites are reserved, and listed, while they are <see cref="PatchStatus.Original"/>
///     too: another patch may not overlap them in any state.</summary>
public static class WiderscreenPatchIds {
    /// <summary>Damage-number cull, x: the counter compare's imm32 (0x0079f7f8, 0x209).</summary>
    public const string DamageCullCounterX = "cull.damage.counter_x";
    /// <summary>Damage-number cull, x: the popup compare's imm32 (0x0079f947, 0x200).</summary>
    public const string DamageCullPopupX = "cull.damage.popup_x";
    /// <summary>Damage-number cull, y: the counter compare's imm32 (0x0079f802, 0x1b1).</summary>
    public const string DamageCullCounterY = "cull.damage.counter_y";
    /// <summary>Damage-number cull, y: the popup compare's imm32 (0x0079f957, 0x1a0).</summary>
    public const string DamageCullPopupY = "cull.damage.popup_y";
    /// <summary>Enemy limit-bar cull, x: the compare's imm32 (0x0079538b, 0x200).</summary>
    public const string LimitBarCullX = "cull.limit_bar_x";
    /// <summary>Flashback / dream filter: the layer alphas' imm32 (0x0063df89, 0x5ac81e6e).</summary>
    public const string DreamAlphas = "fills.dream_alphas";
    /// <summary>The output copy's aspect slot, an f32 in data (0x00c34154, 16/9).</summary>
    public const string OutputAspect = "output.aspect_slot";
}

/// <summary>A patch a consumer registers (API 1.4). All of it is written once, at registration.</summary>
/// <remarks>Additive only: build it with an object initializer.</remarks>
public sealed record PatchRequest {
    /// <summary>The patch's id, unique among all registered patches (widerscreen's own included). Start it with your
    ///     mod id, like "mymod.skip_fade".</summary>
    public required string Id { get; init; }
    /// <summary>Where to write: a virtual address of FFX.exe (image base 0x400000), inside the image.</summary>
    public required uint Address { get; init; }
    /// <summary>The bytes that must be at the address now (the game's own): the same length as
    ///     <see cref="Replacement"/>. Anything else there and nothing is written.</summary>
    public required ImmutableArray<byte> Expected { get; init; }
    /// <summary>The bytes to write.</summary>
    public required ImmutableArray<byte> Replacement { get; init; }
    /// <summary>Code (default) or data.</summary>
    public PatchKind Kind { get; init; } = PatchKind.Code;
    /// <summary>What the patch is for (listed with it).</summary>
    public string Purpose { get; init; } = "";
    /// <summary>The registering mod's id, for the listing. Must be non-empty and not "xertrov.widerscreen".</summary>
    public required string Owner { get; init; }
}

/// <summary>A registered consumer patch (API 1.4). Dispose to release it.</summary>
public interface IWiderscreenPatchHandle : IDisposable {
    /// <summary>The patch as it is now (a live snapshot, allocated per read).</summary>
    PatchInfo Info { get; }
}

/// <summary>The runtime patches of the live widerscreen module (API 1.4): widerscreen's own, listed read-only, and
///     registration for a consumer's. The module implements this interface next to <see cref="IWiderscreen"/>;
///     check <see cref="IWiderscreen.ApiMinor"/> &gt;= 4 before casting.</summary>
public interface IWiderscreenPatches {
    /// <summary>Every registered patch, widerscreen's own and every consumer's, as a snapshot (the bytes read now).
    ///     Any thread. Allocates: do not call it per frame.</summary>
    IReadOnlyList<PatchInfo> Patches { get; }

    /// <summary>The registered patch whose range (the site and the opcode bytes widerscreen checks around its own)
    ///     overlaps <c>[address, address + length)</c>, or null. Any thread. Allocates.</summary>
    PatchInfo? Find(uint address, int length = 1);

    /// <summary>Registers <paramref name="request"/> and writes it at once (API 1.4).
    ///     <para>Throws <see cref="ArgumentException"/> and writes nothing for a bad request: an empty id, empty bytes,
    ///     a replacement longer or shorter than the expected bytes, an address outside the FFX.exe image, or an id
    ///     that is registered already.</para>
    ///     <para>Otherwise a handle comes back whatever happened, and its <see cref="IWiderscreenPatchHandle.Info"/>
    ///     says: <see cref="PatchStatus.Applied"/> when the bytes were written;
    ///     <see cref="PatchStatus.Refused"/> when the range overlaps any registered patch (widerscreen applies some
    ///     of its own only in some modes, so their sites count while they hold the game's bytes too) or the bytes
    ///     there are not the expected ones: nothing is written and one log line names the reason;
    ///     <see cref="PatchStatus.Failed"/> when the memory would not take the write.</para>
    ///     <para>Dispose the handle to release the patch: the expected bytes are put back only if the site still holds
    ///     exactly the replacement (else it is left alone and logged), the entry goes from the listing and the range
    ///     is free again. Disposing twice is fine. There is no unload hook in Fahrenheit: a patch nobody disposes
    ///     stays until the game exits. Call it from the game thread or a module's init.</para></summary>
    IWiderscreenPatchHandle Register(PatchRequest request);
}
