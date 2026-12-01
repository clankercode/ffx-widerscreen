using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

internal static class WindowResizePolicy {
    private const uint Caption = 0x00C00000, Child = 0x40000000, Popup = 0x80000000;
    public const uint ResizeStyle = 0x00040000 | 0x00010000; // WS_THICKFRAME | WS_MAXIMIZEBOX
    public static readonly SizeI MinClient = new(640, 360);
    public static readonly SizeI MaxClient = new(WsConfig.SIZE_MAX, WsConfig.SIZE_MAX);

    public static bool Enabled(bool full, bool fix, bool hosted, uint style) =>
        full && fix && !hosted && (style & (Caption | Child | Popup)) == Caption;

    public static SizeI TrackSize(SizeI client, SizeI chrome) => new(client.W + chrome.W, client.H + chrome.H);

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

    public bool TryTake(SizeI render, out SizeI size) {
        size = _latest;
        _latest = SizeI.Zero;
        return !size.IsEmpty && size != render;
    }
}
