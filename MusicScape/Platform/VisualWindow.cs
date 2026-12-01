using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using MusicScape.Visuals;

namespace MusicScape.Platform;

internal sealed class VisualWindow : Window
{
    public VisualWindow(Screen screen, SceneView scene, Action stop, bool previewOverlay)
    {
        var area = screen.Bounds;
        Title = "MusicScape";
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = screen.IsPrimary && !previewOverlay;
        Background = previewOverlay ? Brushes.Transparent : Brushes.Black;
        TransparencyLevelHint = previewOverlay ? [WindowTransparencyLevel.Transparent] : [];
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = area.Width / screen.Scaling;
        Height = area.Height / screen.Scaling;
        Position = area.Position;
        Content = scene;
        Opened += (_, _) => WindowPlacement.Cover(this, area);
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            stop();
        };
    }
}
