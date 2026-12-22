using System.Numerics;
using Avalonia.Platform;
using SkiaSharp;

namespace MusicScape.Visuals;

internal static class ScenePainter
{
    private static readonly Lazy<SKRuntimeEffect?> Effect = new(BuildEffect);
    private static readonly Particle[] Particles = BuildParticles();

    public static bool HasShader => Effect.Value is not null;

    public static void Render(SKCanvas canvas, float width, float height, SceneFrame frame, bool accelerated)
    {
        if (width < 2 || height < 2) return;
        var hasBackgroundEffects = frame.WaveEffect || frame.AmbientGlowEffect || frame.NeonOutlineEffect
            || frame.EnergyBurstEffect || frame.AuroraEffect || frame.LightningFractureEffect;
        if (frame.Overlay && !hasBackgroundEffects)
        {
            // RenderTargetBitmap surfaces can retain their previous contents. Clear the
            // surface explicitly so disabling every background effect removes it immediately.
            canvas.Clear(SKColors.Transparent);
        }
        else if (accelerated && Effect.Value is not null)
            DrawBackground(canvas, width, height, frame);
        else if (width * height <= 152_000)
            SceneRasterPainter.Draw(canvas, width, height, frame);
        else
        {
            // Keep software artwork at a fixed resolution. Captions and particles use the display resolution.
            var scale = Math.Sqrt(152_000 / (width * height));
            var w = Math.Max(2, (int)(width * scale));
            var h = Math.Max(2, (int)(height * scale));
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.Transparent);
            SceneRasterPainter.Draw(surface.Canvas, w, h, frame);
            using var image = surface.Snapshot();
            using var sampling = new SKPaint { FilterQuality = SKFilterQuality.Low };
            canvas.DrawImage(image, new SKRect(0, 0, width, height), sampling);
        }
        DrawParticles(canvas, width, height, frame);
    }

    private static void DrawBackground(SKCanvas canvas, float width, float height, SceneFrame frame)
    {
        var effect = Effect.Value!;
        var uniforms = new SKRuntimeEffectUniforms(effect)
        {
            ["resolution"] = new[] { width, height },
            ["time"] = frame.Time,
            ["seed"] = frame.Seed,
            ["previousSeed"] = frame.PreviousSeed,
            ["scene"] = (float)frame.Scene,
            ["previousScene"] = (float)frame.PreviousScene,
            ["dissolve"] = frame.Dissolve,
            ["bass"] = frame.Bass,
            ["mid"] = frame.Mid,
            ["treble"] = frame.Treble,
            ["energy"] = frame.Energy,
            ["pulse"] = frame.Pulse,
            ["flash"] = frame.Flash,
            ["motion"] = frame.Motion,
            ["kick"] = frame.Kick,
            ["snare"] = frame.Snare,
            ["hat"] = frame.Hat,
            ["transient"] = frame.Transient,
            ["rhythm"] = frame.RhythmDensity,
            ["fill"] = frame.Fill,
            ["breakdown"] = frame.Breakdown,
            ["vibe"] = frame.Vibe,
            ["overlay"] = frame.Overlay ? 1f : 0f,
            ["opacity"] = frame.OverlayOpacity,
            ["edgeWidth"] = frame.EdgeEffectWidth,
            ["presence"] = frame.VisualIntensity,
            ["edgeLighting"] = frame.EdgeLightingIntensity,
            ["outlineIntensity"] = frame.EdgeOutlineIntensity,
            ["outlineThickness"] = frame.EdgeOutlineThickness,
            ["outlineGlow"] = frame.EdgeOutlineGlow,
            ["pulseIntensity"] = frame.CircularPulseIntensity,
            ["eventResponse"] = frame.EventResponse,
            ["animationAmplitude"] = frame.AnimationAmplitude,
            ["colorSaturation"] = frame.ColorSaturation,
            ["lightningStrike"] = frame.LightningStrike,
            ["lightningSensitivity"] = frame.LightningSensitivity,
            ["lightningFrequency"] = frame.LightningFrequency,
            ["lightningMinLength"] = frame.LightningMinLength,
            ["lightningMaxLength"] = frame.LightningMaxLength,
            ["lightningThickness"] = frame.LightningThickness,
            ["lightningBranching"] = frame.LightningBranching,
            ["lightningGlow"] = frame.LightningGlow,
            ["lightningFade"] = frame.LightningFade,
            ["lightningReactiveLength"] = frame.LightningReactiveLength,
            ["lightningEdgeCoverage"] = frame.LightningEdgeCoverage,
            ["lightningReactive"] = frame.LightningReactive ? 1f : 0f,
            ["waveEffect"] = frame.WaveEffect ? frame.WaveEffectIntensity : 0f,
            ["ambientEffect"] = frame.AmbientGlowEffect ? frame.AmbientGlowIntensity : 0f,
            ["neonEffect"] = frame.NeonOutlineEffect ? frame.NeonOutlineIntensity : 0f,
            ["burstEffect"] = frame.EnergyBurstEffect ? frame.EnergyBurstIntensity : 0f,
            ["auroraEffect"] = frame.AuroraEffect ? frame.AuroraIntensity : 0f,
            ["fractureEffect"] = frame.LightningFractureEffect ? frame.LightningFractureIntensity : 0f,
            ["variant"] = frame.Variant,
            ["ink"] = Components(frame.Palette.Ink),
            ["accent"] = Components(frame.Palette.Accent),
            ["lightColor"] = Components(frame.Palette.Light)
        };
        using var shader = effect.ToShader(!frame.Overlay, uniforms);
        if (shader is null)
        {
            SceneRasterPainter.Draw(canvas, width, height, frame);
            return;
        }
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, width, height, paint);
    }

    private static void DrawParticles(SKCanvas canvas, float width, float height, SceneFrame frame)
    {
        if (frame.Overlay && !frame.EmberEffect) return;
        using var paint = new SKPaint { IsAntialias = true };
        var scale = Math.Clamp(height / 650, .43f, 1.6f);
        var tint = frame.Palette.Light;
        var density = frame.Overlay ? frame.ParticleDensity : 1f;
        var eventLevel = frame.Overlay
            ? Math.Clamp((.035f + frame.Transient * .68f + frame.Pulse * .48f + frame.Fill * .31f
                + frame.RhythmDensity * .13f) * frame.EventResponse * (.35f + frame.VisualIntensity * .65f), 0, 2)
            : Math.Clamp((.25f + frame.Energy * .65f + frame.Transient * .24f) * frame.EventResponse, 0, 2);
        var extent = Math.Clamp((int)((frame.Overlay ? 7 : 52) + eventLevel
            * (frame.Overlay ? 58 : 79) * (.12f + density * 1.25f) * (.25f + frame.VisualIntensity * .95f)), 0, Particles.Length);
        var alphaScale = frame.Overlay ? frame.OverlayOpacity * frame.EmberIntensity : 1f;
        for (var i = 0; i < extent; i++)
        {
            var particle = Particles[i];
            var life = .33f + .67f * MathF.Pow(.5f + .5f * MathF.Sin(frame.Time * particle.Speed + particle.Angle), 3);
            var wave = MathF.Sin(frame.Time * .28f + particle.Angle + frame.Seed * 11);
            if (frame.Overlay && life < .52f + (1 - eventLevel) * .28f) continue;
            float x, y, edgeVisibility = 1f;
            if (frame.Overlay)
            {
                // Keep particles in local edge sectors. They can shimmer and drift with the
                // music, but never form a repetitive object travelling around the whole screen.
                var edge = Math.Min(3, (int)(particle.X * 4));
                var along = Fraction(particle.Y + wave * .021f * frame.AnimationAmplitude);
                var depth = .006f + Fraction(particle.Angle * .17f + particle.Y * 1.7f + wave * .15f)
                    * frame.EdgeEffectWidth * .94f;
                edgeVisibility = Math.Clamp(1f - depth / Math.Max(.001f, frame.EdgeEffectWidth), .08f, 1f);
                if (edge == 0)
                {
                    x = along * width;
                    y = depth * height;
                }
                else if (edge == 1)
                {
                    x = (1f - depth) * width;
                    y = along * height;
                }
                else if (edge == 2)
                {
                    x = (1f - along) * width;
                    y = (1f - depth) * height;
                }
                else
                {
                    x = depth * width;
                    y = (1f - along) * height;
                }
            }
            else
            {
                x = Fraction(particle.X + .007f * frame.Time * particle.Speed + wave * .025f) * width;
                y = Fraction(particle.Y + wave * .036f - .012f * frame.Time * particle.Speed) * height;
            }
            var size = particle.Size * scale * frame.ParticleSize * (.56f + frame.Treble * .82f + life * .39f);
            var alpha = (byte)Math.Clamp(alphaScale * edgeVisibility * life * eventLevel *
                (frame.Overlay ? 42 + frame.Treble * 86 + particle.Size * 13 : 60 + frame.Treble * 132 + particle.Size * 19), 0, 225);
            paint.Color = ToColor(tint, alpha);
            var drift = 2f + life * frame.Energy * 11;
            if (particle.Size > 1.58f && life > .68f && frame.Motion > .3f)
            {
                paint.StrokeWidth = .53f * scale;
                canvas.DrawLine(x - drift * scale, y + drift * .33f * scale, x, y, paint);
            }
            canvas.DrawCircle(x, y, size, paint);
        }
    }

    private static Particle[] BuildParticles()
    {
        var random = new Random(48271);
        return Enumerable.Range(0, 145).Select(_ => new Particle(random.NextSingle(), random.NextSingle(),
            .38f + random.NextSingle() * 1.6f, random.NextSingle() * MathF.Tau, .31f + random.NextSingle() * .9f)).ToArray();
    }

    private static SKRuntimeEffect? BuildEffect()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://MusicScape/Assets/Scape.sksl"));
            using var reader = new StreamReader(stream);
            var effect = SKRuntimeEffect.Create(reader.ReadToEnd(), out var error);
            if (effect is null) AppLog.Write("Visual shader", new InvalidOperationException(error));
            return effect;
        }
        catch (Exception ex)
        {
            AppLog.Write("Visual shader", ex);
            return null;
        }
    }

    private static float Fraction(float value) => value - MathF.Floor(value);
    private static float[] Components(Vector3 color) => [color.X, color.Y, color.Z];
    internal static SKColor ToColor(Vector3 value, byte alpha) => new((byte)(Math.Clamp(value.X, 0, 1) * 255),
        (byte)(Math.Clamp(value.Y, 0, 1) * 255), (byte)(Math.Clamp(value.Z, 0, 1) * 255), alpha);
    private readonly record struct Particle(float X, float Y, float Size, float Angle, float Speed);
}
