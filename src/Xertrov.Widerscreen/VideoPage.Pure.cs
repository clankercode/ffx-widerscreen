// Pure logic for the Video-page guard (fix group "videopage"): which entry of the game's display-mode list the Esc
// menu's Video page should select when the game's Resolution setting is not in that list.
//
// The game's bug (FFX.exe build 25501027; ff33 research/ffx/2026-12-02-widerscreen-crash409.md):
// FFEscMenu_buildResolutionList 0x006fedf0 sets the selected index (menu +0xd8) only when a listed mode equals the
// Resolution setting; with no match it stays -1. FFEscMenu_initializeVideoSettingPage 0x006fcca0 then formats
// "%dx%d" of list[-1] (28 bytes of heap before the list) into a 12-byte stack buffer (sprintf at 0x006fccfd, buffer
// ebp-0x1c, /GS cookie at ebp-0x10). Long junk numbers overrun the cookie and the game exits with 0xC0000409.

namespace Xertrov.Widerscreen;

/// <summary>A display mode as the Video page lists it (the first two dwords of the game's 0x1c-byte entries).</summary>
internal readonly record struct ModeSize(int Width, int Height);

internal static class VideoPage {
    /// <summary>The longest "%dx%d" text that fits the game's 12-byte buffer (11 characters plus the NUL).</summary>
    public const int TEXT_MAX = 11;

    /// <summary>True when <paramref name="selected"/> is a valid index into a list of <paramref name="count"/>.</summary>
    public static bool IsValid(int selected, int count) => count > 0 && selected >= 0 && selected < count;

    /// <summary>
    ///     The index the page should select: <paramref name="selected"/> when it is already valid; otherwise the listed
    ///     mode equal to the wanted size, else the one nearest to it (smallest |dw| + |dh|; ties go to the larger mode,
    ///     so a wide size picks the widest listed one), or -1 for an empty list (nothing to fix: the game skips the
    ///     resolution row when the list is null, and an empty list is never formatted).
    /// </summary>
    public static int GuardIndex(int selected, IReadOnlyList<ModeSize> modes, int want_w, int want_h) {
        if (IsValid(selected, modes.Count)) { return selected; }
        if (modes.Count == 0) { return -1; }
        int best = 0;
        long best_d = long.MaxValue;
        for (int i = 0; i < modes.Count; i++) {
            ModeSize m = modes[i];
            long d = Math.Abs((long)m.Width - want_w) + Math.Abs((long)m.Height - want_h);
            ModeSize b = modes[best];
            bool larger = (long)m.Width * m.Height > (long)b.Width * b.Height;
            if (d < best_d || (d == best_d && larger)) { best = i; best_d = d; }
        }
        return best;
    }

    /// <summary>The text the game formats for a mode ("%dx%d"); used by tests to check it fits the buffer.</summary>
    public static string Text(ModeSize m) => $"{m.Width}x{m.Height}";

    /// <summary>The game's Resolution word (g_Settings +4): width in the high 16 bits, height in the low 16 (signed, as
    ///     FFEscMenu_buildResolutionList compares them).</summary>
    public static (int Width, int Height) SplitResolution(int word) => (word >> 16, (short)word);
}
