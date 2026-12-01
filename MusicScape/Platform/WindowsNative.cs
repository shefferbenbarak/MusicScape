using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace MusicScape.Platform;

internal sealed class DesktopHotkeys : IDisposable
{
    private const int ToggleId = 0x6a21;
    private const int ExitId = 0x6a22;
    private const uint Modifiers = 0x4003; // Ctrl + Alt, without key repeat
    private readonly Window window;
    private readonly IntPtr handle;
    private readonly Action toggle, exit;

    public DesktopHotkeys(Window window, Action toggle, Action exit)
    {
        this.window = window;
        this.toggle = toggle;
        this.exit = exit;
        if (!OperatingSystem.IsWindows()) return;
        handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;
        Win32Properties.AddWndProcHookCallback(window, HandleMessage);
        ToggleRegistered = RegisterHotKey(handle, ToggleId, Modifiers, 0x4d);
        ExitRegistered = RegisterHotKey(handle, ExitId, Modifiers, 0x1b);
    }

    public bool ToggleRegistered { get; }
    public bool ExitRegistered { get; }
    public string? Conflict => !OperatingSystem.IsWindows() ? null : (ToggleRegistered, ExitRegistered) switch
    {
        (true, true) => null,
        (false, true) => "Ctrl + Alt + M is in use. Use the tray menu or Start.",
        (true, false) => "Ctrl + Alt + Esc is in use. Use Ctrl + Alt + M to stop.",
        _ => "Both shortcuts are in use. Use the tray menu. Press Esc in fullscreen."
    };

    private IntPtr HandleMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != 0x0312) return IntPtr.Zero;
        switch (wParam.ToInt32())
        {
            case ToggleId:
                handled = true;
                Dispatcher.UIThread.Post(toggle, DispatcherPriority.Input);
                break;
            case ExitId:
                handled = true;
                Dispatcher.UIThread.Post(exit, DispatcherPriority.Send);
                break;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        if (ToggleRegistered) UnregisterHotKey(handle, ToggleId);
        if (ExitRegistered) UnregisterHotKey(handle, ExitId);
        Win32Properties.RemoveWndProcHookCallback(window, HandleMessage);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

internal static class WindowPlacement
{
    public static void Cover(Window window, PixelRect bounds)
    {
        if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle() is { } platform)
            SetWindowPos(platform.Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0010);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr zOrder, int x, int y, int width, int height, uint flags);
}
