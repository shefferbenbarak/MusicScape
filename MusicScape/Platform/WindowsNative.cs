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
    private const uint ModNoRepeat = 0x4000;
    private const int InvalidParameter = 87;
    private readonly Window window;
    private readonly IntPtr handle;
    private readonly Action toggle, exit;

    public DesktopHotkeys(Window window, Action toggle, Action exit, Settings settings)
    {
        this.window = window;
        this.toggle = toggle;
        this.exit = exit;
        if (!OperatingSystem.IsWindows()) return;
        handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;
        Win32Properties.AddWndProcHookCallback(window, HandleMessage);
        ToggleRegistered = TryRegister(settings.ToggleShortcut, ToggleId, out var toggleError);
        ToggleError = toggleError;
        ExitRegistered = TryRegister(settings.ExitShortcut, ExitId, out var exitError);
        ExitError = exitError;
    }

    public bool ToggleRegistered { get; }
    public bool ExitRegistered { get; }
    public int ToggleError { get; }
    public int ExitError { get; }
    public string? Conflict => !OperatingSystem.IsWindows() ? null : (ToggleRegistered, ExitRegistered) switch
    {
        (true, true) => null,
        (false, true) => Failure("Toggle", ToggleError),
        (true, false) => Failure("Emergency exit", ExitError),
        _ => Failure("Toggle and emergency exit", ToggleError == InvalidParameter || ExitError == InvalidParameter
            ? InvalidParameter : ToggleError)
    };

    private static string Failure(string name, int error) =>
        $"{name} shortcut could not be registered (Windows error {error}; it may be invalid or already in use). " +
        "Use the tray menu or Start while you choose another shortcut.";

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

    private bool TryRegister(string shortcut, int id, out int error)
    {
        error = 0;
        if (!TryParse(shortcut, out var modifiers, out var key))
        {
            error = InvalidParameter;
            return false;
        }
        var registered = RegisterHotKey(handle, id, modifiers | ModNoRepeat, key);
        if (!registered) error = Marshal.GetLastWin32Error();
        return registered;
    }

    private static bool TryParse(string value, out uint modifiers, out uint key)
    {
        modifiers = 0;
        key = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split(['+', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var raw in parts)
        {
            var part = raw.Trim().ToUpperInvariant();
            switch (part)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= 0x0002;
                    continue;
                case "ALT":
                    modifiers |= 0x0001;
                    continue;
                case "SHIFT":
                    modifiers |= 0x0004;
                    continue;
            }
            if (key != 0) return false;
            if (part is "ESC" or "ESCAPE") key = 0x1B;
            else if (part is "SPACE") key = 0x20;
            else if (part is "TAB") key = 0x09;
            else if (part is "ENTER" or "RETURN") key = 0x0D;
            else if (part.Length == 1 && ((part[0] >= 'A' && part[0] <= 'Z') || (part[0] >= '0' && part[0] <= '9')))
                key = part[0];
            else if (part.Length >= 2 && part[0] == 'F' && uint.TryParse(part[1..], out var function)
                && function is >= 1 and <= 24)
                key = (uint)(0x6F + function);
            else return false;
        }
        return modifiers != 0 && key != 0;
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
