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
    float Kick, float Snare, float Hat, float Transient, float RhythmDensity, float Fill, float Breakdown,
    float Vibe, float VibeStrength, float Seed, float PreviousSeed, int Scene, int PreviousScene, float Dissolve, float Variant,
    ScenePalette Palette, bool Overlay, float OverlayOpacity, float EdgeEffectWidth,
    float VisualIntensity, float EdgeLightingIntensity, float EdgeOutlineIntensity, float EdgeOutlineThickness,
    float EdgeOutlineGlow, float CircularPulseIntensity, float ParticleDensity, float ParticleSize,
    float EventResponse, float AnimationAmplitude, float ColorSaturation, bool Paused, float LightningStrike,
    bool WaveEffect, bool AmbientGlowEffect, bool NeonOutlineEffect, bool EnergyBurstEffect,
    bool AuroraEffect, bool EmberEffect, bool LightningFractureEffect,
    float WaveEffectIntensity, float AmbientGlowIntensity, float NeonOutlineIntensity,
    float EnergyBurstIntensity, float AuroraIntensity, float EmberIntensity,
    float LightningFractureIntensity, float LightningSensitivity, float LightningFrequency,
    float LightningMinLength, float LightningMaxLength, float LightningThickness,
    float LightningBranching, float LightningGlow, float LightningFade,
    float LightningReactiveLength, float LightningEdgeCoverage, bool LightningReactive);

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
    private double time, elapsed, sinceScene = 12, sinceTransition = 12, sinceVibe = 1;
    private float bass, mid, treble, energy, kick, snare, hat, transient, rhythmDensity, fill, breakdown, pulse, flash;
    private float lightningStrike, lightningCooldown;
    private float seed = .31f, previousSeed = .31f;
    private int scene, previousScene;
    private ScenePalette palette = Palettes[0];
    private VibeStyle activeVibe = VibeStyle.Cinematic;
    private VibeStyle requestedVibe = VibeStyle.Cinematic;
    private float vibeBlend = 6;

    public SceneFrame Advance(double delta, Settings settings, AudioFrame input, Track? track, bool demo, bool preview, float variant)
    {
        delta = Math.Clamp(delta, 0, .10);
        elapsed += delta;
        sinceScene += delta;
        sinceTransition += delta;
        lightningCooldown = Math.Max(0, lightningCooldown - (float)delta);
        if (demo) input = DemoAudio(elapsed);
        var paused = !demo && track is { } currentTrack && !currentTrack.Playing;
        var valid = demo || (!paused && input.IsRecent);
        var strength = (float)settings.Intensity;
        var presence = (float)settings.VisualIntensity;
        bass = Follow(bass, valid ? input.Bass * strength : 0, delta, .14);
        mid = Follow(mid, valid ? input.Mid * strength : 0, delta, .17);
        treble = Follow(treble, valid ? input.Treble * strength : 0, delta, .17);
        energy = Follow(energy, valid ? input.Intensity * strength : 0, delta, .38);
        kick = Follow(kick, valid ? input.Kick * strength : 0, delta, .06);
        snare = Follow(snare, valid ? input.Snare * strength : 0, delta, .075);
        hat = Follow(hat, valid ? input.Hat * strength : 0, delta, .055);
        transient = Follow(transient, valid ? input.Transient * strength : 0, delta, .07);
        rhythmDensity = Follow(rhythmDensity, valid ? input.RhythmDensity * strength : 0, delta, .28);
        fill = Follow(fill, valid ? input.Fill * strength : 0, delta, .22);
        breakdown = Follow(breakdown, valid ? input.Breakdown : 1, delta, .46);
        var desiredVibe = ResolveVibe(settings.Vibe, input, valid);
        if (desiredVibe != requestedVibe)
        {
            requestedVibe = desiredVibe;
            sinceVibe = 0;
        }
        else sinceVibe += delta;
        if (activeVibe != requestedVibe && sinceVibe > .72)
        {
            activeVibe = requestedVibe;
            if (settings.Style == SceneStyle.Automatic && !preview)
                SetScene(SceneFor(activeVibe, fingerprint), (seed + .071f + (int)activeVibe * .013f) % 1);
            sinceTransition = 0;
        }
        var vibeIndex = Math.Clamp((int)activeVibe - 1, 0, 6);
        vibeBlend = Follow(vibeBlend, vibeIndex, delta, .65);
        var moving = paused ? 0f : settings.ReducedMotion ? .24f : 1f;
        time += delta * moving * (VibeMotion(activeVibe) * (.48 + strength * .19 + energy * .43
            + rhythmDensity * .24 + transient * .17 + Math.Clamp(input.Tempo / 500, 0, .32)));

        if (track?.Identity != identity && !demo)
        {
            identity = track?.Identity;
            if (identity is not null)
            {
                fingerprint = Hash(identity);
                SetScene(settings.Style == SceneStyle.Automatic ? SceneFor(activeVibe, fingerprint) : (int)settings.Style - 1,
                    Math.Max(.04f, (fingerprint % 997) / 997f));
                sinceTransition = 0;
            }
        }

        if (valid && input.Beat != beat)
        {
            if (input.Beat > beat)
            {
                pulse = Math.Min(.9f, strength * moving * (.16f + bass * .42f + kick * .53f
                    + transient * .22f) * VibePulse(activeVibe));
                if (settings.RapidFlashes && !settings.ReducedMotion)
                    flash = Math.Clamp((float)settings.FlashIntensity * (.24f + treble * .59f
                        + snare * .33f + hat * .19f), 0, 1);
                TriggerLightning(input, settings);
            }
            beat = input.Beat;
        }
        if (valid && input.Transition != section)
        {
            if (input.Transition > section) TriggerLightning(input, settings, transition: true);
            if (input.Transition > section && sinceTransition > 9 && settings.Style == SceneStyle.Automatic && !preview)
            {
                var shift = SceneFor(activeVibe, fingerprint);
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
        var vibeColor = VibeColor(activeVibe);
        var homeColor = demo ? scene : (int)(((fingerprint >> 7) + vibeColor) % Palettes.Length);
        var neighboringColor = (homeColor + 1 + mood * 2 + vibeColor / 2) % Palettes.Length;
        var target = ScenePalette.Blend(Palettes[homeColor], Palettes[neighboringColor], (float)
            Math.Clamp((energy * .20 + input.Brightness * .21 + treble * .11 + rhythmDensity * .16
                + transient * .11) * strength, 0, .46));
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
        lightningStrike = Follow(lightningStrike, 0, delta,
            Math.Clamp(.08 + settings.LightningFade * .42, .08, .55));
        var softPulse = pulse * (float)settings.FlashIntensity * (float)settings.CircularPulseIntensity
            * (float)(.35 + presence * .65);
        var vibeStrength = activeVibe == requestedVibe ? 1f : .55f;
        return new SceneFrame((float)time, bass, mid, treble, energy, softPulse, flash, moving,
            kick, snare, hat, transient, rhythmDensity, fill, breakdown, vibeBlend, vibeStrength, seed,
            previousSeed, scene, previousScene, dissolve, variant, palette,
            settings.Mode == DisplayMode.Overlay, (float)settings.OverlayOpacity,
            (float)settings.EdgeEffectWidth, presence, (float)settings.EdgeLightingIntensity,
            (float)settings.EdgeOutlineIntensity,
            (float)settings.EdgeOutlineThickness, (float)settings.EdgeOutlineGlow,
            (float)settings.CircularPulseIntensity, (float)settings.ParticleDensity,
            (float)settings.ParticleSize, (float)settings.EventResponse,
            (float)settings.AnimationAmplitude, (float)settings.ColorSaturation, paused, lightningStrike,
            settings.WaveEffect, settings.AmbientGlowEffect, settings.NeonOutlineEffect,
            settings.EnergyBurstEffect, settings.AuroraEffect, settings.EmberEffect,
            settings.LightningFractureEffect, (float)settings.WaveEffectIntensity,
            (float)settings.AmbientGlowIntensity, (float)settings.NeonOutlineIntensity,
            (float)settings.EnergyBurstIntensity, (float)settings.AuroraIntensity,
            (float)settings.EmberIntensity, (float)settings.LightningFractureIntensity,
            (float)settings.LightningSensitivity, (float)settings.LightningFrequency,
            (float)settings.LightningMinLength, (float)settings.LightningMaxLength,
            (float)settings.LightningThickness, (float)settings.LightningBranching,
            (float)settings.LightningGlow, (float)settings.LightningFade,
            (float)settings.LightningReactiveLength, (float)settings.LightningEdgeCoverage,
            settings.LightningMode == LightningBehavior.Reactive);
    }

    private void TriggerLightning(AudioFrame input, Settings settings, bool transition = false)
    {
        if (!settings.LightningFractureEffect || lightningCooldown > 0 || !input.IsRecent) return;
        var percussion = Math.Max(input.Transient, Math.Max(input.Kick * .95, input.Snare * .74));
        var power = Math.Clamp(percussion * .62 + input.Intensity * .26 + input.Fill * .18
            + (transition ? .16 : 0) - input.Breakdown * .18, 0, 1);
        var threshold = settings.LightningMode == LightningBehavior.Reactive
            ? .40 + (1 - settings.LightningSensitivity) * .30
            : .56 + (1 - settings.LightningSensitivity) * .36;
        if (power < threshold) return;
        var gate = settings.LightningMode == LightningBehavior.Reactive
            ? .24 + settings.LightningFrequency * .76
            : .06 + settings.LightningFrequency * .94;
        var sample = Hash($"{fingerprint}:{input.Beat}:{input.Transition}") % 1000 / 1000f;
        if (sample > gate) return;
        lightningStrike = Math.Max(lightningStrike, (float)power);
        lightningCooldown = (float)(settings.LightningMode == LightningBehavior.Reactive
            ? .16 + (1 - settings.LightningFrequency) * .55
            : .22 + (1 - settings.LightningFrequency) * .95);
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
            .37 + passage * .10, attack * .9, .18 + attack * .32, .24 + .38 * Math.Pow(Math.Sin(seconds * 3.19), 2),
            attack * .88, .28 + .42 * Math.Abs(Math.Sin(seconds * 2.1)), .22 + attack * .43,
            .14 + .18 * (1 - attack), 112, count, (long)(seconds / 12), 0);
    }

    private static VibeStyle ResolveVibe(VibeStyle setting, AudioFrame input, bool valid)
    {
        if (setting != VibeStyle.Automatic) return setting;
        if (!valid) return VibeStyle.Calm;
        var aggression = input.Bass * .35 + input.Kick * .33 + input.Transient * .19
            + input.RhythmDensity * .25 + input.Intensity * .12;
        if (input.Breakdown > .72 && input.Intensity < .42) return VibeStyle.Calm;
        if (aggression > .78 && input.Kick > .37) return VibeStyle.Aggressive;
        if (input.RhythmDensity > .66 || input.Fill > .66) return VibeStyle.Energetic;
        if (input.Brightness > .61 && input.Intensity < .53) return VibeStyle.Dreamy;
        if (input.Intensity < .40) return VibeStyle.Emotional;
        if (input.Brightness < .30 && input.Mid > .38) return VibeStyle.Dark;
        return VibeStyle.Cinematic;
    }

    private static int SceneFor(VibeStyle vibe, uint trackHash) => vibe switch
    {
        VibeStyle.Aggressive => 2,
        VibeStyle.Emotional => 1,
        VibeStyle.Dreamy => 0,
        VibeStyle.Dark => 3,
        VibeStyle.Energetic => 2,
        VibeStyle.Calm => 1,
        _ => (int)(trackHash % 4)
    };

    private static int VibeColor(VibeStyle vibe) => vibe switch
    {
        VibeStyle.Aggressive => 3,
        VibeStyle.Emotional => 5,
        VibeStyle.Dreamy => 2,
        VibeStyle.Dark => 0,
        VibeStyle.Energetic => 1,
        VibeStyle.Calm => 6,
        _ => 4
    };

    private static float VibeMotion(VibeStyle vibe) => vibe switch
    {
        VibeStyle.Aggressive => 1.28f,
        VibeStyle.Energetic => 1.16f,
        VibeStyle.Dark => 1.02f,
        VibeStyle.Dreamy => .72f,
        VibeStyle.Emotional => .78f,
        VibeStyle.Calm => .56f,
        _ => .94f
    };

    private static float VibePulse(VibeStyle vibe) => vibe switch
    {
        VibeStyle.Aggressive => 1.28f,
        VibeStyle.Energetic => 1.16f,
        VibeStyle.Dark => 1.08f,
        VibeStyle.Calm => .62f,
        VibeStyle.Dreamy => .70f,
        VibeStyle.Emotional => .76f,
        _ => 1f
    };

    private static float Follow(float current, double target, double dt, double speed) =>
        current + (float)((target - current) * (1 - Math.Exp(-dt / speed)));

    private static uint Hash(string value)
    {
        var hash = 2166136261u;
        foreach (var character in value) hash = unchecked((hash ^ character) * 16777619);
        return hash;
    }
}
