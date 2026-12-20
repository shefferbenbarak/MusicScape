using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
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
    private static readonly LyricPositionMode[] PositionOptions =
    [
        LyricPositionMode.Adaptive, LyricPositionMode.TopLeft, LyricPositionMode.TopRight,
        LyricPositionMode.BottomLeft, LyricPositionMode.BottomRight, LyricPositionMode.TopEdge,
        LyricPositionMode.BottomEdge, LyricPositionMode.LeftEdge, LyricPositionMode.RightEdge,
        LyricPositionMode.Custom
    ];

    private Track? track;
    private readonly Func<SceneInput>? liveInput;
    private readonly SceneView previewView;
    private Window? largePreview;
    private bool previewLive;
    private bool ready;
    private string? persistentNotice;
    public Settings Preferences { get; private set; }
    public bool AllowClose { get; set; }
    public event Action<Settings>? PreferencesChanged;
    public event Action? StartRequested, PreviewRequested;

    public SettingsWindow(Settings initial, Func<SceneInput>? liveInput = null)
    {
        Preferences = initial;
        this.liveInput = liveInput;
        InitializeComponent();
        previewView = new SceneView(() => previewLive && this.liveInput is not null
            ? this.liveInput()
            : new SceneInput(Preferences, AudioFrame.Silence, null, null, true), preview: true);
        PreviewHost.Content = previewView;
        previewView.LyricDragged += OnLyricDragged;
        PreviewSourceChoice.SelectedIndex = 0;
        SetControls(initial);
        ready = true;
        UpdateLabels();

        foreach (var choice in new[] { ModeChoice, MonitorChoice, SceneChoice, VibeChoice, RateChoice, LyricPositionChoice,
            LyricMovementModeChoice, MaxWordsChoice, MaxLinesChoice, AlignmentChoice, LightningModeChoice })
            choice.SelectionChanged += (_, _) => OnControlsChanged();
        foreach (var slider in new[] { IntensitySlider, OpacitySlider, FlashSlider, EdgeWidthSlider, ParticleSlider,
            TypographySlider, OutlineIntensitySlider, OutlineThicknessSlider, OutlineGlowSlider, PulseSlider,
            VisualIntensitySlider, EdgeLightingSlider, ParticleSizeSlider, EventResponseSlider, AnimationAmplitudeSlider,
            ColorSaturationSlider, LyricSizeSlider, LyricMovementSlider, LyricPositionXSlider, LyricPositionYSlider,
            LyricMovementSpeedSlider, LyricMovementDirectionSlider, LyricAnimationSlider,
            LyricAnimationIntensitySlider, LyricOpacitySlider, LineSpacingSlider,
            WaveEffectIntensitySlider, AmbientGlowIntensitySlider, NeonOutlineIntensitySlider,
            EnergyBurstIntensitySlider, AuroraIntensitySlider, EmberIntensitySlider,
            LightningFractureIntensitySlider, LightningSensitivitySlider, LightningFrequencySlider,
            LightningMinLengthSlider, LightningMaxLengthSlider, LightningThicknessSlider,
            LightningBranchingSlider, LightningGlowSlider, LightningFadeSlider,
            LightningReactiveLengthSlider, LightningEdgeCoverageSlider })
            slider.ValueChanged += (_, _) => OnControlsChanged();
        foreach (var toggle in new[] { RapidSwitch, MotionSwitch, LyricsSwitch, TitleSwitch, ProgressiveSwitch, LimitWordsSwitch,
            WaveEffectSwitch, AmbientGlowEffectSwitch, NeonOutlineEffectSwitch, EnergyBurstEffectSwitch,
            AuroraEffectSwitch, EmberEffectSwitch, LightningFractureEffectSwitch })
            toggle.IsCheckedChanged += (_, _) => OnControlsChanged();
        OffsetBox.ValueChanged += (_, _) => OnControlsChanged();
        ToggleShortcutBox.TextChanged += (_, _) => OnControlsChanged();
        ExitShortcutBox.TextChanged += (_, _) => OnControlsChanged();
        PresetChoice.SelectionChanged += (_, _) => ApplySelectedPreset();
        PreviewSourceChoice.SelectionChanged += (_, _) =>
        {
            previewLive = PreviewSourceChoice.SelectedIndex == 1;
            previewView.Step();
            previewView.InvalidateVisual();
        };

        StartButton.Click += (_, _) => StartRequested?.Invoke();
        PreviewButton.Click += (_, _) => PreviewRequested?.Invoke();
        ExpandPreviewButton.Click += (_, _) => OpenLargePreview();
        ResetOverlayButton.Click += (_, _) => ResetOverlayDefaults();
        ResetLyricsButton.Click += (_, _) => ResetLyricsDefaults();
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
            MonitorChoice.SelectedIndex < 0 || RateChoice.SelectedIndex < 0 || LyricPositionChoice.SelectedIndex < 0 ||
            MaxWordsChoice.SelectedIndex < 0 || VibeChoice.SelectedIndex < 0 || MaxLinesChoice.SelectedIndex < 0 ||
            AlignmentChoice.SelectedIndex < 0 || LyricMovementModeChoice.SelectedIndex < 0 ||
            LightningModeChoice.SelectedIndex < 0) return;
        Commit(Preferences with
        {
            Mode = (DisplayMode)ModeChoice.SelectedIndex,
            Coverage = (DisplayCoverage)MonitorChoice.SelectedIndex,
            Style = (SceneStyle)SceneChoice.SelectedIndex,
            Vibe = (VibeStyle)VibeChoice.SelectedIndex,
            FramesPerSecond = RateChoice.SelectedIndex == 1 ? 30 : 60,
            Intensity = IntensitySlider.Value / 100,
            VisualIntensity = VisualIntensitySlider.Value / 100,
            VisualPreset = VisualPreset.Custom,
            OverlayOpacity = OpacitySlider.Value / 100,
            FlashIntensity = FlashSlider.Value / 100,
            EdgeEffectWidth = EdgeWidthSlider.Value / 100,
            EdgeLightingIntensity = EdgeLightingSlider.Value / 100,
            ParticleDensity = ParticleSlider.Value / 100,
            ParticleSize = ParticleSizeSlider.Value / 100,
            EventResponse = EventResponseSlider.Value / 100,
            AnimationAmplitude = AnimationAmplitudeSlider.Value / 100,
            ColorSaturation = ColorSaturationSlider.Value / 100,
            EdgeOutlineIntensity = OutlineIntensitySlider.Value / 100,
            EdgeOutlineThickness = OutlineThicknessSlider.Value / 100,
            EdgeOutlineGlow = OutlineGlowSlider.Value / 100,
            CircularPulseIntensity = PulseSlider.Value / 100,
            WaveEffect = WaveEffectSwitch.IsChecked == true,
            AmbientGlowEffect = AmbientGlowEffectSwitch.IsChecked == true,
            NeonOutlineEffect = NeonOutlineEffectSwitch.IsChecked == true,
            EnergyBurstEffect = EnergyBurstEffectSwitch.IsChecked == true,
            AuroraEffect = AuroraEffectSwitch.IsChecked == true,
            EmberEffect = EmberEffectSwitch.IsChecked == true,
            LightningFractureEffect = LightningFractureEffectSwitch.IsChecked == true,
            LightningMode = (LightningBehavior)LightningModeChoice.SelectedIndex,
            LightningSensitivity = LightningSensitivitySlider.Value / 100,
            LightningFrequency = LightningFrequencySlider.Value / 100,
            LightningMinLength = LightningMinLengthSlider.Value / 100,
            LightningMaxLength = Math.Max(LightningMinLengthSlider.Value, LightningMaxLengthSlider.Value) / 100,
            LightningThickness = LightningThicknessSlider.Value / 100,
            LightningBranching = LightningBranchingSlider.Value / 100,
            LightningGlow = LightningGlowSlider.Value / 100,
            LightningFade = LightningFadeSlider.Value / 100,
            LightningReactiveLength = LightningReactiveLengthSlider.Value / 100,
            LightningEdgeCoverage = LightningEdgeCoverageSlider.Value / 100,
            WaveEffectIntensity = WaveEffectIntensitySlider.Value / 100,
            AmbientGlowIntensity = AmbientGlowIntensitySlider.Value / 100,
            NeonOutlineIntensity = NeonOutlineIntensitySlider.Value / 100,
            EnergyBurstIntensity = EnergyBurstIntensitySlider.Value / 100,
            AuroraIntensity = AuroraIntensitySlider.Value / 100,
            EmberIntensity = EmberIntensitySlider.Value / 100,
            LightningFractureIntensity = LightningFractureIntensitySlider.Value / 100,
            LyricFontScale = LyricSizeSlider.Value / 100,
            LimitLyricWords = LimitWordsSwitch.IsChecked == true,
            MaxLyricWords = MaxWordsChoice.SelectedIndex switch { 0 => 4, 2 => 8, _ => 6 },
            MaxLyricLines = MaxLinesChoice.SelectedIndex + 1,
            LyricLineSpacing = LineSpacingSlider.Value / 100 * .60,
            LyricMovementIntensity = LyricMovementSlider.Value / 100,
            LyricPositionX = LyricPositionXSlider.Value / 100,
            LyricPositionY = LyricPositionYSlider.Value / 100,
            LyricMovementMode = (LyricMovementMode)LyricMovementModeChoice.SelectedIndex,
            LyricMovementSpeed = LyricMovementSpeedSlider.Value / 100 * 1.5,
            LyricMovementDirection = LyricMovementDirectionSlider.Value,
            LyricAnimationSpeed = .15 + LyricAnimationSlider.Value / 100 * 1.35,
            LyricAnimationIntensity = LyricAnimationIntensitySlider.Value / 100,
            LyricOpacity = LyricOpacitySlider.Value / 100,
            ProgressiveLyrics = ProgressiveSwitch.IsChecked == true,
            LyricPosition = PositionOptions[LyricPositionChoice.SelectedIndex],
            LyricAlignment = (LyricAlignmentMode)AlignmentChoice.SelectedIndex,
            TypographyIntensity = TypographySlider.Value / 100,
            RapidFlashes = RapidSwitch.IsChecked == true,
            ReducedMotion = MotionSwitch.IsChecked == true,
            ShowLyrics = LyricsSwitch.IsChecked == true,
            ShowTrack = TitleSwitch.IsChecked == true,
            LyricsOffsetMs = (int)(OffsetBox.Value ?? Preferences.LyricsOffsetMs),
            ToggleShortcut = (ToggleShortcutBox.Text ?? Preferences.ToggleShortcut).Trim(),
            ExitShortcut = (ExitShortcutBox.Text ?? Preferences.ExitShortcut).Trim()
        });
    }

    private void SetControls(Settings value)
    {
        ready = false;
        ModeChoice.SelectedIndex = (int)value.Mode;
        MonitorChoice.SelectedIndex = (int)value.Coverage;
        SceneChoice.SelectedIndex = (int)value.Style;
        PresetChoice.SelectedIndex = (int)value.VisualPreset;
        VibeChoice.SelectedIndex = (int)value.Vibe;
        RateChoice.SelectedIndex = value.FramesPerSecond == 30 ? 1 : 0;
        IntensitySlider.Value = value.Intensity * 100;
        VisualIntensitySlider.Value = value.VisualIntensity * 100;
        OpacitySlider.Value = value.OverlayOpacity * 100;
        FlashSlider.Value = value.FlashIntensity * 100;
        EdgeWidthSlider.Value = value.EdgeEffectWidth * 100;
        EdgeLightingSlider.Value = value.EdgeLightingIntensity * 100;
        ParticleSlider.Value = value.ParticleDensity * 100;
        ParticleSizeSlider.Value = value.ParticleSize * 100;
        EventResponseSlider.Value = value.EventResponse * 100;
        AnimationAmplitudeSlider.Value = value.AnimationAmplitude * 100;
        ColorSaturationSlider.Value = value.ColorSaturation * 100;
        TypographySlider.Value = value.TypographyIntensity * 100;
        OutlineIntensitySlider.Value = value.EdgeOutlineIntensity * 100;
        OutlineThicknessSlider.Value = value.EdgeOutlineThickness * 100;
        OutlineGlowSlider.Value = value.EdgeOutlineGlow * 100;
        PulseSlider.Value = value.CircularPulseIntensity * 100;
        WaveEffectSwitch.IsChecked = value.WaveEffect;
        AmbientGlowEffectSwitch.IsChecked = value.AmbientGlowEffect;
        NeonOutlineEffectSwitch.IsChecked = value.NeonOutlineEffect;
        EnergyBurstEffectSwitch.IsChecked = value.EnergyBurstEffect;
        AuroraEffectSwitch.IsChecked = value.AuroraEffect;
        EmberEffectSwitch.IsChecked = value.EmberEffect;
        LightningFractureEffectSwitch.IsChecked = value.LightningFractureEffect;
        LightningModeChoice.SelectedIndex = (int)value.LightningMode;
        WaveEffectIntensitySlider.Value = value.WaveEffectIntensity * 100;
        AmbientGlowIntensitySlider.Value = value.AmbientGlowIntensity * 100;
        NeonOutlineIntensitySlider.Value = value.NeonOutlineIntensity * 100;
        EnergyBurstIntensitySlider.Value = value.EnergyBurstIntensity * 100;
        AuroraIntensitySlider.Value = value.AuroraIntensity * 100;
        EmberIntensitySlider.Value = value.EmberIntensity * 100;
        LightningFractureIntensitySlider.Value = value.LightningFractureIntensity * 100;
        LightningSensitivitySlider.Value = value.LightningSensitivity * 100;
        LightningFrequencySlider.Value = value.LightningFrequency * 100;
        LightningMinLengthSlider.Value = value.LightningMinLength * 100;
        LightningMaxLengthSlider.Value = value.LightningMaxLength * 100;
        LightningThicknessSlider.Value = value.LightningThickness * 100;
        LightningBranchingSlider.Value = value.LightningBranching * 100;
        LightningGlowSlider.Value = value.LightningGlow * 100;
        LightningFadeSlider.Value = value.LightningFade * 100;
        LightningReactiveLengthSlider.Value = value.LightningReactiveLength * 100;
        LightningEdgeCoverageSlider.Value = value.LightningEdgeCoverage * 100;
        LyricSizeSlider.Value = value.LyricFontScale * 100;
        LimitWordsSwitch.IsChecked = value.LimitLyricWords;
        LyricPositionChoice.SelectedIndex = Math.Max(0, Array.IndexOf(PositionOptions, value.LyricPosition));
        MaxWordsChoice.SelectedIndex = value.MaxLyricWords == 4 ? 0 : value.MaxLyricWords == 8 ? 2 : 1;
        MaxLinesChoice.SelectedIndex = Math.Clamp(value.MaxLyricLines - 1, 0, 3);
        AlignmentChoice.SelectedIndex = (int)value.LyricAlignment;
        LyricMovementSlider.Value = value.LyricMovementIntensity * 100;
        LyricPositionXSlider.Value = value.LyricPositionX * 100;
        LyricPositionYSlider.Value = value.LyricPositionY * 100;
        LyricMovementModeChoice.SelectedIndex = (int)value.LyricMovementMode;
        LyricMovementSpeedSlider.Value = Math.Clamp(value.LyricMovementSpeed / 1.5 * 100, 0, 100);
        LyricMovementDirectionSlider.Value = value.LyricMovementDirection;
        LyricAnimationSlider.Value = Math.Clamp((value.LyricAnimationSpeed - .15) / 1.35 * 100, 0, 100);
        LyricAnimationIntensitySlider.Value = value.LyricAnimationIntensity * 100;
        LyricOpacitySlider.Value = value.LyricOpacity * 100;
        LineSpacingSlider.Value = value.LyricLineSpacing / .60 * 100;
        ProgressiveSwitch.IsChecked = value.ProgressiveLyrics;
        RapidSwitch.IsChecked = value.RapidFlashes;
        MotionSwitch.IsChecked = value.ReducedMotion;
        LyricsSwitch.IsChecked = value.ShowLyrics;
        TitleSwitch.IsChecked = value.ShowTrack;
        OffsetBox.Value = value.LyricsOffsetMs;
        ToggleShortcutBox.Text = value.ToggleShortcut;
        ExitShortcutBox.Text = value.ExitShortcut;
        ready = true;
        WaveEffectExpander.IsExpanded = value.WaveEffect;
        AmbientGlowExpander.IsExpanded = value.AmbientGlowEffect;
        NeonOutlineExpander.IsExpanded = value.NeonOutlineEffect;
        EnergyBurstExpander.IsExpanded = value.EnergyBurstEffect;
        AuroraExpander.IsExpanded = value.AuroraEffect;
        EmberExpander.IsExpanded = value.EmberEffect;
        LightningExpander.IsExpanded = value.LightningFractureEffect;
    }

    private void ApplySelectedPreset()
    {
        if (!ready || PresetChoice.SelectedIndex < 0) return;
        var preset = (VisualPreset)PresetChoice.SelectedIndex;
        if (preset == VisualPreset.Custom)
        {
            Commit(Preferences with { VisualPreset = VisualPreset.Custom });
            return;
        }
        var next = ApplyVisualPreset(Preferences, preset);
        SetControls(next);
        Commit(next);
    }

    private static Settings ApplyVisualPreset(Settings current, VisualPreset preset) => preset switch
    {
        VisualPreset.Minimal => current with
        {
            VisualPreset = preset, VisualIntensity = .18, OverlayOpacity = .25, EdgeEffectWidth = .06,
            EdgeLightingIntensity = .28, ParticleDensity = .12, ParticleSize = .55, EventResponse = .25,
            AnimationAmplitude = .25, ColorSaturation = .45, EdgeOutlineIntensity = .15,
            EdgeOutlineThickness = .20, EdgeOutlineGlow = .25, CircularPulseIntensity = .18,
            LyricFontScale = .30, LyricMovementIntensity = .08, LyricAnimationSpeed = .45,
            LyricAnimationIntensity = .25, LyricOpacity = .55, TypographyIntensity = .30
        },
        VisualPreset.Subtle => current with
        {
            VisualPreset = preset, VisualIntensity = .38, OverlayOpacity = .42, EdgeEffectWidth = .10,
            EdgeLightingIntensity = .52, ParticleDensity = .30, ParticleSize = .75, EventResponse = .48,
            AnimationAmplitude = .62, ColorSaturation = .52, EdgeOutlineIntensity = .38,
            EdgeOutlineThickness = .35, EdgeOutlineGlow = .45, CircularPulseIntensity = .38,
            LyricFontScale = .40, LyricMovementIntensity = .16, LyricAnimationSpeed = .60,
            LyricAnimationIntensity = .42, LyricOpacity = .68, TypographyIntensity = .45
        },
        VisualPreset.Balanced => current with
        {
            VisualPreset = preset, VisualIntensity = .68, OverlayOpacity = .66, EdgeEffectWidth = .14,
            EdgeLightingIntensity = .82, ParticleDensity = .68, ParticleSize = .92, EventResponse = .78,
            AnimationAmplitude = .74, ColorSaturation = .82, EdgeOutlineIntensity = .66,
            EdgeOutlineThickness = .48, EdgeOutlineGlow = .72, CircularPulseIntensity = .78,
            LyricFontScale = .45, LyricMovementIntensity = .32, LyricAnimationSpeed = .72,
            LyricAnimationIntensity = .68, LyricOpacity = .88, TypographyIntensity = .68
        },
        VisualPreset.Immersive => current with
        {
            VisualPreset = preset, VisualIntensity = .86, OverlayOpacity = .82, EdgeEffectWidth = .22,
            EdgeLightingIntensity = 1.15, ParticleDensity = .90, ParticleSize = 1.25, EventResponse = 1.25,
            AnimationAmplitude = 1.18, ColorSaturation = 1.05, EdgeOutlineIntensity = .86,
            EdgeOutlineThickness = .70, EdgeOutlineGlow = 1, CircularPulseIntensity = .92,
            LyricFontScale = .52, LyricMovementIntensity = .48, LyricAnimationSpeed = .95,
            LyricAnimationIntensity = 1.15, LyricOpacity = .94, TypographyIntensity = .82
        },
        VisualPreset.Intense => current with
        {
            VisualPreset = preset, VisualIntensity = 1, OverlayOpacity = .95, EdgeEffectWidth = .32,
            EdgeLightingIntensity = 1.55, ParticleDensity = 1, ParticleSize = 1.75, EventResponse = 1.70,
            AnimationAmplitude = 1.70, ColorSaturation = 1.35, EdgeOutlineIntensity = 1,
            EdgeOutlineThickness = 1, EdgeOutlineGlow = 1.35, CircularPulseIntensity = 1,
            LyricFontScale = .60, LyricMovementIntensity = .72, LyricAnimationSpeed = 1.25,
            LyricAnimationIntensity = 1.60, LyricOpacity = 1, TypographyIntensity = 1
        },
        _ => current with { VisualPreset = VisualPreset.Custom }
    };

    private void ResetOverlayDefaults()
    {
        var defaults = new Settings();
        var next = Preferences with
        {
            VisualIntensity = defaults.VisualIntensity, VisualPreset = VisualPreset.Custom,
            OverlayOpacity = defaults.OverlayOpacity, EdgeEffectWidth = defaults.EdgeEffectWidth,
            EdgeLightingIntensity = defaults.EdgeLightingIntensity, ParticleDensity = defaults.ParticleDensity,
            ParticleSize = defaults.ParticleSize, EventResponse = defaults.EventResponse,
            AnimationAmplitude = defaults.AnimationAmplitude, ColorSaturation = defaults.ColorSaturation,
            EdgeOutlineIntensity = defaults.EdgeOutlineIntensity, EdgeOutlineThickness = defaults.EdgeOutlineThickness,
            EdgeOutlineGlow = defaults.EdgeOutlineGlow, CircularPulseIntensity = defaults.CircularPulseIntensity,
            TypographyIntensity = defaults.TypographyIntensity,
            WaveEffect = defaults.WaveEffect, AmbientGlowEffect = defaults.AmbientGlowEffect,
            NeonOutlineEffect = defaults.NeonOutlineEffect, EnergyBurstEffect = defaults.EnergyBurstEffect,
            AuroraEffect = defaults.AuroraEffect, EmberEffect = defaults.EmberEffect,
            LightningFractureEffect = defaults.LightningFractureEffect,
            LightningMode = defaults.LightningMode, LightningSensitivity = defaults.LightningSensitivity,
            LightningFrequency = defaults.LightningFrequency, LightningMinLength = defaults.LightningMinLength,
            LightningMaxLength = defaults.LightningMaxLength, LightningThickness = defaults.LightningThickness,
            LightningBranching = defaults.LightningBranching, LightningGlow = defaults.LightningGlow,
            LightningFade = defaults.LightningFade, LightningReactiveLength = defaults.LightningReactiveLength,
            LightningEdgeCoverage = defaults.LightningEdgeCoverage,
            WaveEffectIntensity = defaults.WaveEffectIntensity, AmbientGlowIntensity = defaults.AmbientGlowIntensity,
            NeonOutlineIntensity = defaults.NeonOutlineIntensity, EnergyBurstIntensity = defaults.EnergyBurstIntensity,
            AuroraIntensity = defaults.AuroraIntensity, EmberIntensity = defaults.EmberIntensity,
            LightningFractureIntensity = defaults.LightningFractureIntensity
        };
        SetControls(next);
        Commit(next);
    }

    private void ResetLyricsDefaults()
    {
        var defaults = new Settings();
        var next = Preferences with
        {
            VisualPreset = VisualPreset.Custom, LyricFontScale = defaults.LyricFontScale,
            MaxLyricWords = defaults.MaxLyricWords, MaxLyricLines = defaults.MaxLyricLines,
            LimitLyricWords = defaults.LimitLyricWords,
            LyricLineSpacing = defaults.LyricLineSpacing, LyricMovementIntensity = defaults.LyricMovementIntensity,
            LyricAnimationSpeed = defaults.LyricAnimationSpeed, LyricAnimationIntensity = defaults.LyricAnimationIntensity,
            LyricPositionX = defaults.LyricPositionX, LyricPositionY = defaults.LyricPositionY,
            LyricMovementMode = defaults.LyricMovementMode, LyricMovementSpeed = defaults.LyricMovementSpeed,
            LyricMovementDirection = defaults.LyricMovementDirection,
            LyricOpacity = defaults.LyricOpacity, ProgressiveLyrics = defaults.ProgressiveLyrics,
            LyricPosition = defaults.LyricPosition, LyricAlignment = defaults.LyricAlignment,
            TypographyIntensity = defaults.TypographyIntensity
        };
        SetControls(next);
        Commit(next);
    }

    private void OnLyricDragged(double x, double y)
    {
        var next = Preferences with
        {
            LyricPosition = LyricPositionMode.Custom,
            LyricPositionX = Math.Clamp(x, .05, .95),
            LyricPositionY = Math.Clamp(y, .05, .95),
            VisualPreset = Preferences.VisualPreset
        };
        Commit(next);
    }

    private void OpenLargePreview()
    {
        if (largePreview is not null)
        {
            largePreview.Activate();
            return;
        }
        var scene = new SceneView(() => previewLive && liveInput is not null
            ? liveInput()
            : new SceneInput(Preferences, AudioFrame.Silence, null, null, true), preview: true);
        largePreview = new Window
        {
            Title = "MusicScape live preview",
            Width = 1280,
            Height = 760,
            MinWidth = 720,
            MinHeight = 420,
            Background = Brushes.Black,
            Content = scene,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        largePreview.Closed += (_, _) => largePreview = null;
        largePreview.Show(this);
    }

    private void Commit(Settings next)
    {
        var previous = Preferences;
        Preferences = next;
        SyncEffectSections(previous, next);
        UpdateLabels();
        previewView.Step();
        previewView.InvalidateVisual();
        PreferencesChanged?.Invoke(next);
    }

    private void SyncEffectSections(Settings previous, Settings next)
    {
        if (previous.WaveEffect != next.WaveEffect) WaveEffectExpander.IsExpanded = next.WaveEffect;
        if (previous.AmbientGlowEffect != next.AmbientGlowEffect) AmbientGlowExpander.IsExpanded = next.AmbientGlowEffect;
        if (previous.NeonOutlineEffect != next.NeonOutlineEffect) NeonOutlineExpander.IsExpanded = next.NeonOutlineEffect;
        if (previous.EnergyBurstEffect != next.EnergyBurstEffect) EnergyBurstExpander.IsExpanded = next.EnergyBurstEffect;
        if (previous.AuroraEffect != next.AuroraEffect) AuroraExpander.IsExpanded = next.AuroraEffect;
        if (previous.EmberEffect != next.EmberEffect) EmberExpander.IsExpanded = next.EmberEffect;
        if (previous.LightningFractureEffect != next.LightningFractureEffect)
            LightningExpander.IsExpanded = next.LightningFractureEffect;
        if (!next.WaveEffect) WaveEffectExpander.IsExpanded = false;
        if (!next.AmbientGlowEffect) AmbientGlowExpander.IsExpanded = false;
        if (!next.NeonOutlineEffect) NeonOutlineExpander.IsExpanded = false;
        if (!next.EnergyBurstEffect) EnergyBurstExpander.IsExpanded = false;
        if (!next.AuroraEffect) AuroraExpander.IsExpanded = false;
        if (!next.EmberEffect) EmberExpander.IsExpanded = false;
        if (!next.LightningFractureEffect) LightningExpander.IsExpanded = false;
    }

    private void UpdateLabels()
    {
        var scene = Scenes[Math.Max(0, (int)Preferences.Style - 1)];
        PreviewTitle.Text = scene.Name;
        PreviewDetail.Text = scene.Description;
        var wasReady = ready;
        ready = false;
        PresetChoice.SelectedIndex = (int)Preferences.VisualPreset;
        LyricMovementModeChoice.SelectedIndex = (int)Preferences.LyricMovementMode;
        LyricPositionXSlider.Value = Preferences.LyricPositionX * 100;
        LyricPositionYSlider.Value = Preferences.LyricPositionY * 100;
        LyricMovementSpeedSlider.Value = Math.Clamp(Preferences.LyricMovementSpeed / 1.5 * 100, 0, 100);
        LyricMovementDirectionSlider.Value = Preferences.LyricMovementDirection;
        ready = wasReady;
        OverlaySettingsPanel.IsVisible = true;
        OpacityValue.Text = $"{OpacitySlider.Value:0}%";
        VisualIntensityValue.Text = $"{VisualIntensitySlider.Value:0}%";
        IntensityValue.Text = $"{IntensitySlider.Value:0}%";
        FlashValue.Text = $"{FlashSlider.Value:0}%";
        EdgeWidthValue.Text = $"{EdgeWidthSlider.Value:0}%";
        EdgeLightingValue.Text = $"{EdgeLightingSlider.Value:0}%";
        ParticleValue.Text = $"{ParticleSlider.Value:0}%";
        ParticleSizeValue.Text = $"{ParticleSizeSlider.Value:0}%";
        EventResponseValue.Text = $"{EventResponseSlider.Value:0}%";
        AnimationAmplitudeValue.Text = $"{AnimationAmplitudeSlider.Value:0}%";
        ColorSaturationValue.Text = $"{ColorSaturationSlider.Value:0}%";
        TypographyValue.Text = $"{TypographySlider.Value:0}%";
        OutlineIntensityValue.Text = $"{OutlineIntensitySlider.Value:0}%";
        OutlineThicknessValue.Text = $"{OutlineThicknessSlider.Value:0}%";
        OutlineGlowValue.Text = $"{OutlineGlowSlider.Value:0}%";
        PulseValue.Text = $"{PulseSlider.Value:0}%";
        LyricSizeValue.Text = $"{LyricSizeSlider.Value:0}%";
        LyricMovementValue.Text = $"{LyricMovementSlider.Value:0}%";
        LyricAnimationValue.Text = $"{(.15 + LyricAnimationSlider.Value / 100 * 1.35):0.00}×";
        LyricAnimationIntensityValue.Text = $"{LyricAnimationIntensitySlider.Value:0}%";
        LyricOpacityValue.Text = $"{LyricOpacitySlider.Value:0}%";
        LineSpacingValue.Text = $"{LineSpacingSlider.Value:0}%";
        LyricPositionXValue.Text = $"{LyricPositionXSlider.Value:0}%";
        LyricPositionYValue.Text = $"{LyricPositionYSlider.Value:0}%";
        LyricMovementSpeedValue.Text = $"{Preferences.LyricMovementSpeed:0.00}×";
        LyricMovementDirectionValue.Text = $"{LyricMovementDirectionSlider.Value:0}°";
        MaxWordsChoice.IsEnabled = Preferences.LimitLyricWords;
        ProgressiveSwitch.IsEnabled = Preferences.LimitLyricWords;
        var customPosition = Preferences.LyricPosition == LyricPositionMode.Custom;
        LyricPositionXSlider.IsEnabled = customPosition;
        LyricPositionYSlider.IsEnabled = customPosition;
        var movementMode = Preferences.LyricMovementMode;
        LyricMovementSlider.IsEnabled = movementMode != LyricMovementMode.Static;
        LyricMovementSpeedSlider.IsEnabled = movementMode != LyricMovementMode.Static;
        LyricMovementDirectionSlider.IsEnabled = movementMode == LyricMovementMode.Slide;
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
            : current is null
                ? "Automatic lookup starts when a song is detected; manual .lrc files remain supported."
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
