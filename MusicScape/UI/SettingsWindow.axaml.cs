using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MusicScape.Audio;
using MusicScape.Media;
using MusicScape.Visuals;

namespace MusicScape.UI;

internal sealed partial class SettingsWindow : Window
{
    private static readonly (string Name, string Description)[] Scenes =
    [
        ("Corona", "A luminous eclipse with drifting embers."),
        ("Tides", "Ribbons of light fold through a shifting horizon."),
        ("Prism", "Refracted geometry opens and folds with the music."),
        ("Orbit", "Long exposures trace paths through a field of light.")
    ];

    private Track? track;
    private bool ready;
    private string? persistentNotice;
    public Settings Preferences { get; private set; }
    public bool AllowClose { get; set; }
    public event Action<Settings>? PreferencesChanged;
    public event Action? StartRequested, PreviewRequested;

    public SettingsWindow(Settings initial)
    {
        Preferences = initial;
        InitializeComponent();
        PreviewHost.Content = new SceneView(() => new SceneInput(Preferences, AudioFrame.Silence, null, null, true), preview: true);
        ModeChoice.SelectedIndex = (int)initial.Mode;
        MonitorChoice.SelectedIndex = (int)initial.Coverage;
        SceneChoice.SelectedIndex = (int)initial.Style;
        RateChoice.SelectedIndex = initial.FramesPerSecond == 30 ? 1 : 0;
        IntensitySlider.Value = initial.Intensity * 100;
        OpacitySlider.Value = initial.OverlayOpacity * 100;
        FlashSlider.Value = initial.FlashIntensity * 100;
        RapidSwitch.IsChecked = initial.RapidFlashes;
        MotionSwitch.IsChecked = initial.ReducedMotion;
        LyricsSwitch.IsChecked = initial.ShowLyrics;
        TitleSwitch.IsChecked = initial.ShowTrack;
        OffsetBox.Value = initial.LyricsOffsetMs;
        ready = true;
        UpdateLabels();

        foreach (var choice in new[] { ModeChoice, MonitorChoice, SceneChoice, RateChoice })
            choice.SelectionChanged += (_, _) => OnControlsChanged();
        foreach (var slider in new[] { IntensitySlider, OpacitySlider, FlashSlider })
            slider.ValueChanged += (_, _) => OnControlsChanged();
        foreach (var toggle in new[] { RapidSwitch, MotionSwitch, LyricsSwitch, TitleSwitch })
            toggle.IsCheckedChanged += (_, _) => OnControlsChanged();
        OffsetBox.ValueChanged += (_, _) => OnControlsChanged();

        StartButton.Click += (_, _) => StartRequested?.Invoke();
        PreviewButton.Click += (_, _) => PreviewRequested?.Invoke();
        FolderButton.Click += ChooseFolder;
        LinkButton.Click += ChooseFile;
        ClearFolderButton.Click += (_, _) => Commit(Preferences with { LyricsDirectory = null });
        UnlinkButton.Click += (_, _) => Unlink();
        Closing += (_, e) =>
        {
            if (AllowClose) return;
            e.Cancel = true;
            Hide();
        };
    }

    private void OnControlsChanged()
    {
        if (!ready || ModeChoice.SelectedIndex < 0 || SceneChoice.SelectedIndex < 0 ||
            MonitorChoice.SelectedIndex < 0 || RateChoice.SelectedIndex < 0) return;
        Commit(Preferences with
        {
            Mode = (DisplayMode)ModeChoice.SelectedIndex,
            Coverage = (DisplayCoverage)MonitorChoice.SelectedIndex,
            Style = (SceneStyle)SceneChoice.SelectedIndex,
            FramesPerSecond = RateChoice.SelectedIndex == 1 ? 30 : 60,
            Intensity = IntensitySlider.Value / 100,
            OverlayOpacity = OpacitySlider.Value / 100,
            FlashIntensity = FlashSlider.Value / 100,
            RapidFlashes = RapidSwitch.IsChecked == true,
            ReducedMotion = MotionSwitch.IsChecked == true,
            ShowLyrics = LyricsSwitch.IsChecked == true,
            ShowTrack = TitleSwitch.IsChecked == true,
            LyricsOffsetMs = (int)(OffsetBox.Value ?? Preferences.LyricsOffsetMs)
        });
    }

    private void Commit(Settings next)
    {
        Preferences = next;
        UpdateLabels();
        PreferencesChanged?.Invoke(next);
    }

    private void UpdateLabels()
    {
        var scene = Scenes[Math.Max(0, (int)Preferences.Style - 1)];
        PreviewTitle.Text = scene.Name;
        PreviewDetail.Text = scene.Description;
        OpacityRow.IsVisible = Preferences.Mode == DisplayMode.Overlay;
        OpacityValue.Text = $"{OpacitySlider.Value:0}%";
        IntensityValue.Text = $"{IntensitySlider.Value:0}%";
        FlashValue.Text = $"{FlashSlider.Value:0}%";
        RapidSwitch.IsEnabled = !Preferences.ReducedMotion;
        ClearFolderButton.IsVisible = Preferences.LyricsDirectory is not null;
        LyricsFolder.IsVisible = Preferences.LyricsDirectory is not null;
        LyricsFolder.Text = Preferences.LyricsDirectory;
        ToolTip.SetTip(LyricsFolder, Preferences.LyricsDirectory);
        FolderButton.IsEnabled = Preferences.ShowLyrics;
        OffsetBox.IsEnabled = Preferences.ShowLyrics;
        UpdateLyricsActions();
    }

    private void UpdateLyricsActions()
    {
        LinkButton.IsEnabled = Preferences.ShowLyrics && track is not null;
        UnlinkButton.IsVisible = track is not null && Preferences.LinkedLyrics.ContainsKey(track.Key);
    }

    public void ShowState(Track? current, string audioStatus, string lyricsStatus, bool active, bool demo)
    {
        track = current;
        TrackTitle.Text = current?.Title ?? "Waiting for a media session";
        TrackDetail.Text = current is not null ? (current.Artist.Length > 0 ? current.Artist : current.Source)
            : active ? audioStatus : "Start music in your usual player";
        TrackState.Text = current is null ? (active ? "LISTENING" : "READY") : current.Playing ? "PLAYING" : "PAUSED";
        StartLabel.Text = active ? "Stop visuals" : "Start visuals";
        FooterStatus.Text = demo ? "SILENT PREVIEW" : active ? "VISUALS ON" : "VISUALS OFF";
        LyricsStatus.Text = !Preferences.ShowLyrics ? "Animated lyrics are off."
            : Preferences.LyricsDirectory is null && (current is null || !Preferences.LinkedLyrics.ContainsKey(current.Key))
                ? "Choose a folder of timestamped .lrc files."
                : lyricsStatus;
        UpdateLyricsActions();
    }

    public void ShowNotice(string? message, bool persistent = false)
    {
        if (persistent) persistentNotice = message;
        Notice.Text = message ?? persistentNotice;
        Notice.IsVisible = !string.IsNullOrEmpty(Notice.Text);
    }

    private async void ChooseFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var chosen = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose your synchronized lyrics folder",
                AllowMultiple = false
            });
            if (chosen.FirstOrDefault()?.TryGetLocalPath() is { } folder)
                Commit(Preferences with { LyricsDirectory = folder });
        }
        catch (Exception ex)
        {
            ShowNotice("The lyrics folder could not be opened.");
            AppLog.Write("Choosing a lyrics folder", ex);
        }
    }

    private async void ChooseFile(object? sender, RoutedEventArgs e)
    {
        if (track is not { } selected) return;
        try
        {
            var chosen = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Link synchronized lyrics to " + selected.Title,
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Synchronized lyrics") { Patterns = ["*.lrc"] }]
            });
            if (chosen.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
            var links = new Dictionary<string, string>(Preferences.LinkedLyrics, StringComparer.Ordinal)
            {
                [selected.Key] = path
            };
            Commit(Preferences with { LinkedLyrics = links });
        }
        catch (Exception ex)
        {
            ShowNotice("The .lrc file could not be opened.");
            AppLog.Write("Choosing lyrics", ex);
        }
    }

    private void Unlink()
    {
        if (track is null) return;
        var links = new Dictionary<string, string>(Preferences.LinkedLyrics, StringComparer.Ordinal);
        links.Remove(track.Key);
        Commit(Preferences with { LinkedLyrics = links });
    }
}
