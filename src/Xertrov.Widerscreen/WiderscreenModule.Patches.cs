// Runtime patches, the module side (step 7 item 7, design 2.6): FFX.exe's memory behind the registry's pure logic,
// widerscreen's own seven sites reserved at start, and the consumer registration. The writers themselves stay where
// they were (WiderscreenModule.Ui.cs, set_output_aspect) and go through their CodePatch objects.

using System.Runtime.InteropServices;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule : IWiderscreenPatches, IPatchLog {
    /// <summary>Steam build 25501027's FFX.exe: the PE header's SizeOfImage, the fallback when the header does not
    ///     read (0x237d000, read from the installed executable).</summary>
    private const uint FFX_IMAGE_SIZE = 0x237D000;

    private volatile PatchRegistry? _registry;
    private readonly object _registry_gate = new();       // held only while the registry is being made
    private bool _patches_logged;

    // widerscreen's own sites (WsPatches): each writer checks and writes through its CodePatch
    private CodePatch _cp_counter = null!, _cp_popup = null!, _cp_counter_y = null!, _cp_popup_y = null!,
                      _cp_bar = null!, _cp_dream = null!, _cp_slot = null!;

    /// <summary>Before any hook can run: the registry with widerscreen's own sites reserved (nothing written).</summary>
    private void init_patches() => patches();

    /// <summary>The registry, made on first use. That is widerscreen's own <see cref="init"/> as a rule, but a
    ///     consumer listed before widerscreen may come first from its init (Fahrenheit constructs every module before
    ///     any init runs, so the handle already works there), and it must find the same seven sites whoever asks
    ///     first: listing, <see cref="Find"/> and <see cref="Register"/> all come here. Nothing here needs
    ///     widerscreen's init; it only reads the image's header to learn its size. Any thread: the gate is taken once,
    ///     while the registry is made, and never on the game thread's path afterwards.</summary>
    private PatchRegistry patches() {
        PatchRegistry? registry = _registry;
        if (registry != null) { return registry; }
        lock (_registry_gate) {
            if (_registry != null) { return _registry; }
            registry = new PatchRegistry(new GamePatchMemory(), this);
            if (is_ffx2) {
                _cp_dream = registry.Reserve(WsPatches.Ffx2DreamAlphas);
            } else {
                _cp_counter = registry.Reserve(WsPatches.DamageCounter);
                _cp_popup = registry.Reserve(WsPatches.DamagePopup);
                _cp_counter_y = registry.Reserve(WsPatches.DamageCounterY);
                _cp_popup_y = registry.Reserve(WsPatches.DamagePopupY);
                _cp_bar = registry.Reserve(WsPatches.LimitBar);
                _cp_dream = registry.Reserve(WsPatches.DreamAlphas);
                _cp_slot = registry.Reserve(WsPatches.OutputAspect);
            }
            _registry = registry;                          // published whole
            return registry;
        }
    }

    // ---- IWiderscreenPatches ----

    public IReadOnlyList<PatchInfo> Patches => patches().Patches;
    public PatchInfo? Find(uint address, int length = 1) => patches().Find(address, length);

    public IWiderscreenPatchHandle Register(PatchRequest request) => patches().Register(request);

    void IPatchLog.Info(string line) => _logger.Info(line);
    void IPatchLog.Error(string line) => _logger.Error(line);

    /// <summary>One log line with every registered patch, on the first game update.</summary>
    private void log_patches_once() {
        if (_patches_logged) { return; }
        _patches_logged = true;
        IReadOnlyList<PatchInfo> all = patches().Patches;                 // one snapshot, read twice below
        _logger.Info($"patches ({all.Count}): " + string.Join("; ", all.Select(p => $"{p.Id} (owner {p.Owner}) at 0x{p.Address:x8} {p.Status}")));
    }

    // ---- the memory ----

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old_protect);
    [DllImport("kernel32.dll")] private static extern bool FlushInstructionCache(nint process, nint address, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    private const uint PAGE_EXECUTE_READWRITE = 0x40;

    /// <summary>FFX.exe's image for the patch registry: reads and writes at virtual addresses (image base
    ///     0x400000). A write makes its range writable for the moment without taking away execute access, writes, puts the
    ///     protection back and, for code, flushes the instruction cache.</summary>
    private sealed unsafe class GamePatchMemory : IPatchMemory {
        public uint ImageBase => WsPatches.IMAGE_BASE;
        public uint ImageSize { get; }

        public GamePatchMemory() {
            uint size = 0;
            try {
                byte* image = (byte*)FhUtil.ptr_at<byte>(0);
                int lfanew = *(int*)(image + 0x3C);                        // DOS header: the PE header's offset
                if (lfanew > 0 && lfanew < 0x1000 && *(uint*)(image + lfanew) == 0x00004550u) {   // "PE\0\0"
                    size = *(uint*)(image + lfanew + 24 + 56);             // optional header: SizeOfImage
                }
            } catch (Exception) { /* the fallback below */ }
            ImageSize = size is > 0x100000 and < 0x80000000 ? size : (is_ffx2 ? FFX2_IMAGE_SIZE : FFX_IMAGE_SIZE);
        }

        private static byte* At(uint address) => (byte*)FhUtil.ptr_at<byte>(unchecked((nint)(address - WsPatches.IMAGE_BASE)));

        public byte[] Read(uint address, int length) => new ReadOnlySpan<byte>(At(address), length).ToArray();

        public bool Matches(uint address, ReadOnlySpan<byte> bytes) =>
            new ReadOnlySpan<byte>(At(address), bytes.Length).SequenceEqual(bytes);

        public bool WriteOutputAspect(ReadOnlySpan<byte> bytes) {
            // This aligned f32 lives in the game's already writable .data, where the old writer used a plain store.
            *(int*)At(WsPatches.OutputAspect.Address) = MemoryMarshal.Read<int>(bytes);
            return true;
        }

        public bool Write(uint address, ReadOnlySpan<byte> bytes, PatchKind kind) {
            nint at = (nint)At(address);
            // VirtualProtect reports only the first page's protection. A patch is at most 4096 bytes;
            // split at the OS page boundary so a second page with different protection gets its own restore.
            int page = Environment.SystemPageSize;
            nuint first = (nuint)Math.Min(bytes.Length, page - (int)((nuint)at % (uint)page));
            nuint second = (nuint)bytes.Length - first;
            nint boundary = at + (nint)first;
            if (!VirtualProtect(at, first, PAGE_EXECUTE_READWRITE, out uint old)) { return false; }
            uint old_second = 0;
            if (second != 0 && !VirtualProtect(boundary, second, PAGE_EXECUTE_READWRITE, out old_second)) {
                VirtualProtect(at, first, old, out _);
                return false;
            }
            bytes.CopyTo(new Span<byte>((void*)at, bytes.Length));
            if (second != 0) { VirtualProtect(boundary, second, old_second, out _); }
            VirtualProtect(at, first, old, out _);
            if (kind == PatchKind.Code) { FlushInstructionCache(GetCurrentProcess(), at, (nuint)bytes.Length); }
            return true;
        }
    }
}
