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
        if (accelerated && Effect.Value is not null)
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
            ["overlay"] = frame.Overlay ? 1f : 0f,
            ["opacity"] = frame.OverlayOpacity,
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
        using var paint = new SKPaint { IsAntialias = true };
        var scale = Math.Clamp(height / 650, .43f, 1.6f);
        var tint = frame.Palette.Light;
        var extent = Math.Max(0, (int)(52 + frame.Energy * 79));
        var alphaScale = frame.Overlay ? frame.OverlayOpacity : 1f;
        for (var i = 0; i < extent; i++)
        {
            var particle = Particles[i];
            var life = .33f + .67f * MathF.Pow(.5f + .5f * MathF.Sin(frame.Time * particle.Speed + particle.Angle), 3);
            var wave = MathF.Sin(frame.Time * .28f + particle.Angle + frame.Seed * 11);
            var x = Fraction(particle.X + .007f * frame.Time * particle.Speed + wave * .025f) * width;
            var y = Fraction(particle.Y + wave * .036f - .012f * frame.Time * particle.Speed) * height;
            var size = particle.Size * scale * (.56f + frame.Treble * .82f + life * .39f);
            var alpha = (byte)Math.Clamp(alphaScale * life * (60 + frame.Treble * 132 + particle.Size * 19), 0, 225);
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
