using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

internal static class WindowResizePolicy {
    private const uint Caption = 0x00C00000, Child = 0x40000000, Popup = 0x80000000;
    public const uint ResizeStyle = 0x00040000 | 0x00010000; // WS_THICKFRAME | WS_MAXIMIZEBOX
    public static readonly SizeI MinClient = new(640, 360);
    public static readonly SizeI MaxClient = new(WsConfig.SIZE_MAX, WsConfig.SIZE_MAX);

    internal static bool IsWindowed(uint style) => (style & (Caption | Child | Popup)) == Caption;

    public static bool Enabled(bool full, bool fix, bool hosted, uint style) =>
        full && fix && !hosted && IsWindowed(style);

    public static SizeI NormalAfterCommit(SizeI normal, SizeI client, uint style, bool zoomed) =>
        !zoomed && IsWindowed(style) ? client : normal;

    public static SizeI TrackSize(SizeI client, SizeI chrome) => new(client.W + chrome.W, client.H + chrome.H);

    // If the frame is bigger than the work area, keep its top-left (including the title bar) visible.
    public static (int X, int Y) ClampOrigin(int x, int y, RectI work, SizeI frame) => (
        Math.Clamp(x, work.X, Math.Max(work.X, work.Right - frame.W)),
        Math.Clamp(y, work.Y, Math.Max(work.Y, work.Bottom - frame.H)));

    public static bool Valid(SizeI size) => !size.IsEmpty && size.W <= MaxClient.W && size.H <= MaxClient.H;

    public static SizeI PolicySize(SizeI render, SizeI next) => Valid(next) ? next : render;
}

// One slot, owned by the window/game thread. WndProc can replace it but doesn't allocate render targets.
internal struct PendingWindowSize {
    private SizeI _latest;
    public readonly bool IsEmpty => _latest.IsEmpty;

    public void Offer(SizeI size) {
        if (WindowResizePolicy.Valid(size)) { _latest = size; }
    }

    public void Reconcile(bool modeSwitch, SizeI client, SizeI appClient) {
        if (modeSwitch) { _latest = SizeI.Zero; }
        if (IsEmpty || client != appClient) { Offer(client); }
    }

    public bool TryTake(SizeI render, out SizeI size) {
        size = _latest;
        _latest = SizeI.Zero;
        return !size.IsEmpty && size != render;
    }
}

/// <summary>What the Renderer_SetDisplayMode 0x0058df00 hook does with the size the game asks for: the Video page's
///     Resolution pick. The page sets application +0x17 and the next frame's post-animate block calls the function
///     with g_Settings' Resolution (0x00627c32, its only caller).</summary>
internal enum DisplayModeAction {
    /// <summary>The game gets the pick: with no render override its own path runs, as without the resize fix.</summary>
    Apply,
    /// <summary>A render override is in force and differs from the pick: the game gets the override (step 2's rule).</summary>
    Redirect,
}

/// <summary>The pick's outcome. <paramref name="Size"/> is what the game gets; <paramref name="DropsSession"/> means a
///     manual window size was in force and ends here, because the pick is the player's newer choice (review M1: the
///     pick used to be dropped without a log line).</summary>
internal readonly record struct DisplayModePlan(DisplayModeAction Action, SizeI Size, bool DropsSession);

internal static class DisplayModePolicy {
    /// <param name="pick">The width and height the game asked for.</param>
    /// <param name="render_override">The size createWindow applied (zero: none).</param>
    /// <param name="session">The manual window size of this session (zero: none).</param>
    public static DisplayModePlan Decide(SizeI pick, SizeI render_override, SizeI session) {
        bool redirect = !render_override.IsEmpty && pick != render_override;
        return new DisplayModePlan(redirect ? DisplayModeAction.Redirect : DisplayModeAction.Apply,
                                   redirect ? render_override : pick, !session.IsEmpty);
    }

    /// <summary>The hook's one log line for a pick.</summary>
    public static string Log(DisplayModePlan plan, SizeI pick, SizeI session) =>
        $"resolution: Video page asked for {pick}"
        + (plan.Action == DisplayModeAction.Redirect ? $"; keeping {plan.Size}" : "; the game's own resize path runs")
        + (plan.DropsSession ? $"; the manual window size {session} is dropped" : "");

    /// <summary>The manual window size after a commit. Only a size that differs from the application's size before
    ///     the commit and that the game did not ask for (a screen-mode change, a Video-page pick) becomes the session
    ///     size: a fullscreen to windowed switch back to the override, or a pick, leaves it as it was.</summary>
    public static SizeI SessionAfterCommit(SizeI session, SizeI size, SizeI previous_client, bool game_asked) =>
        game_asked ? session : size != previous_client ? size : session;
}

internal readonly record struct RememberedWindow(SizeI Normal, bool Maximized) {
    public static bool Valid(SizeI size) => WindowResizePolicy.Valid(size)
        && size.W >= WindowResizePolicy.MinClient.W && size.H >= WindowResizePolicy.MinClient.H;

    public RememberedWindow ForRenderSettings(SizeI saved, SizeI current) => saved == current ? this : default;
    public RememberedWindow AfterResolutionPick() => default;

    public RememberedWindow Observe(SizeI client, bool maximized, bool gameAsked, SizeI previousNormal = default) {
        if (gameAsked || !Valid(client)) { return this; }
        if (!maximized) { return new(client, false); }
        SizeI normal = Valid(Normal) ? Normal : previousNormal;
        return Valid(normal) ? new(normal, true) : this;
    }

    public RememberedWindow Start(bool enabled, bool windowed, SizeI workArea, SizeI chrome) {
        if (!enabled || !windowed || !Valid(Normal)) { return default; }
        SizeI client = new(Math.Min(Normal.W, workArea.W - chrome.W), Math.Min(Normal.H, workArea.H - chrome.H));
        return Valid(client) ? new(client, Maximized) : default;
    }
}

internal static class AltEnterPolicy {
    public const int Windowed = 0, Fullscreen = 1, Borderless = 2;
    public const uint WmKeyDown = 0x100, WmSysKeyDown = 0x104, WmSysChar = 0x106;
    public const uint VkReturn = 13, VkF11 = 0x7A;
    public static SizeI RequestedSize(int target, SizeI previousWindow, SizeI explicitSize, SizeI monitor, SizeI game) {
        if (target == Windowed && !previousWindow.IsEmpty) { return previousWindow; }
        if (!explicitSize.IsEmpty) { return explicitSize; }
        // The native mode switch reads signed 16-bit dimensions; the resize path also caps its targets.
        return IsNonwindowed(target) && WindowResizePolicy.Valid(monitor) ? monitor : game;
    }
    public static nint TargetMonitor(int target, nint primary, nint current, nint remembered) => target switch {
        Fullscreen => primary,
        Borderless when remembered != 0 => remembered,
        Borderless when current != 0 => current,
        Borderless => primary,
        _ => 0,
    };
    public static int Remember(int active, int saved) => IsNonwindowed(active) ? active : saved;
    public static bool IsNonwindowed(int mode) => mode is Fullscreen or Borderless;
    public static bool IsChord(uint message, uint key, uint flags) =>
        message == WmSysKeyDown && key == VkReturn && (flags & 0x20000000) != 0; // WM_SYSKEYDOWN, VK_RETURN, Alt context bit
    // The WM_SYSCHAR TranslateMessage posts for the chord: left to DefWindowProc it becomes SC_KEYMENU and a bell.
    public static bool IsChordChar(uint message, uint key, uint flags) =>
        message == WmSysChar && key == VkReturn && (flags & 0x20000000) != 0; // WM_SYSCHAR, CR, Alt context bit
    public static bool IsF11(uint message, uint key, bool modifiers) =>
        message == WmKeyDown && key == VkF11 && !modifiers; // WM_KEYDOWN, VK_F11, no modifier keys held
    public static bool IsToggle(uint message, uint key, uint flags, bool modifiers = false) =>
        IsChord(message, key, flags) || IsF11(message, key, modifiers);
    public static bool IsFirstPress(uint flags) => (flags & 0x40000000) == 0;
    public static int? Next(int current, int last, bool enabled, bool busy) => !enabled || busy ? null : current switch {
        Windowed => IsNonwindowed(last) ? last : Borderless,
        Fullscreen or Borderless => Windowed,
        _ => null,
    };
}

internal struct AltEnterReturnMask {
    private bool _latched;

    public bool Update(bool returnDown, bool altDown, bool enabled) {
        _latched = returnDown && (_latched || (enabled && altDown));
        return _latched;
    }
}
