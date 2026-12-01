using System.Numerics;
using SkiaSharp;

namespace MusicScape.Visuals;

internal static class SceneRasterPainter
{
    public static void Draw(SKCanvas canvas, float width, float height, SceneFrame frame)
    {
        using var paint = new SKPaint { IsAntialias = true };
        var darkness = frame.Overlay ? 0f : 1f;
        var alpha = frame.Overlay ? frame.OverlayOpacity : 1f;
        var center = new SKPoint(width * .53f, height * .45f);
        using var baseColor = SKShader.CreateRadialGradient(center, Math.Max(width, height) * .66f,
            [Color(frame.Palette.Ink * (.68f + frame.Pulse * .14f), alpha * (frame.Overlay ? .12f : 1f)),
             Color(frame.Palette.Ink * .18f, darkness)], [0, 1], SKShaderTileMode.Clamp);
        paint.Shader = baseColor;
        canvas.DrawRect(0, 0, width, height, paint);
        paint.Shader = null;

        var unit = Math.Min(height, width * .93f);
        if (frame.Dissolve < .998f)
            DrawScene(canvas, paint, width, height, unit, frame, frame.PreviousScene, frame.PreviousSeed,
                alpha * (1 - frame.Dissolve));
        DrawScene(canvas, paint, width, height, unit, frame, frame.Scene, frame.Seed, alpha * frame.Dissolve);
    }

    private static void DrawScene(SKCanvas canvas, SKPaint paint, float width, float height, float unit,
        SceneFrame frame, int scene, float seed, float opacity)
    {
        if (opacity < .005f) return;
        switch (scene)
        {
            case 0: Corona(canvas, paint, width, height, unit, frame, seed, opacity); break;
            case 1: Tides(canvas, paint, width, height, unit, frame, seed, opacity); break;
            case 2: Prism(canvas, paint, width, height, unit, frame, seed, opacity); break;
            default: Orbit(canvas, paint, width, height, unit, frame, seed, opacity); break;
        }
    }

    private static void Corona(SKCanvas canvas, SKPaint paint, float width, float height, float unit,
        SceneFrame frame, float seed, float opacity)
    {
        var center = new SKPoint(width * .5f + unit * .064f * MathF.Sin(seed * 10 + frame.Variant),
            height * .46f + unit * .038f * MathF.Cos(seed * 14));
        var radius = unit * (.257f + frame.Bass * .024f + frame.Pulse * .021f);
        var t = frame.Time * .48f;
        using (var halo = SKShader.CreateRadialGradient(
            new SKPoint(center.X - radius * .15f, center.Y + radius * .12f), radius * 1.86f,
            [Color(frame.Palette.Ink, 0), Color(frame.Palette.Ink, opacity * .15f),
             Color(frame.Palette.Accent, opacity * (.44f + frame.Energy * .18f)), Color(frame.Palette.Accent, 0)],
            [0f, .34f, .51f, 1f], SKShaderTileMode.Clamp))
        {
            paint.Shader = halo;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawCircle(center, radius * 2.1f, paint);
            paint.Shader = null;
        }

        for (var lap = 0; lap < 9; lap++)
        {
            var slot = lap;
            var ringRadius = radius + slot * unit * .0095f;
            var curl = .013f + slot * .003f;
            using var ring = ClosedPath(180, theta =>
            {
                var bend = (MathF.Sin(theta * 3f + t * .49f + slot * .53f)
                    + .39f * MathF.Sin(theta * 13.0f - t + slot * .9f)) * curl * unit;
                return At(center, theta, ringRadius + bend, 1f);
            });
            if (lap == 0)
            {
                paint.Style = SKPaintStyle.Fill;
                paint.Color = Color(frame.Palette.Ink * .17f, opacity * (frame.Overlay ? .10f : .68f));
                canvas.DrawPath(ring, paint);
            }
            var tilt = MathF.Sin(t * .5f + lap * .29f) * 37f + 126f;
            StrokeRibbon(canvas, paint, ring, center, frame, opacity * (lap == 0 ? 1f : .53f - lap * .038f),
                unit * (lap == 0 ? .010f : .005f), tilt);
        }
    }

    private static void Tides(SKCanvas canvas, SKPaint paint, float width, float height, float unit,
        SceneFrame frame, float seed, float opacity)
    {
        var t = frame.Time * .83f;
        canvas.Save();
        canvas.RotateDegrees(-11f + MathF.Cos(seed * 23) * 7, width * .5f, height * .5f);
        for (var band = 0; band < 7; band++)
        {
            var layer = band;
            var y = height * (.18f + .111f * layer);
            using var ribbon = OpenPath(122, p =>
            {
                var x = p * width * 1.45f - width * .225f;
                var shape = MathF.Sin(p * 8f + layer * .66f + t * .6f) * (.07f + frame.Mid * .06f);
                shape += MathF.Cos(p * 18f - t * .38f + layer * .5f) * .027f;
                return new SKPoint(x, y + unit * shape);
            });
            using var light = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, 0),
                [Color(frame.Palette.Accent, 0), Color(frame.Palette.Accent, opacity * .57f),
                 Color(frame.Palette.Light, opacity * (.42f + frame.Energy * .33f)), Color(frame.Palette.Accent, 0)],
                [0f, .27f, .57f + .19f * MathF.Sin(layer * .72f + t * .2f), 1f], SKShaderTileMode.Clamp);
            Stroke(canvas, paint, ribbon, frame.Palette.Accent, opacity * .09f, unit * (.073f + frame.Bass * .022f));
            Stroke(canvas, paint, ribbon, frame.Palette.Accent, opacity * .14f, unit * .036f);
            Stroke(canvas, paint, ribbon, frame.Palette.Accent, opacity * .20f, unit * .012f);
            paint.Color = SKColors.White;
            paint.Shader = light;
            paint.StrokeWidth = Math.Max(.8f, unit * (.003f + frame.Treble * .005f));
            canvas.DrawPath(ribbon, paint);
            paint.Shader = null;
        }
        canvas.Restore();
    }

    private static void Prism(SKCanvas canvas, SKPaint paint, float width, float height, float unit,
        SceneFrame frame, float seed, float opacity)
    {
        var t = frame.Time * .5f;
        var center = new SKPoint(width * (.51f + .065f * MathF.Sin(seed * 19)), height * .48f);
        for (var layer = 7; layer >= 0; layer--)
        {
            var depth = layer;
            var size = unit * (.107f + depth * .067f + .022f * frame.Bass);
            var tilt = t * .14f + seed * 4f + depth * .13f;
            var count = depth % 3 == 0 ? 3 : 6;
            using var facets = ClosedPath(count, a =>
            {
                var stretch = MathF.Sin(a * 2 + depth * .62f + t) * unit * .033f;
                return At(center, a + tilt, size + stretch, .76f + .045f * depth);
            });
            var widthOfLight = unit * (.006f + .005f * frame.Treble);
            StrokeRibbon(canvas, paint, facets, center, frame, opacity * (.77f - depth * .042f),
                widthOfLight, 45f + depth * 41f);
            canvas.Save();
            canvas.Translate(unit * .008f, unit * .014f);
            Stroke(canvas, paint, facets, frame.Palette.Accent, opacity * .24f, unit * .0028f);
            canvas.Restore();
        }
    }

    private static void Orbit(SKCanvas canvas, SKPaint paint, float width, float height, float unit,
        SceneFrame frame, float seed, float opacity)
    {
        var t = frame.Time * .51f;
        for (var layer = 0; layer < 7; layer++)
        {
            var index = layer;
            var haze = width * .049f * MathF.Sin(t * .6f + index * 1.5f);
            var center = new SKPoint(width * .515f + haze, height * .46f + unit * .1f * MathF.Cos(index * .9f - t));
            var radius = unit * (.24f + index * .053f + frame.Bass * .033f);
            var tilt = (seed - .6f) * 49f + index * 21f + 10f * MathF.Sin(t * .14f + index);
            canvas.Save();
            canvas.RotateDegrees(tilt, center.X, center.Y);
            using var ellipsoid = ClosedPath(140, a =>
                At(center, a, radius + unit * .017f * MathF.Sin(a * 4f + t + index * .67f), .42f + .032f * index));
            StrokeRibbon(canvas, paint, ellipsoid, center, frame, opacity * (.75f - index * .053f),
                unit * .006f, t * 21f + index * 48f);
            var bead = At(center, t * .63f + index * .86f, radius, .42f + .032f * index);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Color(frame.Palette.Light, opacity * (.65f + frame.Treble * .25f));
            canvas.DrawCircle(bead, unit * (.0036f + frame.Treble * .003f), paint);
            canvas.Restore();
        }
    }

    private static void StrokeRibbon(SKCanvas canvas, SKPaint paint, SKPath path, SKPoint center, SceneFrame frame,
        float opacity, float width, float direction)
    {
        var glow = frame.Palette.Accent;
        var highlight = frame.Palette.Light;
        canvas.Save();
        // Rotate the sweep independently so highlights move around the geometry.
        using var sweep = SKShader.CreateSweepGradient(center,
            [Color(glow, opacity * .20f), Color(highlight, opacity * .91f),
             Color(glow, opacity * .35f), Color(highlight, opacity * .70f), Color(glow, opacity * .20f)],
            [0f, .21f, .54f, .81f, 1f], SKShaderTileMode.Clamp, 0, 360,
            SKMatrix.CreateRotationDegrees(direction, center.X, center.Y));
        Stroke(canvas, paint, path, glow, opacity * (.061f + frame.Flash * .17f), width * 8.8f);
        Stroke(canvas, paint, path, glow, opacity * .13f, width * 4.2f);
        Stroke(canvas, paint, path, glow, opacity * .23f, width * 1.9f);
        paint.Color = SKColors.White;
        paint.Shader = sweep;
        paint.StrokeWidth = Math.Max(.6f, width * (.56f + frame.Treble * .34f));
        canvas.DrawPath(path, paint);
        paint.Shader = null;
        canvas.Restore();
    }

    private static void Stroke(SKCanvas canvas, SKPaint paint, SKPath path, Vector3 tint, float opacity, float width)
    {
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeJoin = SKStrokeJoin.Round;
        paint.StrokeWidth = width;
        paint.Color = Color(tint, opacity);
        canvas.DrawPath(path, paint);
    }

    private static SKPath ClosedPath(int count, Func<float, SKPoint> take)
    {
        var path = new SKPath();
        path.MoveTo(take(0));
        for (var i = 1; i < count; i++) path.LineTo(take(i * MathF.Tau / count));
        path.Close();
        return path;
    }

    private static SKPath OpenPath(int count, Func<float, SKPoint> take)
    {
        var path = new SKPath();
        path.MoveTo(take(0));
        for (var i = 1; i <= count; i++) path.LineTo(take((float)i / count));
        return path;
    }

    private static SKPoint At(SKPoint center, float a, float radius, float vertical) =>
        new(center.X + radius * MathF.Cos(a), center.Y + radius * MathF.Sin(a) * vertical);

    private static SKColor Color(Vector3 rgb, float opacity) =>
        ScenePainter.ToColor(rgb, (byte)Math.Clamp(opacity * 255f, 0, 255));
}
