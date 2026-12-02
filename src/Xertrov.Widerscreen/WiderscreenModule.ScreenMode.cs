using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

public sealed unsafe partial class WiderscreenModule {
    private const nint OFF_G_WINDOW_BORDERLESS = 0x8C9CD1;
    private const uint MonitorDefaultToPrimary = 1, MonitorDefaultToNearest = 2;
    private const uint SWP_NOSIZE = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoEx {
        public MonitorInfo Info;
        public fixed byte DeviceName[32]; // MONITORINFOEXA.szDevice[CCHDEVICENAME]
    }
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromPoint(MonitorPoint point, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoA", ExactSpelling = true)]
    private static extern bool GetMonitorInfoExA(nint monitor, MonitorInfoEx* info);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool EnumDisplaySettingsA(byte* deviceName, uint mode, byte* devMode);

    private readonly record struct WindowedPlacement(nint Monitor, WinRect Outer, SizeI Client, bool Maximized);
    private WindowedPlacement _windowed_placement;

    private static nint primary_monitor() => MonitorFromPoint(default, MonitorDefaultToPrimary);

    private static bool screen_monitor(int target, nint hwnd, nint remembered, out MonitorInfoEx monitor) {
        // Exclusive startup and the runtime switch both call ChangeDisplaySettingsA without a device.
        // Borderless can instead be relocated after the game's placement at (0,0).
        nint current = target == AltEnterPolicy.Borderless && hwnd != 0
            ? MonitorFromWindow(hwnd, MonitorDefaultToNearest) : 0;
        nint primary = primary_monitor();
        nint preferred = AltEnterPolicy.TargetMonitor(target, primary, current, remembered);
        return monitor_info(preferred, out monitor)
            || (preferred != current && monitor_info(current, out monitor))
            || (preferred != primary && monitor_info(primary, out monitor));
    }

    private static bool monitor_info(nint handle, out MonitorInfoEx monitor) {
        monitor = default;
        monitor.Info.Size = (uint)sizeof(MonitorInfoEx);
        fixed (MonitorInfoEx* ptr = &monitor) { return handle != 0 && GetMonitorInfoExA(handle, ptr); }
    }

    private static SizeI monitor_size(int target, MonitorInfoEx* monitor) {
        SizeI mode = target == AltEnterPolicy.Fullscreen ? read_display_mode(monitor->DeviceName) : default;
        return mode.IsEmpty ? monitor->Info.Bounds.Size : mode;
    }

    private void capture_windowed_placement(nint hwnd) {
        // Read the destination before SW_RESTORE can change monitor. Reset Win32 maximize before changing styles
        // (Wine can otherwise retain fixed size hints on return) and retain the restored outer origin.
        nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        bool maximized = IsZoomed(hwnd);
        if (maximized) { ShowWindow(hwnd, 9); } // SW_RESTORE
        SizeI normal = GetClientRect(hwnd, out WinRect client) ? client.Size : default;
        if (maximized && IsZoomed(hwnd)) { normal = _normal_client; }
        _windowed_placement = GetWindowRect(hwnd, out WinRect outer) && WindowResizePolicy.Valid(normal)
            ? new(monitor, outer, normal, maximized) : new(monitor, default, default, maximized);
    }

    private void place_mode_window(nint hwnd, int target, bool haveMonitor, WinRect bounds, SizeI want) {
        if (target == AltEnterPolicy.Borderless && haveMonitor && WindowResizePolicy.Valid(want)) {
            if (!SetWindowPos(hwnd, 0, bounds.Left, bounds.Top, want.W, want.H, SWP_NOZORDER | SWP_NOACTIVATE)) {
                _logger.Warning("resolution: Windows could not place the borderless window on its monitor");
            }
        }
        else if (target == AltEnterPolicy.Windowed && _windowed_placement != default) {
            WindowedPlacement restore = _windowed_placement;
            _windowed_placement = default;
            if (!restore.Outer.Size.IsEmpty && monitor_info(restore.Monitor, out MonitorInfoEx savedMonitor)
                && GetWindowRect(hwnd, out WinRect actual)) {
                WinRect work = savedMonitor.Info.Work;
                (int x, int y) = WindowResizePolicy.ClampOrigin(restore.Outer.Left, restore.Outer.Top,
                    new(work.Left, work.Top, work.Size.W, work.Size.H), actual.Size);
                if (!SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE)) {
                    _logger.Warning("resolution: Windows could not restore the old window position");
                }
            }
            if (restore.Maximized) { ShowWindow(hwnd, 3); } // SW_MAXIMIZE after restoring normal geometry
        }
    }

    // applyScreenMode is void and ignores the ChangeDisplaySettingsA result. Observe the actual mode instead.
    private static SizeI read_display_mode(byte* deviceName) {
        const int devModeSize = 156;
        byte* mode = stackalloc byte[devModeSize];
        new Span<byte>(mode, devModeSize).Clear();
        *(ushort*)(mode + 36) = devModeSize;
        return EnumDisplaySettingsA(deviceName, uint.MaxValue, mode) // ENUM_CURRENT_SETTINGS, Windows SDK layout
            ? new(*(int*)(mode + 108), *(int*)(mode + 112)) : default;
    }

    private void log_fullscreen_mode(SizeI requested, byte* deviceName) {
        SizeI observed = read_display_mode(deviceName);
        if (observed.IsEmpty) {
            _logger.Warning("resolution: the game discards the fullscreen result and the primary display mode could not be read");
        }
        else if (observed != requested) {
            _logger.Warning($"resolution: fullscreen requested {requested}; primary display reports {observed}. The game does not report mode-change failures.");
        }
        else { _logger.Info($"resolution: primary display reports fullscreen size {observed}"); }
    }
}
