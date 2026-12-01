using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using MusicScape.Visuals;

namespace MusicScape.Platform;

// A per-pixel layered window passes input through to other processes and never activates.
internal sealed class LayeredOverlay : IDisposable
{
    private readonly PixelRect bounds;
    private readonly SceneView view;
    private readonly RenderTargetBitmap target;
    private IntPtr window, dc, bitmap, previousObject, pixels;

    public LayeredOverlay(PixelRect bounds, double scaling, SceneView view)
    {
        this.bounds = bounds;
        this.view = view;
        var layout = new Size(bounds.Width / scaling, bounds.Height / scaling);
        view.Measure(layout);
        view.Arrange(new Rect(layout));
        target = new RenderTargetBitmap(bounds.Size, new Vector(96 * scaling, 96 * scaling));
        try
        {
            const uint layered = 0x00080000, transparent = 0x00000020, noActivate = 0x08000000;
            const uint toolWindow = 0x00000080, topmost = 0x00000008, popup = 0x80000000;
            window = CreateWindowExW(layered | transparent | noActivate | toolWindow | topmost, "STATIC", "MusicScape Overlay",
                popup, bounds.X, bounds.Y, bounds.Width, bounds.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (window == IntPtr.Zero) throw Error("CreateWindowExW");
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw Error("CreateCompatibleDC");

            var info = new BitmapInfo
            {
                Size = 40, Width = bounds.Width, Height = -bounds.Height, Planes = 1, BitCount = 32
            };
            bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || pixels == IntPtr.Zero) throw Error("CreateDIBSection");
            previousObject = SelectObject(dc, bitmap);
            if (previousObject == IntPtr.Zero || previousObject == new IntPtr(-1)) throw Error("SelectObject");
            Draw();
            ShowWindow(window, 4); // SW_SHOWNOACTIVATE
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Draw()
    {
        view.Step();
        target.Render(view);
        target.CopyPixels(new PixelRect(0, 0, bounds.Width, bounds.Height), pixels,
            checked(bounds.Width * bounds.Height * 4), bounds.Width * 4);
        var point = new NativePoint(bounds.X, bounds.Y);
        var size = new NativeSize(bounds.Width, bounds.Height);
        var source = new NativePoint(0, 0);
        var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
        if (!UpdateLayeredWindow(window, IntPtr.Zero, ref point, ref size, dc, ref source, 0, ref blend, 2))
            throw Error("UpdateLayeredWindow");
    }

    public void Dispose()
    {
        if (window != IntPtr.Zero) DestroyWindow(window);
        if (dc != IntPtr.Zero && previousObject != IntPtr.Zero && previousObject != new IntPtr(-1)) SelectObject(dc, previousObject);
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        if (dc != IntPtr.Zero) DeleteDC(dc);
        window = dc = bitmap = previousObject = pixels = IntPtr.Zero;
        target.Dispose();
    }

    private static Win32Exception Error(string function)
    {
        var code = Marshal.GetLastWin32Error();
        return new Win32Exception(code, function + " failed with error " + code);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(int x, int y)
    {
        public readonly int X = x, Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativeSize(int width, int height)
    {
        public readonly int Width = width, Height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
        public uint Colors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits,
        IntPtr section, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, ref NativePoint destination,
        ref NativeSize size, IntPtr sourceDc, ref NativePoint source, uint colorKey, ref BlendFunction blend, uint flags);
}
