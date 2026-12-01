using Avalonia;
using Avalonia.Fonts.Inter;

namespace MusicScape;

internal static class Program
{
    public static EventWaitHandle? ReopenSignal { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
            return CreateBuilder().StartWithClassicDesktopLifetime(args);

        using var guard = new Mutex(true, @"Local\MusicScape.1.Instance", out var first);
        if (!first)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                if (EventWaitHandle.TryOpenExisting(@"Local\MusicScape.1.ShowSettings", out var signal))
                {
                    using (signal) signal.Set();
                    break;
                }
                Thread.Sleep(50);
            }
            return 0;
        }

        using var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MusicScape.1.ShowSettings");
        ReopenSignal = reopen;
        try
        {
            return CreateBuilder().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            AppLog.Write("Starting MusicScape", ex);
            NativeMessageBox(IntPtr.Zero, "MusicScape could not start. Details are in %LOCALAPPDATA%\\MusicScape\\MusicScape.log.",
                "MusicScape", 0x10);
            return 1;
        }
        finally { ReopenSignal = null; }
    }

    internal static AppBuilder CreateBuilder() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
        .With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software]
        });

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int NativeMessageBox(IntPtr parent, string text, string caption, uint type);
}
