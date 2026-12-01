using Xunit;

namespace Xertrov.Widerscreen.Tests;

public class VideoPageTests {
    // A typical 16:10/16:9 monitor list, sorted as FFEscMenu_buildResolutionList leaves it: the first 33 entries of the
    // 42 seen live on the tmc virtual display (instance 25, 2026-12-02). The live tail past 1920x1200, up to 5200x1600 at
    // index 41, is not reproduced here; every size in this list is smaller than 5120x1440.
    private static readonly ModeSize[] Live = [
        new(320, 200), new(320, 240), new(640, 350), new(640, 400), new(640, 480), new(720, 400), new(720, 480),
        new(768, 480), new(800, 500), new(800, 600), new(864, 486), new(928, 580), new(960, 540), new(960, 600),
        new(1024, 576), new(1024, 768), new(1152, 720), new(1152, 864), new(1280, 720), new(1280, 800),
        new(1280, 960), new(1280, 1024), new(1368, 768), new(1400, 1050), new(1440, 900), new(1440, 960),
        new(1440, 1080), new(1600, 900), new(1600, 1200), new(1680, 1050), new(1920, 800), new(1920, 1080),
        new(1920, 1200),
    ];

    // indexes in Live
    private const int I_1280x720 = 18, I_1920x800 = 30, I_1920x1080 = 31, I_1920x1200 = 32;

    [Fact]
    public void the_index_constants_match_the_list() {
        Assert.Equal(33, Live.Length);
        Assert.Equal(new ModeSize(1280, 720), Live[I_1280x720]);
        Assert.Equal(new ModeSize(1920, 800), Live[I_1920x800]);
        Assert.Equal(new ModeSize(1920, 1080), Live[I_1920x1080]);
        Assert.Equal(new ModeSize(1920, 1200), Live[I_1920x1200]);
    }

    [Fact]
    public void the_valid_range_is_zero_to_count_minus_one() {
        Assert.True(VideoPage.IsValid(0, Live.Length));
        Assert.True(VideoPage.IsValid(Live.Length - 1, Live.Length));
        Assert.False(VideoPage.IsValid(Live.Length, Live.Length));
        Assert.False(VideoPage.IsValid(-1, 5));
        Assert.False(VideoPage.IsValid(0, 0));
        Assert.False(VideoPage.IsValid(int.MaxValue, Live.Length));
        Assert.False(VideoPage.IsValid(int.MinValue, Live.Length));
    }

    [Fact]
    public void a_valid_index_is_kept() {
        Assert.Equal(31, VideoPage.GuardIndex(31, Live, 5120, 1440));
        Assert.Equal(0, VideoPage.GuardIndex(0, Live, 1920, 1080));
    }

    [Fact]
    public void minus_one_with_a_size_larger_than_every_mode_picks_the_largest() {
        Assert.Equal(I_1920x1200, VideoPage.GuardIndex(-1, Live, 5120, 1440));
    }

    [Fact]
    public void minus_one_with_an_unlisted_size_picks_the_nearest_mode() {
        // 2560x1080 is nearest 1920x1080 (|640| + 0) before 1920x1200 (640 + 120)
        Assert.Equal(I_1920x1080, VideoPage.GuardIndex(-1, Live, 2560, 1080));
        // the live tail: 5120x1440 on the tmc virtual display picked 5200x1600 (index 41 of 42)
        ModeSize[] tail = [.. Live, new(2560, 1440), new(3840, 2160), new(5200, 1600)];
        Assert.Equal(tail.Length - 1, VideoPage.GuardIndex(-1, tail, 5120, 1440));
    }

    [Fact]
    public void an_exact_match_wins() {
        Assert.Equal(I_1280x720, VideoPage.GuardIndex(-1, Live, 1280, 720));
    }

    [Fact]
    public void indexes_past_either_end_are_replaced_by_the_nearest_mode() {
        // count itself (a rebuild with a shorter list) is out of range and is replaced, never kept
        Assert.Equal(I_1920x1080, VideoPage.GuardIndex(Live.Length, Live, 1920, 1080));
        Assert.Equal(I_1920x1080, VideoPage.GuardIndex(Live.Length, Live, 2560, 1080));
        Assert.Equal(I_1920x800, VideoPage.GuardIndex(int.MinValue, Live, 1920, 800));
        Assert.Equal(0, VideoPage.GuardIndex(int.MaxValue, Live, 0, 0));
    }

    [Fact]
    public void ties_go_to_the_larger_mode() {
        ModeSize[] modes = [new(1000, 500), new(1200, 700)];
        // |1100-1000| + |600-500| = 200 = |1100-1200| + |600-700|
        Assert.Equal(1, VideoPage.GuardIndex(-1, modes, 1100, 600));
    }

    [Fact]
    public void an_empty_list_has_nothing_safe_to_select() {
        // the game allocates the list even for 0 modes and formats list[-1] anyway: -1 means "give the page a stand-in"
        Assert.Equal(-1, VideoPage.GuardIndex(-1, [], 5120, 1440));
        Assert.Equal(-1, VideoPage.SafeIndex(-1, [], 5120, 1440));
        Assert.Equal(-1, VideoPage.SafeIndex(0, [], 5120, 1440));
    }

    [Fact]
    public void a_list_with_an_unformattable_entry_is_not_safe() {
        // an unfilled list from a failed re-enumeration (0xCDCDCDCD, deduplicated to one entry), and one bad entry
        // among good ones: the page formats every entry into a 10-byte slot, so neither is safe whatever is selected
        int cd = unchecked((int)0xCDCDCDCD);
        Assert.Equal(-1, VideoPage.SafeIndex(0, [new(cd, cd)], 5120, 1440));
        Assert.Equal(-1, VideoPage.SafeIndex(0, [new(1920, 1080), new(cd, cd)], 1920, 1080));
        Assert.Equal(-1, VideoPage.SafeIndex(0, [new(1920, 1080), new(10000, 1080)], 1920, 1080));
    }

    [Fact]
    public void a_safe_list_gets_the_guarded_index() {
        Assert.Equal(I_1920x1200, VideoPage.SafeIndex(-1, Live, 5120, 1440));
        Assert.Equal(I_1920x800, VideoPage.SafeIndex(I_1920x800, Live, 5120, 1440));
        Assert.Equal(I_1920x1080, VideoPage.SafeIndex(Live.Length, Live, 1920, 1080));
    }

    [Fact]
    public void the_stand_in_is_the_resolution_and_always_fits() {
        Assert.Equal(new ModeSize(5120, 1440), VideoPage.StandIn(5120, 1440));
        Assert.Equal(new ModeSize(9999, 0), VideoPage.StandIn(65535, -1));
        Assert.True(VideoPage.Fits(VideoPage.StandIn(int.MaxValue, int.MinValue)));
    }

    [Fact]
    public void every_listed_mode_fits_the_games_buffer() {
        foreach (ModeSize m in Live) { Assert.True(VideoPage.Fits(m), VideoPage.Text(m)); }
        // the largest size the mod can render at still fits a 10-byte slot (9 characters)
        Assert.True(VideoPage.Fits(new(WsConfig.SIZE_MAX, WsConfig.SIZE_MAX)));
        Assert.False(VideoPage.Fits(new(10000, 1000)));
        Assert.True(VideoPage.SLOT_TEXT_MAX < VideoPage.TEXT_MAX);
    }

    [Fact]
    public void the_junk_seen_live_would_not_fit() {
        // list[-1] on the boot that crashed (D-6): 21 bytes with the NUL into the 12-byte buffer
        Assert.True(VideoPage.Text(new(1852121189, 779709797)).Length > VideoPage.TEXT_MAX);
    }

    [Fact]
    public void the_resolution_word_splits_like_the_game() {
        Assert.Equal((5120, 1440), VideoPage.SplitResolution((5120 << 16) | 1440));
        Assert.Equal((1920, 1080), VideoPage.SplitResolution((1920 << 16) | 1080));
    }

    [Fact]
    public void the_setting_is_on_by_default_and_can_be_switched_off() {
        Assert.True(WsConfig.Default.FixVideoPage);
        Assert.True(WsConfig.From(0, 0, 0, 1, 21, 9, 0, true, false).FixVideoPage);
        Assert.False(WsConfig.From(1, 0, 0, 1, 21, 9, 0, true, false, fix_videopage: false).FixVideoPage);
    }
}
