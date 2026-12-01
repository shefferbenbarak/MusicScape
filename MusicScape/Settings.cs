using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicScape;

internal enum DisplayMode { Fullscreen, Overlay }
internal enum DisplayCoverage { All, Primary }
internal enum SceneStyle { Automatic, Corona, Tides, Prism, Orbit }

internal sealed record Settings
{
    public DisplayMode Mode { get; init; } = DisplayMode.Fullscreen;
    public DisplayCoverage Coverage { get; init; } = DisplayCoverage.All;
    public SceneStyle Style { get; init; } = SceneStyle.Automatic;
    public double Intensity { get; init; } = .76;
    public double OverlayOpacity { get; init; } = .66;
    public double FlashIntensity { get; init; } = .32;
    public bool RapidFlashes { get; init; }
    public bool ReducedMotion { get; init; }
    public bool ShowLyrics { get; init; } = true;
    public bool ShowTrack { get; init; } = true;
    public int FramesPerSecond { get; init; } = 60;
    public int LyricsOffsetMs { get; init; }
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
                    OverlayOpacity = Math.Clamp(s.OverlayOpacity, .15, 1),
                    FlashIntensity = Math.Clamp(s.FlashIntensity, 0, 1),
                    FramesPerSecond = s.FramesPerSecond == 30 ? 30 : 60,
                    LyricsOffsetMs = Math.Clamp(s.LyricsOffsetMs, -3000, 3000),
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
