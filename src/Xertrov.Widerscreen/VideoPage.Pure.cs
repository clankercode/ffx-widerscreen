// Pure logic for the Video-page guard (fix group "videopage"): which entry of the game's display-mode list the Esc
// menu's Video page should select when the game's Resolution setting is not in that list.
//
// The game's bug (FFX.exe build 25501027; ff33 research/ffx/2026-12-02-widerscreen-crash409.md):
// FFEscMenu_buildResolutionList 0x006fedf0 sets the selected index (menu +0xd8) only when a listed mode equals the
// Resolution setting; with no match it stays -1. FFEscMenu_initializeVideoSettingPage 0x006fcca0 then formats
// "%dx%d" of list[-1] (28 bytes of heap before the list) into a 12-byte stack buffer (sprintf at 0x006fccfd, buffer
// ebp-0x1c, /GS cookie at ebp-0x10). Long junk numbers overrun the cookie and the game exits with 0xC0000409.
// The page tests only that the list pointer (+0xdc) is non-null, never the count, and the list is allocated even for 0
// modes: an empty list with index -1 is formatted too. It also formats every entry into 10-byte heap slots
// (operator_new(count * 10)), so an entry longer than 9 characters overruns the heap whichever entry is selected. With
// nothing safe to format, the hook gives the call a one-entry stand-in list (the game's Resolution) and restores the
// game's list and count afterwards.

namespace Xertrov.Widerscreen;

/// <summary>A display mode as the Video page lists it (the first two dwords of the game's 0x1c-byte entries).</summary>
internal readonly record struct ModeSize(int Width, int Height);

internal static class VideoPage {
    /// <summary>The longest "%dx%d" text that fits the game's 12-byte stack buffer for the selected entry (11 characters
    ///     plus the NUL).</summary>
    public const int TEXT_MAX = 11;

    /// <summary>The longest "%dx%d" text that fits one of the game's 10-byte heap slots, one per listed entry (9 characters
    ///     plus the NUL). Every entry is formatted into one, so this is the limit for a list.</summary>
    public const int SLOT_TEXT_MAX = 9;

    /// <summary>True when <paramref name="selected"/> is a valid index into a list of <paramref name="count"/>.</summary>
    public static bool IsValid(int selected, int count) => count > 0 && selected >= 0 && selected < count;

    /// <summary>True when the game can format <paramref name="m"/> into its buffers (a 10-byte heap slot, and the 12-byte
    ///     stack buffer when selected) without overrunning them.</summary>
    public static bool Fits(ModeSize m) => Text(m).Length <= SLOT_TEXT_MAX;

    /// <summary>The one entry the guard lists when no listed mode is safe to format: the game's Resolution, each side
    ///     clamped to 0..9999 so its text always fits.</summary>
    public static ModeSize StandIn(int w, int h) => new(Math.Clamp(w, 0, 9999), Math.Clamp(h, 0, 9999));

    /// <summary>
    ///     The index the page should select: <paramref name="selected"/> when it is already valid; otherwise the listed
    ///     mode equal to the wanted size, else the one nearest to it (smallest |dw| + |dh|; ties go to the larger mode,
    ///     so a wide size picks the widest listed one), or -1 for an empty list. -1 is not safe: the game tests only
    ///     that the list pointer is non-null, and it allocates the list even for 0 modes, so the caller must keep the
    ///     game from formatting the row (<see cref="SafeIndex"/>).
    /// </summary>
    public static int GuardIndex(int selected, IReadOnlyList<ModeSize> modes, int want_w, int want_h) {
        if (IsValid(selected, modes.Count)) { return selected; }
        return Nearest(modes, want_w, want_h);
    }

    /// <summary>
    ///     The index the game may format: <see cref="GuardIndex"/>'s choice, or -1 when nothing is safe to format: no
    ///     modes, or an entry whose text does not fit (<see cref="Fits"/>; the 0xCDCDCDCD of an unfilled list on a failed
    ///     re-enumeration is 21 characters). The page formats every entry, so one such entry overruns the heap even when
    ///     another is selected. On -1 the caller gives the page a one-entry <see cref="StandIn"/> list for the call.
    /// </summary>
    public static int SafeIndex(int selected, IReadOnlyList<ModeSize> modes, int want_w, int want_h) {
        for (int i = 0; i < modes.Count; i++) { if (!Fits(modes[i])) { return -1; } }
        return GuardIndex(selected, modes, want_w, want_h);
    }

    private static int Nearest(IReadOnlyList<ModeSize> modes, int want_w, int want_h) {
        int best = -1;
        long best_d = long.MaxValue;
        for (int i = 0; i < modes.Count; i++) {
            ModeSize m = modes[i];
            long d = Math.Abs((long)m.Width - want_w) + Math.Abs((long)m.Height - want_h);
            bool larger = best >= 0 && (long)m.Width * m.Height > (long)modes[best].Width * modes[best].Height;
            if (d < best_d || (d == best_d && larger)) { best = i; best_d = d; }
        }
        return best;
    }

    /// <summary>The text the game formats for a mode ("%dx%d").</summary>
    public static string Text(ModeSize m) => $"{m.Width}x{m.Height}";

    /// <summary>The game's Resolution word (g_Settings +4): width in the high 16 bits, height in the low 16 (signed, as
    ///     FFEscMenu_buildResolutionList compares them).</summary>
    public static (int Width, int Height) SplitResolution(int word) => (word >> 16, (short)word);
}
