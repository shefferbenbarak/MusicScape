using System.Numerics;
using MusicScape.Audio;
using MusicScape.Media;

namespace MusicScape.Visuals;

internal readonly record struct ScenePalette(Vector3 Ink, Vector3 Accent, Vector3 Light)
{
    public static ScenePalette Blend(ScenePalette a, ScenePalette b, float t) =>
        new(Vector3.Lerp(a.Ink, b.Ink, t), Vector3.Lerp(a.Accent, b.Accent, t), Vector3.Lerp(a.Light, b.Light, t));

    public static ScenePalette FromHex(uint ink, uint accent, uint light) => new(Color(ink), Color(accent), Color(light));

    private static Vector3 Color(uint rgb) => new((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
}

internal readonly record struct SceneFrame(
    float Time, float Bass, float Mid, float Treble, float Energy, float Pulse, float Flash, float Motion,
    float Seed, float PreviousSeed, int Scene, int PreviousScene, float Dissolve, float Variant,
    ScenePalette Palette, bool Overlay, float OverlayOpacity);

internal sealed class SceneMotion
{
    private static readonly ScenePalette[] Palettes =
    [
        ScenePalette.FromHex(0x372046, 0xC64F7E, 0xFFD1AA),
        ScenePalette.FromHex(0x112C49, 0x198D9C, 0xB5F9E3),
        ScenePalette.FromHex(0x2A2050, 0x7854D1, 0xE7C2FF),
        ScenePalette.FromHex(0x2E241F, 0xBD542E, 0xFFE1A5),
        ScenePalette.FromHex(0x142246, 0x4C79D7, 0xB9DCF9),
        ScenePalette.FromHex(0x3D1935, 0xB83783, 0xFFBFE1),
        ScenePalette.FromHex(0x182D27, 0x466E51, 0xE2EFAC)
    ];

    private string? identity;
    private bool initialized;
    private uint fingerprint = 29422;
    private long beat, section;
    private double time, elapsed, sinceScene = 12, sinceTransition = 12;
    private float bass, mid, treble, energy, pulse, flash;
    private float seed = .31f, previousSeed = .31f;
    private int scene, previousScene;
    private ScenePalette palette = Palettes[0];

    public SceneFrame Advance(double delta, Settings settings, AudioFrame input, Track? track, bool demo, bool preview, float variant)
    {
        delta = Math.Clamp(delta, 0, .10);
        elapsed += delta;
        sinceScene += delta;
        sinceTransition += delta;
        if (demo) input = DemoAudio(elapsed);
        var valid = demo || input.IsRecent;
        var strength = (float)settings.Intensity;
        bass = Follow(bass, valid ? input.Bass * strength : 0, delta, .14);
        mid = Follow(mid, valid ? input.Mid * strength : 0, delta, .17);
        treble = Follow(treble, valid ? input.Treble * strength : 0, delta, .17);
        energy = Follow(energy, valid ? input.Intensity * strength : 0, delta, .38);
        var moving = settings.ReducedMotion ? .24f : 1f;
        time += delta * moving * (.56 + strength * .23 + energy * .49 + Math.Clamp(input.Tempo / 500, 0, .32));

        if (track?.Identity != identity && !demo)
        {
            identity = track?.Identity;
            if (identity is not null)
            {
                fingerprint = Hash(identity);
                SetScene(settings.Style == SceneStyle.Automatic ? (int)(fingerprint % 4) : (int)settings.Style - 1,
                    Math.Max(.04f, (fingerprint % 997) / 997f));
                sinceTransition = 0;
            }
        }

        if (valid && input.Beat != beat)
        {
            if (input.Beat > beat)
            {
                pulse = Math.Min(.82f, strength * moving * (.24f + bass * .62f));
                if (settings.RapidFlashes && !settings.ReducedMotion)
                    flash = Math.Clamp((float)settings.FlashIntensity * (.38f + treble * .82f), 0, 1);
            }
            beat = input.Beat;
        }
        if (valid && input.Transition != section)
        {
            if (input.Transition > section && sinceTransition > 9 && settings.Style == SceneStyle.Automatic && !preview)
            {
                var shift = input.Brightness > .43 ? (energy > .59 ? 2 : 3) : (energy > .61 ? 0 : 1);
                if (shift == scene) shift = (scene + 1 + (int)(fingerprint % 2)) % 4;
                SetScene(shift, (seed + .173f) % 1);
                sinceTransition = 0;
            }
            section = input.Transition;
        }
        if (settings.Style != SceneStyle.Automatic && scene != (int)settings.Style - 1)
            SetScene((int)settings.Style - 1, seed);
        else if (preview && settings.Style == SceneStyle.Automatic && scene != 0)
            SetScene(0, .31f);

        var mood = input.Brightness > .43 ? 1 : 0;
        var homeColor = demo ? scene : (int)((fingerprint >> 7) % Palettes.Length);
        var neighboringColor = (homeColor + 1 + mood * 2) % Palettes.Length;
        var target = ScenePalette.Blend(Palettes[homeColor], Palettes[neighboringColor], (float)
            Math.Clamp((energy * .26 + input.Brightness * .26 + treble * .13) * strength, 0, .49));
        if (!initialized)
        {
            sinceScene = 12;
            palette = target;
            initialized = true;
        }
        else
        {
            palette = ScenePalette.Blend(palette, target, (float)(1 - Math.Exp(-delta / 1.35)));
        }
        var dissolve = (float)Math.Clamp(sinceScene / (settings.ReducedMotion ? 2.8 : 1.85), 0, 1);
        dissolve = dissolve * dissolve * (3 - 2 * dissolve);
        pulse = Follow(pulse, 0, delta, .33);
        flash = settings.RapidFlashes && !settings.ReducedMotion ? Follow(flash, 0, delta, .075) : 0;
        var softPulse = pulse * (float)settings.FlashIntensity;
        return new SceneFrame((float)time, bass, mid, treble, energy, softPulse, flash, moving, seed,
            previousSeed, scene, previousScene, dissolve, variant, palette,
            !preview && settings.Mode == DisplayMode.Overlay, (float)settings.OverlayOpacity);
    }

    private void SetScene(int next, float nextSeed)
    {
        previousScene = scene;
        previousSeed = seed;
        scene = next;
        seed = nextSeed;
        sinceScene = 0;
    }

    internal static AudioFrame DemoAudio(double seconds)
    {
        const double beatLength = .5357142857;
        var count = (long)(seconds / beatLength);
        var attack = Math.Exp(-(seconds % beatLength) * 9);
        var passage = Math.Sin(seconds * .51);
        return new AudioFrame(.46 + attack * .43, .31 + .17 * Math.Sin(seconds * 1.51),
            .25 + .3 * Math.Pow(Math.Sin(seconds * 3.19), 2), .57 + .16 * passage + attack * .13,
            .37 + passage * .10, 112, count, (long)(seconds / 12), 0);
    }

    private static float Follow(float current, double target, double dt, double speed) =>
        current + (float)((target - current) * (1 - Math.Exp(-dt / speed)));

    private static uint Hash(string value)
    {
        var hash = 2166136261u;
        foreach (var character in value) hash = unchecked((hash ^ character) * 16777619);
        return hash;
    }
}
