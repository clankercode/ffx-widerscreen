using Xunit;
using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen.Tests;

public sealed class WindowResizeTests {
    [Theory]
    [InlineData(true, true, false, 0x16ca0000u, true)]
    [InlineData(true, true, false, 0x16cf0000u, true)]
    [InlineData(true, true, false, 0x96000000u, false)]
    [InlineData(true, true, false, 0x56ca0000u, false)]
    [InlineData(true, true, true, 0x16ca0000u, false)]
    [InlineData(false, true, false, 0x16ca0000u, false)]
    [InlineData(true, false, false, 0x16ca0000u, false)]
    public void Only_owned_windowed_mode_gets_resize_controls(bool full, bool fix, bool hosted, uint style, bool enabled) =>
        Assert.Equal(enabled, WindowResizePolicy.Enabled(full, fix, hosted, style));

    [Fact]
    public void Tracking_limits_include_nonclient_pixels() {
        var chrome = new SizeI(16, 39);
        Assert.Equal(new SizeI(656, 399), WindowResizePolicy.TrackSize(WindowResizePolicy.MinClient, chrome));
        Assert.Equal(new SizeI(8208, 8231), WindowResizePolicy.TrackSize(WindowResizePolicy.MaxClient, chrome));
    }

    [Fact]
    public void Take_uses_only_the_latest_size_and_consumes_it() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(1600, 900));
        pending.Offer(new SizeI(2560, 1080));
        Assert.True(pending.TryTake(new SizeI(1280, 720), out SizeI size));
        Assert.Equal(new SizeI(2560, 1080), size);
        Assert.False(pending.TryTake(new SizeI(1280, 720), out _));
    }

    [Fact]
    public void Invalid_messages_never_reach_the_renderer() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(1600, 1200));
        pending.Offer(SizeI.Zero);
        pending.Offer(new SizeI(8193, 1000));
        Assert.True(pending.TryTake(new SizeI(1280, 720), out SizeI size));
        Assert.Equal(new SizeI(1600, 1200), size);
    }

    [Fact]
    public void Drag_back_before_next_frame_needs_no_resize() {
        var pending = new PendingWindowSize();
        pending.Offer(new SizeI(2560, 1080));
        pending.Offer(new SizeI(1280, 720));
        Assert.False(pending.TryTake(new SizeI(1280, 720), out _));
    }

    [Theory]
    [InlineData(true, 3440, 1440)]
    [InlineData(false, 1600, 900)]
    public void Only_a_mode_switch_discards_the_staged_restore_size(bool switched, int w, int h) {
        var pending = new PendingWindowSize();
        pending.Offer(new(1600, 900)); // WM_SIZE from SW_RESTORE, before applyScreenMode
        SizeI current = new(3440, 1440);
        pending.Reconcile(switched, current, current); // game WndProc already updated the app size
        Assert.True(pending.TryTake(new(3400, 1390), out SizeI size));
        Assert.Equal(new SizeI(w, h), size);
    }

    [Fact]
    public void Mode_switch_drops_the_staged_size_even_when_client_cannot_be_polled() {
        var pending = new PendingWindowSize();
        pending.Offer(new(1600, 900));
        pending.Reconcile(true, SizeI.Zero, SizeI.Zero);
        Assert.True(pending.IsEmpty);
    }

    [Theory]
    [InlineData(0x96000000u, false, 1600, 900)] // borderless
    [InlineData(0x16cf0000u, true, 1600, 900)]  // maximized windowed
    [InlineData(0x16cf0000u, false, 3440, 1440)]
    public void Only_an_unmaximized_windowed_commit_updates_the_normal_size(uint style, bool zoomed, int w, int h) =>
        Assert.Equal(new SizeI(w, h), WindowResizePolicy.NormalAfterCommit(new(1600, 900), new(3440, 1440), style, zoomed));

    [Fact]
    public void Policy_uses_next_size_when_crossing_aspect_threshold() {
        var scene = new PolicyInputs(SceneKind.Scene3D, false, false, false);
        var old = new SizeI(2560, 1080);
        var next = new SizeI(1600, 1200);
        Assert.Equal(PolicyKind.Tall, PolicyDecision.Decide(WsConfig.Default,
            WindowResizePolicy.PolicySize(old, next), scene, true).Kind);
        Assert.Equal(PolicyKind.Wide, PolicyDecision.Decide(WsConfig.Default,
            WindowResizePolicy.PolicySize(next, old), scene, true).Kind);
        Assert.Equal(PolicyKind.Wide, PolicyDecision.Decide(WsConfig.Default,
            WindowResizePolicy.PolicySize(old, SizeI.Zero), scene, true).Kind);
    }

    // DisplayModeAction is internal (step 7: no public type outside the API), and a public theory's data cannot name it:
    // the expected action is "does the game get its own pick?" (false = redirect to the override)
    public static TheoryData<string, SizeI, SizeI, SizeI, bool, SizeI, bool> PagePicks => new() {
        // case, pick, render override, manual (session) size, applies the pick, size the game gets, drops the session
        { "no override, after a manual resize", new SizeI(1920, 1080), SizeI.Zero, new SizeI(2000, 1000),
          true, new SizeI(1920, 1080), true },
        { "render override", new SizeI(1920, 1080), new SizeI(2560, 1080), SizeI.Zero,
          false, new SizeI(2560, 1080), false },
        { "render override, after a manual resize", new SizeI(1920, 1080), new SizeI(2560, 1080), new SizeI(2000, 1000),
          false, new SizeI(2560, 1080), true },
        { "no override, no manual resize", new SizeI(1920, 1080), SizeI.Zero, SizeI.Zero,
          true, new SizeI(1920, 1080), false },
        { "pick equal to the override", new SizeI(2560, 1080), new SizeI(2560, 1080), SizeI.Zero,
          true, new SizeI(2560, 1080), false },
    };

    [Theory]
    [MemberData(nameof(PagePicks))]
    public void A_Video_page_pick_is_never_dropped(string reason, SizeI pick, SizeI render_override, SizeI session,
                                                   bool applies_pick, SizeI size, bool drops_session) {
        DisplayModePlan plan = DisplayModePolicy.Decide(pick, render_override, session);
        Assert.True(applies_pick == (plan.Action == DisplayModeAction.Apply), $"{reason}: {plan.Action}");
        Assert.True(size == plan.Size, $"{reason}: {plan.Size}");
        Assert.True(drops_session == plan.DropsSession, $"{reason}: drops session {plan.DropsSession}");
    }

    [Fact]
    public void Every_page_pick_logs_one_line() {
        SizeI manual = new(2000, 1000);
        string applied = DisplayModePolicy.Log(DisplayModePolicy.Decide(new(1920, 1080), SizeI.Zero, manual), new(1920, 1080), manual);
        Assert.Equal("resolution: Video page asked for 1920x1080; the game's own resize path runs; the manual window size 2000x1000 is dropped", applied);
        string kept = DisplayModePolicy.Log(DisplayModePolicy.Decide(new(1920, 1080), new(2560, 1080), SizeI.Zero), new(1920, 1080), SizeI.Zero);
        Assert.Equal("resolution: Video page asked for 1920x1080; keeping 2560x1080", kept);      // step 2's line, unchanged
        string plain = DisplayModePolicy.Log(DisplayModePolicy.Decide(new(1920, 1080), SizeI.Zero, SizeI.Zero), new(1920, 1080), SizeI.Zero);
        Assert.Equal("resolution: Video page asked for 1920x1080; the game's own resize path runs", plain);
    }

    [Fact]
    public void Only_a_dragged_size_becomes_the_session_size() {
        var session = new SizeI(2000, 1000);
        // a drag: the new client size is the manual size from now on
        Assert.Equal(new SizeI(1600, 900), DisplayModePolicy.SessionAfterCommit(session, new(1600, 900), session, game_asked: false));
        // the game asked for this size (a screen-mode change back to the session size, a Video-page pick): it stands
        Assert.Equal(session, DisplayModePolicy.SessionAfterCommit(session, new(1920, 1080), session, game_asked: true));
        // fullscreen to windowed with an override and no manual size: nothing is pinned, the window is the override
        Assert.Equal(SizeI.Zero, DisplayModePolicy.SessionAfterCommit(SizeI.Zero, new(2560, 1080), new(3840, 2160), game_asked: true));
        // the size did not change: nothing new
        Assert.Equal(session, DisplayModePolicy.SessionAfterCommit(session, session, session, game_asked: false));
    }
}

public sealed class RememberedWindowTests {
    [Theory]
    [InlineData(-1800, 90, 800, 600, -1800, 90)] // a visible negative-origin window stays put
    [InlineData(-100, 740, 800, 600, -800, 440)] // bring a partially off-screen window fully back
    [InlineData(-100, 740, 2000, 1200, -1920, 40)] // oversized: keep the title bar accessible
    public void restore_clamps_the_outer_origin_to_the_monitor_work_area(int x, int y, int w, int h, int expectedX, int expectedY) =>
        Assert.Equal((expectedX, expectedY), WindowResizePolicy.ClampOrigin(x, y, new(-1920, 40, 1920, 1000), new(w, h)));

    [Fact]
    public void a_resolution_pick_or_changed_render_settings_clear_saved_size() {
        var saved = new RememberedWindow(new(2000, 1000), true);
        Assert.Equal(saved, saved.ForRenderSettings(new(0, 1080), new(0, 1080)));
        Assert.Equal(default, saved.ForRenderSettings(new(0, 1080), new(2560, 1080)));
        Assert.Equal(default, saved.AfterResolutionPick());
    }

    [Fact]
    public void only_a_real_windowed_resize_changes_the_saved_size() {
        var saved = new RememberedWindow(new(2000, 1000), false);
        Assert.Equal(saved, saved.Observe(new(1920, 1080), maximized: false, gameAsked: true));
        Assert.Equal(saved, saved.Observe(new(639, 359), maximized: false, gameAsked: false));
        Assert.Equal(saved, saved.Observe(SizeI.Zero, maximized: false, gameAsked: false));
        Assert.Equal(new RememberedWindow(new(2560, 1080), false), saved.Observe(new(2560, 1080), maximized: false, gameAsked: false));
    }

    [Fact]
    public void maximizing_retains_the_normal_client_size() {
        var saved = new RememberedWindow(new(2000, 1000), false);
        Assert.Equal(saved with { Maximized = true }, saved.Observe(new(3200, 1400), maximized: true, gameAsked: false));
        Assert.Equal(new RememberedWindow(new(1920, 1080), true), default(RememberedWindow)
            .Observe(new(3200, 1400), maximized: true, gameAsked: false, previousNormal: new(1920, 1080)));
    }

    [Fact]
    public void startup_prefers_saved_window_size_and_clamps_to_available_client_area() {
        var saved = new RememberedWindow(new(3000, 1200), true);
        Assert.Equal(new RememberedWindow(new(1984, 1161), true), saved.Start(true, true, new(2000, 1200), new(16, 39)));
        Assert.Equal(default, saved.Start(false, true, new(2000, 1200), new(16, 39)));
        Assert.Equal(default, saved.Start(true, false, new(2000, 1200), new(16, 39)));
        Assert.Equal(default, saved.Start(true, true, new(500, 300), new(16, 39)));
    }
}

public sealed class AltEnterTests {
    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(0, 1, 1)]
    [InlineData(0, 2, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 2, null)]
    public void toggles_the_last_nonwindowed_mode(int current, int last, int? next) =>
        Assert.Equal(next, AltEnterPolicy.Next(current, last, enabled: true, busy: false));

    [Theory]
    [InlineData(0, true, true, true, 1600, 900)]
    [InlineData(0, false, true, true, 2560, 1080)]
    [InlineData(0, false, false, true, 1920, 1080)]
    [InlineData(1, true, false, true, 3440, 1440)]
    [InlineData(2, true, false, true, 3440, 1440)]
    [InlineData(1, true, true, true, 2560, 1080)]
    [InlineData(2, true, true, true, 2560, 1080)]
    [InlineData(1, true, false, false, 1920, 1080)]
    [InlineData(2, false, false, false, 1920, 1080)]
    public void chooses_restore_or_override_then_monitor_for_nonwindowed(int target, bool restore, bool explicitSize,
        bool monitor, int width, int height) =>
        Assert.Equal(new SizeI(width, height), AltEnterPolicy.RequestedSize(target, restore ? new(1600, 900) : default,
            explicitSize ? new(2560, 1080) : default, monitor ? new(3440, 1440) : default, new(1920, 1080)));

    [Theory]
    [InlineData(1, 32768, 1440)]
    [InlineData(2, 3440, 0)]
    public void unrepresentable_monitor_sizes_fall_back_to_the_game(int target, int width, int height) =>
        Assert.Equal(new SizeI(1600, 900), AltEnterPolicy.RequestedSize(target, default, default,
            new(width, height), new(1600, 900)));

    [Theory]
    [InlineData(1, 2, 3, 1)]
    [InlineData(2, 2, 3, 3)]
    [InlineData(2, 2, 0, 2)]
    [InlineData(2, 0, 0, 1)]
    [InlineData(2, 0, 3, 3)]
    public void exclusive_uses_primary_and_borderless_prefers_the_windowed_monitor(int target,
        int windowMonitor, int rememberedMonitor, int expected) =>
        Assert.Equal((nint)expected, AltEnterPolicy.TargetMonitor(target, 1, windowMonitor, rememberedMonitor));

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(2, 1, 2)]
    public void startup_or_departure_records_the_actual_nonwindowed_mode(int active, int saved, int expected) {
        int learned = AltEnterPolicy.Remember(active, saved);
        Assert.Equal(expected, learned);
        Assert.Equal(expected, AltEnterPolicy.Next(0, learned, true, false));
    }

    [Fact]
    public void disabled_and_busy_shortcuts_do_not_switch() {
        Assert.Null(AltEnterPolicy.Next(0, 1, enabled: false, busy: false));
        Assert.Null(AltEnterPolicy.Next(0, 1, enabled: true, busy: true));
    }

    [Theory]
    [InlineData(0x104, 13, 0x20000000u, true, true)]
    [InlineData(0x104, 13, 0x60000000u, true, false)]
    [InlineData(0x104, 13, 0u, false, false)]
    [InlineData(0x100, 13, 0x20000000u, false, false)]
    [InlineData(0x104, 65, 0x20000000u, false, false)]
    public void only_the_fresh_alt_return_message_queues(uint message, uint key, uint flags, bool chord, bool queues) {
        Assert.Equal(chord, AltEnterPolicy.IsChord(message, key, flags));
        Assert.Equal(queues, AltEnterPolicy.IsChord(message, key, flags) && AltEnterPolicy.IsFirstPress(flags));
    }

    [Theory]
    [InlineData(0x106, 13, 0x20000000u, true)]
    [InlineData(0x106, 13, 0u, false)]
    [InlineData(0x106, 65, 0x20000000u, false)]
    [InlineData(0x104, 13, 0x20000000u, false)]
    [InlineData(0x102, 13, 0x20000000u, false)]
    public void only_the_alt_return_char_message_is_consumed(uint message, uint key, uint flags, bool chordChar) {
        Assert.Equal(chordChar, AltEnterPolicy.IsChordChar(message, key, flags));
    }

    [Theory]
    [InlineData(0x100, 0x7A, 0u, false, true, true)]
    [InlineData(0x100, 0x7A, 0x40000000u, false, true, false)]
    [InlineData(0x100, 0x7A, 0u, true, false, false)]
    [InlineData(0x104, 0x7A, 0x20000000u, false, false, false)]
    [InlineData(0x101, 0x7A, 0u, false, false, false)]
    [InlineData(0x100, 0x79, 0u, false, false, false)]
    [InlineData(0x100, 0x7B, 0u, false, false, false)]
    [InlineData(0x100, 13, 0u, false, false, false)]
    public void only_the_fresh_unmodified_f11_message_queues(uint message, uint key, uint flags, bool modifiers,
        bool f11, bool queues) {
        Assert.Equal(f11, AltEnterPolicy.IsF11(message, key, modifiers));
        Assert.Equal(f11, AltEnterPolicy.IsToggle(message, key, flags, modifiers));
        Assert.Equal(queues, AltEnterPolicy.IsF11(message, key, modifiers) && AltEnterPolicy.IsFirstPress(flags));
    }

    [Theory]
    [InlineData(0x104, 13, 0x20000000u, true, true)]
    [InlineData(0x104, 13, 0x20000000u, false, true)]
    [InlineData(0x100, 0x7A, 0u, false, true)]
    [InlineData(0x100, 0x7A, 0u, true, false)]
    public void toggle_accepts_alt_enter_or_unmodified_f11(uint message, uint key, uint flags, bool modifiers,
        bool expected) =>
        Assert.Equal(expected, AltEnterPolicy.IsToggle(message, key, flags, modifiers));
}

public sealed class AltEnterReturnMaskTests {
    [Fact]
    public void a_chord_masks_return_until_return_not_alt_is_released() {
        AltEnterReturnMask mask = default;
        Assert.False(mask.Update(true, false, true));
        Assert.True(mask.Update(true, true, true));
        Assert.True(mask.Update(true, false, true));
        Assert.False(mask.Update(false, false, true));
        Assert.False(mask.Update(true, false, true));
    }

    [Fact]
    public void a_disabled_shortcut_does_not_mask_plain_game_input() {
        AltEnterReturnMask mask = default;
        Assert.False(mask.Update(true, true, false));
        Assert.False(mask.Update(true, false, true));
    }

    [Fact]
    public void unmodified_f11_is_masked_until_released() {
        AltEnterReturnMask mask = default;
        Assert.False(mask.Update(true, false, true));   // modifier held: not our shortcut
        Assert.False(mask.Update(false, false, true));
        Assert.True(mask.Update(true, true, true));     // unmodified F11: masked
        Assert.True(mask.Update(true, false, true));    // still masked until F11 is released
        Assert.False(mask.Update(false, true, true));
        Assert.False(mask.Update(true, true, false));   // disabled: not masked
    }
}

public sealed class ScreenModeNoticeTests {
    [Fact]
    public void identifies_each_block_reason_and_stays_silent_for_quitting_or_minimized() {
        Assert.Equal(ScreenModeBlockReason.None,
            ScreenModeNotice.Reason(false, false, false, false, false, false, false));
        Assert.Equal(ScreenModeBlockReason.Silent,
            ScreenModeNotice.Reason(true, false, false, true, true, true, true));
        Assert.Equal(ScreenModeBlockReason.Silent,
            ScreenModeNotice.Reason(false, true, false, false, true, false, false));
        Assert.Equal(ScreenModeBlockReason.Silent,
            ScreenModeNotice.Reason(false, false, true, false, true, false, false));
        Assert.Equal(ScreenModeBlockReason.EscMenu,
            ScreenModeNotice.Reason(false, false, false, true, true, false, false));
        Assert.Equal(ScreenModeBlockReason.Movie,
            ScreenModeNotice.Reason(false, false, false, false, true, true, false));
        Assert.Equal(ScreenModeBlockReason.Loading,
            ScreenModeNotice.Reason(false, false, false, false, false, true, true));
        Assert.Equal(ScreenModeBlockReason.DisplayModePending,
            ScreenModeNotice.Reason(false, false, false, false, false, false, true));
        Assert.Equal(ScreenModeBlockReason.Silent,
            ScreenModeNotice.Reason(false, false, false, false, false, false, false, inFrame: true));
    }

    [Fact]
    public void formats_short_user_facing_reason_or_null() {
        Assert.Equal("F11: unavailable during movie", ScreenModeNotice.Message("F11", ScreenModeBlockReason.Movie));
        Assert.Equal("Alt+Enter: unavailable while loading", ScreenModeNotice.Message("Alt+Enter", ScreenModeBlockReason.Loading));
        Assert.Equal("F11: unavailable while Esc menu is open", ScreenModeNotice.Message("F11", ScreenModeBlockReason.EscMenu));
        Assert.Equal("Alt+Enter: waiting for display mode change", ScreenModeNotice.Message("Alt+Enter", ScreenModeBlockReason.DisplayModePending));
        Assert.Null(ScreenModeNotice.Message("F11", ScreenModeBlockReason.None));
        Assert.Null(ScreenModeNotice.Message("F11", ScreenModeBlockReason.Silent));
    }

    [Fact]
    public void holds_full_alpha_then_fades_out_smoothly() {
        Assert.Equal(0f, ScreenModeNotice.Alpha(-0.1));
        Assert.Equal(0f, ScreenModeNotice.Alpha(double.NaN));
        Assert.Equal(1f, ScreenModeNotice.Alpha(0.0));
        Assert.Equal(1f, ScreenModeNotice.Alpha(ScreenModeNotice.HoldSeconds));
        Assert.InRange(ScreenModeNotice.Alpha(ScreenModeNotice.HoldSeconds + ScreenModeNotice.FadeSeconds * 0.5), 0.49f, 0.51f);
        Assert.Equal(0f, ScreenModeNotice.Alpha(ScreenModeNotice.TotalSeconds));
        Assert.Equal(0f, ScreenModeNotice.Alpha(10.0));
    }

    [Fact]
    public void packs_abgr_with_scaled_alpha() {
        Assert.Equal(0xC8101010u, ScreenModeNotice.PackAbgr(0x101010u, 0xC8, 1f));
        Assert.Equal(0x64101010u, ScreenModeNotice.PackAbgr(0x101010u, 0xC8, 0.5f));
        Assert.Equal(0x00F5F5F5u, ScreenModeNotice.PackAbgr(0xF5F5F5u, 0xFF, 0f));
    }
}

public sealed class ResizeDragLogTests {
    [Fact]
    public void records_start_accumulates_middle_steps_and_settles_after_idle() {
        const long freq = 1000;
        ResizeDragLog drag = default;
        Assert.False(drag.Active);
        Assert.False(drag.TrySettle(1000, freq, out _));

        Assert.True(drag.Record(new(1920, 1080), new(2000, 1080), 1.5, 1000));
        Assert.True(drag.Active);
        Assert.False(drag.Record(new(2000, 1080), new(2400, 1080), 0.5, 1033));
        Assert.False(drag.Record(new(2400, 1080), new(2560, 1080), 1.0, 1066));

        Assert.False(drag.TrySettle(1465, freq, out _));
        Assert.True(drag.TrySettle(1466, freq, out DragLogSummary summary));
        Assert.False(drag.Active);
        Assert.Equal(new(1920, 1080), summary.StartSize);
        Assert.Equal(new(2560, 1080), summary.EndSize);
        Assert.Equal(3, summary.Steps);
        Assert.Equal(1.0, summary.AvgResizeMs, 6);
        Assert.Equal(1.5, summary.MaxResizeMs, 6);
    }

    [Fact]
    public void finish_flushes_immediately_and_next_drag_starts_fresh() {
        ResizeDragLog drag = default;
        Assert.False(drag.Finish(out _));
        Assert.True(drag.Record(new(1600, 900), new(2560, 1080), 2.0, 100));
        Assert.True(drag.Finish(out DragLogSummary first));
        Assert.False(drag.Active);
        Assert.Equal(new(1600, 900), first.StartSize);
        Assert.Equal(new(2560, 1080), first.EndSize);
        Assert.Equal(1, first.Steps);

        Assert.True(drag.Record(new(2560, 1080), new(3440, 1440), 0.8, 500));
        Assert.True(drag.Finish(out DragLogSummary second));
        Assert.Equal(new(2560, 1080), second.StartSize);
        Assert.Equal(new(3440, 1440), second.EndSize);
        Assert.Equal(1, second.Steps);
    }
}
