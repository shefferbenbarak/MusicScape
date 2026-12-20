using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicScape;

internal enum DisplayMode { Fullscreen, Overlay }
internal enum DisplayCoverage { All, Primary }
internal enum SceneStyle { Automatic, Corona, Tides, Prism, Orbit }
internal enum LyricPositionMode
{
    Adaptive, Edges, Corners, Custom,
    TopLeft, TopRight, BottomLeft, BottomRight, TopEdge, BottomEdge, LeftEdge, RightEdge
}
    internal enum LyricMovementMode { Static, Drift, Slide, Adaptive }
internal enum LyricAlignmentMode { Automatic, Left, Center, Right }
internal enum LightningBehavior { Impact, Reactive }
internal enum VibeStyle { Automatic, Aggressive, Emotional, Dreamy, Dark, Energetic, Calm, Cinematic }
internal enum VisualPreset { Custom, Minimal, Subtle, Balanced, Immersive, Intense }

internal sealed record Settings
{
    public DisplayMode Mode { get; init; } = DisplayMode.Fullscreen;
    public DisplayCoverage Coverage { get; init; } = DisplayCoverage.All;
    public SceneStyle Style { get; init; } = SceneStyle.Automatic;
    public double Intensity { get; init; } = .76;
    public double VisualIntensity { get; init; } = .68;
    public VisualPreset VisualPreset { get; init; } = VisualPreset.Balanced;
    public double OverlayOpacity { get; init; } = .66;
    public double FlashIntensity { get; init; } = .32;
    public bool RapidFlashes { get; init; }
    public bool ReducedMotion { get; init; }
    public bool ShowLyrics { get; init; } = true;
    public bool ShowTrack { get; init; } = true;
    public int FramesPerSecond { get; init; } = 60;
    public int LyricsOffsetMs { get; init; }
    public double EdgeEffectWidth { get; init; } = .14;
    public double EdgeLightingIntensity { get; init; } = .82;
    public double ParticleDensity { get; init; } = .68;
    public double ParticleSize { get; init; } = .92;
    public double EventResponse { get; init; } = .78;
    public double AnimationAmplitude { get; init; } = .74;
    public double ColorSaturation { get; init; } = .82;
    public double LyricFontScale { get; init; } = .45;
    public bool LimitLyricWords { get; init; } = true;
    public int MaxLyricWords { get; init; } = 6;
    public int MaxLyricLines { get; init; } = 2;
    public double LyricLineSpacing { get; init; } = .18;
    public double LyricMovementIntensity { get; init; } = .32;
    public double LyricAnimationSpeed { get; init; } = .72;
    public double LyricAnimationIntensity { get; init; } = .68;
    public double LyricPositionX { get; init; } = .50;
    public double LyricPositionY { get; init; } = .82;
    public LyricMovementMode LyricMovementMode { get; init; } = LyricMovementMode.Drift;
    public double LyricMovementSpeed { get; init; } = .45;
    public double LyricMovementDirection { get; init; }
    public double LyricOpacity { get; init; } = .88;
    public bool ProgressiveLyrics { get; init; }
    public LyricPositionMode LyricPosition { get; init; } = LyricPositionMode.Adaptive;
    public LyricAlignmentMode LyricAlignment { get; init; } = LyricAlignmentMode.Automatic;
    public double TypographyIntensity { get; init; } = .68;
    public VibeStyle Vibe { get; init; } = VibeStyle.Automatic;
    public double EdgeOutlineIntensity { get; init; } = .66;
    public double EdgeOutlineThickness { get; init; } = .48;
    public double EdgeOutlineGlow { get; init; } = .72;
    public double CircularPulseIntensity { get; init; } = .78;
    public bool WaveEffect { get; init; } = true;
    public bool AmbientGlowEffect { get; init; } = true;
    public bool NeonOutlineEffect { get; init; } = true;
    public bool EnergyBurstEffect { get; init; }
    public bool AuroraEffect { get; init; }
    public bool EmberEffect { get; init; } = true;
    public bool LightningFractureEffect { get; init; }
    public LightningBehavior LightningMode { get; init; } = LightningBehavior.Impact;
    public double LightningSensitivity { get; init; } = .72;
    public double LightningFrequency { get; init; } = .28;
    public double LightningMinLength { get; init; } = .28;
    public double LightningMaxLength { get; init; } = .72;
    public double LightningThickness { get; init; } = .52;
    public double LightningBranching { get; init; } = .42;
    public double LightningGlow { get; init; } = .82;
    public double LightningFade { get; init; } = .58;
    public double LightningReactiveLength { get; init; } = .78;
    public double LightningEdgeCoverage { get; init; } = .58;
    public double WaveEffectIntensity { get; init; } = .72;
    public double AmbientGlowIntensity { get; init; } = .72;
    public double NeonOutlineIntensity { get; init; } = .72;
    public double EnergyBurstIntensity { get; init; } = .68;
    public double AuroraIntensity { get; init; } = .62;
    public double EmberIntensity { get; init; } = .68;
    public double LightningFractureIntensity { get; init; } = .62;
    public string ToggleShortcut { get; init; } = "Ctrl+Alt+M";
    public string ExitShortcut { get; init; } = "Ctrl+Alt+Esc";
    public string? LyricsDirectory { get; init; }
    public Dictionary<string, string> LinkedLyrics { get; init; } = new(StringComparer.Ordinal);
}

internal static class SettingsStore
{
    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MusicScape");
    private static string PathName => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(PathName) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathName), Json) is { } s)
            {
                return s with
                {
                    Mode = Enum.IsDefined(s.Mode) ? s.Mode : DisplayMode.Fullscreen,
                    Coverage = Enum.IsDefined(s.Coverage) ? s.Coverage : DisplayCoverage.All,
                    Style = Enum.IsDefined(s.Style) ? s.Style : SceneStyle.Automatic,
                    Intensity = Math.Clamp(s.Intensity, 0, 1),
                    VisualIntensity = Math.Clamp(s.VisualIntensity, 0, 1),
                    VisualPreset = Enum.IsDefined(s.VisualPreset) ? s.VisualPreset : VisualPreset.Custom,
                    OverlayOpacity = Math.Clamp(s.OverlayOpacity, 0, 1),
                    FlashIntensity = Math.Clamp(s.FlashIntensity, 0, 1),
                    FramesPerSecond = s.FramesPerSecond == 30 ? 30 : 60,
                    LyricsOffsetMs = Math.Clamp(s.LyricsOffsetMs, -3000, 3000),
                    EdgeEffectWidth = Math.Clamp(s.EdgeEffectWidth, .03, .34),
                    EdgeLightingIntensity = Math.Clamp(s.EdgeLightingIntensity, 0, 1.8),
                    ParticleDensity = Math.Clamp(s.ParticleDensity, 0, 1),
                    ParticleSize = Math.Clamp(s.ParticleSize, .25, 2.5),
                    EventResponse = Math.Clamp(s.EventResponse, 0, 2),
                    AnimationAmplitude = Math.Clamp(s.AnimationAmplitude, 0, 2),
                    ColorSaturation = Math.Clamp(s.ColorSaturation, 0, 1.8),
                    LyricFontScale = Math.Clamp(s.LyricFontScale, .22, .92),
                    LimitLyricWords = s.LimitLyricWords,
                    MaxLyricWords = s.MaxLyricWords is 4 or 6 or 8 ? s.MaxLyricWords : 6,
                    MaxLyricLines = Math.Clamp(s.MaxLyricLines, 1, 4),
                    LyricLineSpacing = Math.Clamp(s.LyricLineSpacing, 0, .60),
                    LyricMovementIntensity = Math.Clamp(s.LyricMovementIntensity, 0, 1),
                    LyricAnimationSpeed = Math.Clamp(s.LyricAnimationSpeed, .15, 1.5),
                    LyricAnimationIntensity = Math.Clamp(s.LyricAnimationIntensity, 0, 1.8),
                    LyricPositionX = Math.Clamp(s.LyricPositionX, .02, .98),
                    LyricPositionY = Math.Clamp(s.LyricPositionY, .02, .98),
                    LyricMovementMode = Enum.IsDefined(s.LyricMovementMode) ? s.LyricMovementMode : LyricMovementMode.Drift,
                    LyricMovementSpeed = Math.Clamp(s.LyricMovementSpeed, 0, 1.5),
                    LyricMovementDirection = Math.Clamp(s.LyricMovementDirection, 0, 360),
                    LyricOpacity = Math.Clamp(s.LyricOpacity, 0, 1),
                    LyricPosition = s.LyricPosition switch
                    {
                        LyricPositionMode.Edges => LyricPositionMode.BottomEdge,
                        LyricPositionMode.Corners => LyricPositionMode.BottomLeft,
                        _ when Enum.IsDefined(s.LyricPosition) => s.LyricPosition,
                        _ => LyricPositionMode.Adaptive
                    },
                    LyricAlignment = Enum.IsDefined(s.LyricAlignment) ? s.LyricAlignment : LyricAlignmentMode.Automatic,
                    TypographyIntensity = Math.Clamp(s.TypographyIntensity, 0, 1),
                    Vibe = Enum.IsDefined(s.Vibe) ? s.Vibe : VibeStyle.Automatic,
                    EdgeOutlineIntensity = Math.Clamp(s.EdgeOutlineIntensity, 0, 1),
                    EdgeOutlineThickness = Math.Clamp(s.EdgeOutlineThickness, 0, 1),
                    EdgeOutlineGlow = Math.Clamp(s.EdgeOutlineGlow, 0, 1),
                    CircularPulseIntensity = Math.Clamp(s.CircularPulseIntensity, 0, 1),
                    WaveEffectIntensity = Math.Clamp(s.WaveEffectIntensity, 0, 1),
                    AmbientGlowIntensity = Math.Clamp(s.AmbientGlowIntensity, 0, 1),
                    NeonOutlineIntensity = Math.Clamp(s.NeonOutlineIntensity, 0, 1),
                    EnergyBurstIntensity = Math.Clamp(s.EnergyBurstIntensity, 0, 1),
                    AuroraIntensity = Math.Clamp(s.AuroraIntensity, 0, 1),
                    EmberIntensity = Math.Clamp(s.EmberIntensity, 0, 1),
                    LightningFractureIntensity = Math.Clamp(s.LightningFractureIntensity, 0, 1),
                    LightningMode = Enum.IsDefined(s.LightningMode) ? s.LightningMode : LightningBehavior.Impact,
                    LightningSensitivity = Math.Clamp(s.LightningSensitivity, 0, 1),
                    LightningFrequency = Math.Clamp(s.LightningFrequency, 0, 1),
                    LightningMinLength = Math.Clamp(s.LightningMinLength, .08, .90),
                    LightningMaxLength = Math.Clamp(Math.Max(s.LightningMaxLength, s.LightningMinLength), .12, 1),
                    LightningThickness = Math.Clamp(s.LightningThickness, .05, 1),
                    LightningBranching = Math.Clamp(s.LightningBranching, 0, 1),
                    LightningGlow = Math.Clamp(s.LightningGlow, 0, 1),
                    LightningFade = Math.Clamp(s.LightningFade, .08, 1),
                    LightningReactiveLength = Math.Clamp(s.LightningReactiveLength, 0, 1),
                    LightningEdgeCoverage = Math.Clamp(s.LightningEdgeCoverage, .10, 1),
                    ToggleShortcut = string.IsNullOrWhiteSpace(s.ToggleShortcut) ? "Ctrl+Alt+M" : s.ToggleShortcut.Trim(),
                    ExitShortcut = string.IsNullOrWhiteSpace(s.ExitShortcut) ? "Ctrl+Alt+Esc" : s.ExitShortcut.Trim(),
                    LinkedLyrics = s.LinkedLyrics ?? new(StringComparer.Ordinal)
                };
            }
        }
        catch (Exception ex) { AppLog.Write("Loading preferences", ex); }
        return new Settings();
    }

    public static bool Save(Settings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = PathName + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, PathName, true);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("Saving preferences", ex);
            return false;
        }
    }
}

internal static class AppLog
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, DateTime> Last = new(StringComparer.Ordinal);

    public static void Write(string operation, Exception error)
    {
        try
        {
            lock (Gate)
            {
                if (Last.TryGetValue(operation, out var previous) && DateTime.UtcNow - previous < TimeSpan.FromSeconds(20)) return;
                Last[operation] = DateTime.UtcNow;
                Directory.CreateDirectory(SettingsStore.Folder);
                var path = Path.Combine(SettingsStore.Folder, "MusicScape.log");
                if (File.Exists(path) && new FileInfo(path).Length > 256_000) File.Delete(path);
                File.AppendAllText(path, $"{DateTimeOffset.Now:O}  {operation}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
