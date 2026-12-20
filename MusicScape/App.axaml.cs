using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using MusicScape.Audio;
using MusicScape.Media;
using MusicScape.Platform;
using MusicScape.UI;
using MusicScape.Visuals;

namespace MusicScape;

internal sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            _ = new DesktopController(this, desktop);
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class DesktopController
{
    private readonly IClassicDesktopStyleApplicationLifetime lifetime;
    private readonly SettingsWindow window;
    private readonly SystemAudio audio = new();
    private readonly NowPlaying nowPlaying = new();
    private readonly LyricsSource lyrics = new();
    private DesktopHotkeys? hotkeys;
    private readonly List<VisualWindow> fullscreens = [];
    private readonly List<LayeredOverlay> overlays = [];
    private readonly DispatcherTimer monitor, overlayTick, save, screenChange;
    private readonly NativeMenuItem trayToggle, trayMode;
    private readonly TrayIcon tray;
    private readonly RegisteredWaitHandle? reopen;
    private Settings settings;
    private Track? track;
    private string? overrideNotice;
    private bool active, demo, exiting;

    public DesktopController(App app, IClassicDesktopStyleApplicationLifetime lifetime)
    {
        this.lifetime = lifetime;
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        settings = SettingsStore.Load();
        window = new SettingsWindow(settings, LivePreviewScene);
        lifetime.MainWindow = window;
        lifetime.Exit += OnExit;
        window.StartRequested += Toggle;
        window.PreviewRequested += () => Start(true);
        window.PreferencesChanged += Configure;
        window.Opened += (_, _) =>
        {
            BindHotkeys();
            Update();
        };
        window.Screens.Changed += OnDisplaysChanged;
        if (!OperatingSystem.IsWindows())
            window.ShowNotice("This preview uses simulated music. Live desktop audio is available in the Windows build.", persistent: true);

        var menu = new NativeMenu();
        menu.Items.Add(Item("Open settings", ShowSettings));
        trayToggle = Item("Start visuals", Toggle);
        menu.Items.Add(trayToggle);
        menu.Items.Add(Item("Preview scene", () => Start(true)));
        trayMode = Item("Switch to overlay", ChangeMode);
        menu.Items.Add(trayMode);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Exit MusicScape", Exit));
        using var icon = AssetLoader.Open(new Uri("avares://MusicScape/Assets/MusicScape.ico"));
        tray = new TrayIcon { Icon = new WindowIcon(icon), Menu = menu, ToolTipText = "MusicScape", IsVisible = OperatingSystem.IsWindows() };
        tray.Clicked += (_, _) => ShowSettings();
        TrayIcon.SetIcons(app, new TrayIcons { tray });

        save = Timer(TimeSpan.FromMilliseconds(350), () => { save!.Stop(); Persist(); });
        screenChange = Timer(TimeSpan.FromMilliseconds(230), () => { screenChange!.Stop(); RestartVisuals(); });
        overlayTick = Timer(TimeSpan.FromMilliseconds(33.33), DrawOverlays);
        monitor = Timer(TimeSpan.FromMilliseconds(220), Update);
        monitor.Start();
        if (Program.ReopenSignal is { } signal)
            reopen = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => Dispatcher.UIThread.Post(ShowSettings),
                null, Timeout.Infinite, false);
        Update();
    }

    private static NativeMenuItem Item(string title, Action run)
    {
        var item = new NativeMenuItem(title);
        item.Click += (_, _) => run();
        return item;
    }

    private static DispatcherTimer Timer(TimeSpan interval, Action tick)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => tick();
        return timer;
    }

    private void Configure(Settings value)
    {
        var rebuild = value.Mode != settings.Mode || value.Coverage != settings.Coverage;
        var rescan = value.LyricsDirectory != settings.LyricsDirectory || value.LinkedLyrics != settings.LinkedLyrics;
        var shortcutsChanged = value.ToggleShortcut != settings.ToggleShortcut || value.ExitShortcut != settings.ExitShortcut;
        settings = value;
        if (shortcutsChanged) BindHotkeys();
        if (rescan) lyrics.Refresh();
        save.Stop();
        save.Start();
        if (active && rebuild) RestartVisuals();
        Update();
    }

    private void Persist()
    {
        if (!SettingsStore.Save(settings))
        {
            overrideNotice = "Preferences could not be saved.";
            window.ShowNotice(overrideNotice);
        }
    }

    private void BindHotkeys()
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero)
            return;
        hotkeys?.Dispose();
        hotkeys = new DesktopHotkeys(window, Toggle, Exit, settings);
        window.ShowNotice(hotkeys.Conflict, persistent: true);
    }

    private void OnDisplaysChanged(object? sender, EventArgs e)
    {
        if (!active || exiting) return;
        screenChange.Stop();
        screenChange.Start();
    }

    private void ChangeMode()
    {
        var choice = settings.Mode == DisplayMode.Overlay ? DisplayMode.Fullscreen : DisplayMode.Overlay;
        window.FindControl<ComboBox>("ModeChoice")!.SelectedIndex = (int)choice;
    }

    private void Toggle()
    {
        if (exiting) return;
        if (active) Stop(reveal: demo);
        else Start(false);
    }

    private void Start(bool isDemo)
    {
        if (exiting) return;
        if (active) Stop(reveal: false);
        if (!OperatingSystem.IsWindows()) isDemo = true;

        try
        {
            var screens = settings.Coverage == DisplayCoverage.Primary
                ? window.Screens.Primary is { } primary ? [primary] : Array.Empty<Screen>()
                : window.Screens.All.OrderByDescending(screen => screen.IsPrimary).ToArray();
            if (screens.Length == 0) throw new InvalidOperationException("No connected displays were found.");

            demo = isDemo;
            for (var i = 0; i < screens.Length; i++)
            {
                var screen = screens[i];
                var scene = new SceneView(CurrentScene, captions: i == 0, variant: Math.Min(4, i) * .36f);
                if (settings.Mode == DisplayMode.Overlay && OperatingSystem.IsWindows())
                {
                    overlays.Add(new LayeredOverlay(screen.Bounds, screen.Scaling, scene));
                }
                else
                {
                    var visual = new VisualWindow(screen, scene, () => Stop(reveal: demo), settings.Mode == DisplayMode.Overlay);
                    fullscreens.Add(visual);
                    visual.Closed += (_, _) =>
                    {
                        if (!active) return;
                        fullscreens.Remove(visual);
                        Stop(reveal: demo);
                    };
                    visual.Show();
                }
            }
            active = true;
            overrideNotice = null;
            window.ShowNotice(null);
            // Keep settings available while visuals run. Layered overlays never activate or
            // receive input, so the settings window can remain interactive above them.
            // Fullscreen visuals stay topmost and intentionally cover the settings window,
            // but the window remains open and is restored when fullscreen stops.
            window.Topmost = settings.Mode == DisplayMode.Overlay && OperatingSystem.IsWindows();
            window.Show();
            if (settings.Mode == DisplayMode.Overlay && OperatingSystem.IsWindows()) window.Activate();
            if (!demo) audio.Enable(true);
            if (overlays.Count > 0) overlayTick.Start();
        }
        catch (Exception ex)
        {
            AppLog.Write("Starting visuals", ex);
            Stop(reveal: true);
            overrideNotice = "The visuals could not open on the selected displays.";
            window.ShowNotice(overrideNotice);
        }
        Update();
    }

    private SceneInput CurrentScene() => new(settings, audio.Latest, demo ? null : track, demo ? null : lyrics.Sheet, demo);

    private SceneInput LivePreviewScene() => new(settings, audio.Latest, track, lyrics.Sheet, false);

    private void DrawOverlays()
    {
        try
        {
            foreach (var overlay in overlays) overlay.Draw();
        }
        catch (Exception ex)
        {
            AppLog.Write("Updating the desktop overlay", ex);
            Stop(reveal: true);
            overrideNotice = "The overlay closed after a display error.";
            window.ShowNotice(overrideNotice);
        }
    }

    private void RestartVisuals()
    {
        if (!active) return;
        Start(demo);
    }

    private void Stop(bool reveal)
    {
        active = demo = false;
        audio.Enable(false);
        overlayTick.Stop();
        foreach (var visual in fullscreens) visual.Close();
        fullscreens.Clear();
        foreach (var overlay in overlays) overlay.Dispose();
        overlays.Clear();
        if (reveal) ShowSettings();
        Update();
    }

    private void ShowSettings()
    {
        if (exiting) return;
        // Layered overlays are click-through and do not own activation, so the settings
        // window can safely stay interactive above them. Fullscreen visuals retain the
        // existing stop-before-settings behavior because they intentionally cover the UI.
        if (active && (settings.Mode != DisplayMode.Overlay || !OperatingSystem.IsWindows()))
            Stop(reveal: false);
        window.Topmost = active && settings.Mode == DisplayMode.Overlay;
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
        window.ShowNotice(overrideNotice);
        Update();
    }

    private void Update()
    {
        track = nowPlaying.Latest;
        lyrics.Update(track, settings);
        if (window.IsVisible)
            window.ShowState(track, audio.Status, lyrics.Status, active && !demo, demo);
        trayToggle.Header = active ? "Stop visuals" : "Start visuals";
        trayMode.Header = settings.Mode == DisplayMode.Fullscreen ? "Switch to overlay" : "Switch to fullscreen";
        var detail = track is { Playing: true } current ? " · " + current.Title : "";
        var tip = "MusicScape" + (active ? demo ? " · Silent preview" : detail : "");
        tray.ToolTipText = tip.Length <= 120 ? tip : tip[..119] + "…";
    }

    private void Exit()
    {
        if (exiting) return;
        exiting = true;
        Stop(reveal: false);
        window.AllowClose = true;
        lifetime.Shutdown();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        exiting = true;
        if (active) Stop(reveal: false);
        monitor.Stop();
        save.Stop();
        screenChange.Stop();
        overlayTick.Stop();
        reopen?.Unregister(null);
        hotkeys?.Dispose();
        tray.Dispose();
        audio.Dispose();
        nowPlaying.Dispose();
        Persist();
    }
}
