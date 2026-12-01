using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    // FFX 25501027 (0537b2a1…686d), Ghidra: WNDCLASS callback at 0x00626cee, RET 0x10 at 0x0062532c.
    private const nint OFF_WND_PROC = 0x225130;
    private const nint OFF_G_HWND = 0x8C9CE8, OFF_G_WINDOW_HOSTED = 0x8C9CD2;
    private const uint WM_GETMINMAXINFO = 0x24, WM_SIZE = 5, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate nint WndProcFn(nint hwnd, uint msg, nuint wparam, nint lparam);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect {
        public int Left, Top, Right, Bottom;
        public readonly SizeI Size => new(Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo {
        public int ReservedX, ReservedY, MaxSizeX, MaxSizeY, MaxPositionX, MaxPositionY;
        public int MinTrackX, MinTrackY, MaxTrackX, MaxTrackY;
    }

    [DllImport("user32.dll", ExactSpelling = true)] private static extern int GetWindowLongA(nint hwnd, int index);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int SetWindowLongA(nint hwnd, int index, int value);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetClientRect(nint hwnd, out WinRect rect);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetWindowRect(nint hwnd, out WinRect rect);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool AdjustWindowRectEx(ref WinRect rect, uint style, bool menu, uint exstyle);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetMenu(nint hwnd);
    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern uint GetCurrentThreadId();

    private nint _resize_window;
    private bool _size_probe;
    private bool _window_hooks;

    private void init_resize() {
        if (_start_cfg.Mode != WiderscreenMode.Full || !_start_cfg.FixResize) { return; }
        _window_hooks = at<WndProcFn>(OFF_WND_PROC).hook(this, h_resize_wnd_proc);
        if (!_window_hooks) { _logger.Error("could not queue the window resize hooks; resize is off"); }
    }

    private bool resize_windowed(nint hwnd, uint style) => _window_hooks && hwnd != 0 && hwnd == _resize_window
        && WindowResizePolicy.Enabled(_start_cfg.Mode == WiderscreenMode.Full, _start_cfg.FixResize,
            *FhUtil.ptr_at<byte>(OFF_G_WINDOW_HOSTED) != 0, style);

    private void make_window_resizable() {
        nint hwnd = _resize_window;
        if (hwnd == 0 || at<WndProcFn>(OFF_WND_PROC).chain_from(h_resize_wnd_proc).fnptr == null) { return; }
        uint style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
        uint new_style = style | WindowResizePolicy.ResizeStyle;
        if (!resize_windowed(hwnd, style) || new_style == style) { return; }
        if (!GetWindowRect(hwnd, out WinRect outer) || !GetClientRect(hwnd, out WinRect client)
            || !adjust_rect(hwnd, new_style, ref client)) { return; }
        if (SetWindowLongA(hwnd, GWL_STYLE, unchecked((int)new_style)) == 0 && Marshal.GetLastPInvokeError() != 0) {
            _logger.Warning("resize: Windows rejected the resizable style");
            return;
        }
        if (!SetWindowPos(hwnd, 0, outer.Left, outer.Top, client.Size.W, client.Size.H,
                          SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED)) {
            _logger.Warning("resize: Windows could not refresh the resizable frame");
        }
    }

    private static bool adjust_rect(nint hwnd, uint style, ref WinRect rect) =>
        AdjustWindowRectEx(ref rect, style, GetMenu(hwnd) != 0, unchecked((uint)GetWindowLongA(hwnd, GWL_EXSTYLE)));

    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    private nint h_resize_wnd_proc(nint hwnd, uint msg, nuint wparam, nint lparam) {
        nint result = at<WndProcFn>(OFF_WND_PROC).chain_from(h_resize_wnd_proc).fnptr!(hwnd, msg, wparam, lparam);
        if (hwnd == 0 || hwnd != _resize_window) { return result; }
        if (msg == WM_SIZE && !_size_probe) {
            byte* app = app_ptr();
            if (app != null) {
                _size_probe = true;
                _logger.Info($"resize probe: WM_SIZE thread {GetCurrentThreadId()}, wparam {wparam}, app " +
                             $"{*(int*)(app + APP_WIDTH)}x{*(int*)(app + APP_HEIGHT)}");
            }
        }
        if (msg == WM_GETMINMAXINFO && lparam != 0) {
            uint style = unchecked((uint)GetWindowLongA(hwnd, GWL_STYLE));
            if (resize_windowed(hwnd, style) && (style & WindowResizePolicy.ResizeStyle) == WindowResizePolicy.ResizeStyle) {
                WinRect chrome = default;
                if (adjust_rect(hwnd, style, ref chrome)) {
                    var info = (MinMaxInfo*)lparam;
                    SizeI min = WindowResizePolicy.TrackSize(WindowResizePolicy.MinClient, chrome.Size);
                    SizeI max = WindowResizePolicy.TrackSize(WindowResizePolicy.MaxClient, chrome.Size);
                    info->MinTrackX = Math.Max(info->MinTrackX, min.W);
                    info->MinTrackY = Math.Max(info->MinTrackY, min.H);
                    info->MaxTrackX = Math.Min(info->MaxTrackX, max.W);
                    info->MaxTrackY = Math.Min(info->MaxTrackY, max.H);
                    info->MaxSizeX = Math.Min(info->MaxSizeX, max.W);
                    info->MaxSizeY = Math.Min(info->MaxSizeY, max.H);
                }
            }
        }
        return result;
    }
}
