using System.Numerics;
using SkiaSharp;

namespace MusicScape.Visuals;

internal static class SceneRasterPainter
{
    public static void Draw(SKCanvas canvas, float width, float height, SceneFrame frame)
    {
        using var paint = new SKPaint { IsAntialias = true };
        if (frame.Overlay)
        {
            DrawOverlayAtmosphere(canvas, width, height, frame, paint);
            return;
        }

        var darkness = frame.Overlay ? 0f : 1f;
        var alpha = frame.Overlay ? frame.OverlayOpacity * frame.VisualIntensity : frame.VisualIntensity;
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

    private static void DrawOverlayAtmosphere(SKCanvas canvas, float width, float height, SceneFrame frame, SKPaint paint)
    {
        var edge = Math.Clamp(frame.EdgeEffectWidth, .03f, .34f);
        var alpha = Math.Clamp(frame.OverlayOpacity, 0, 1) * frame.VisualIntensity * frame.EdgeLightingIntensity;
        var band = Math.Min(width, height) * edge;
        var eventLevel = Math.Clamp((.035f + frame.Transient * .62f + frame.Pulse * .46f
            + frame.Fill * .28f + frame.RhythmDensity * .14f) * frame.EventResponse
            * (.35f + frame.VisualIntensity * .65f), 0, 2);
        var quiet = .035f + frame.Energy * .11f + frame.Breakdown * .035f;
        var radius = band * (1.20f + frame.Transient * .42f) * (.55f + frame.AnimationAmplitude * .65f);
        var drift = frame.Paused ? 0 : frame.Time;

        // Use independent lantern-like spots instead of a constant frame around the entire
        // desktop. Their falloff keeps the working area quiet and makes beats feel like light
        // arriving from the perimeter.
        if (frame.AmbientGlowEffect)
        {
            var ambient = (float)frame.AmbientGlowIntensity;
            DrawEdgeSpot(canvas, paint, new SKPoint(width * (.18f + .045f * MathF.Sin(drift * .21f)), 0),
                radius, frame.Palette.Light, alpha * ambient * (quiet + eventLevel * (.13f + frame.Kick * .12f)));
            DrawEdgeSpot(canvas, paint, new SKPoint(width * (.53f + .07f * MathF.Sin(drift * .17f)), 0),
                radius * .88f, frame.Palette.Accent, alpha * ambient * (quiet * .8f + eventLevel * (.10f + frame.Snare * .10f)));
            DrawEdgeSpot(canvas, paint, new SKPoint(width * (.83f + .05f * MathF.Cos(drift * .24f)), height),
                radius * .95f, frame.Palette.Light, alpha * ambient * (quiet * .82f + eventLevel * (.10f + frame.Hat * .12f)));
            DrawEdgeSpot(canvas, paint, new SKPoint(width, height * (.27f + .10f * MathF.Sin(drift * .19f))),
                radius * .86f, frame.Palette.Accent, alpha * ambient * (quiet * .76f + eventLevel * (.10f + frame.Transient * .12f)));
            DrawEdgeSpot(canvas, paint, new SKPoint(0, height * (.72f + .08f * MathF.Cos(drift * .23f))),
                radius * .84f, frame.Palette.Accent, alpha * ambient * (quiet * .72f + eventLevel * (.08f + frame.RhythmDensity * .08f)));

            var cornerRadius = band * (1.05f + frame.Kick * .35f + frame.Pulse * .26f);
            DrawCornerGlow(canvas, paint, new SKPoint(0, 0), cornerRadius, frame.Palette.Light,
                alpha * ambient * (.06f + eventLevel * (.11f + frame.Kick * .10f)));
            DrawCornerGlow(canvas, paint, new SKPoint(width, 0), cornerRadius, frame.Palette.Accent,
                alpha * ambient * (.05f + eventLevel * (.10f + frame.Snare * .09f)));
            DrawCornerGlow(canvas, paint, new SKPoint(width, height), cornerRadius, frame.Palette.Light,
                alpha * ambient * (.06f + eventLevel * (.11f + frame.Bass * .08f)));
            DrawCornerGlow(canvas, paint, new SKPoint(0, height), cornerRadius, frame.Palette.Accent,
                alpha * ambient * (.05f + eventLevel * (.10f + frame.Fill * .09f)));
        }

        if (frame.EnergyBurstEffect)
            DrawEnergyBursts(canvas, paint, width, height, radius, frame, alpha, eventLevel);
        if (frame.AuroraEffect)
            DrawAurora(canvas, paint, width, height, band, frame, alpha);
        if (frame.NeonOutlineEffect)
            DrawEdgeOutline(canvas, paint, width, height, band, frame, alpha, eventLevel);
        if (frame.LightningFractureEffect)
            DrawLightningFractures(canvas, paint, width, height, band, frame, alpha);

        // A border stroke is an accent for fills and transients, not the default texture.
        if (frame.WaveEffect && (frame.Transient > .55f || frame.Fill > .66f))
        {
            var phase = frame.Seed * 9f + drift * (.35f + frame.RhythmDensity * .4f);
            DrawBorderWave(canvas, paint, width, height, band, frame, phase, true, 0);
            if (frame.Fill > .72f) DrawBorderWave(canvas, paint, width, height, band, frame, phase + 1.31f, false, 1);
        }
    }

    private static void DrawEdgeOutline(SKCanvas canvas, SKPaint paint, float width, float height, float band,
        SceneFrame frame, float alpha, float eventLevel)
    {
        var inset = band * .075f;
        var rect = new SKRect(inset, inset, width - inset, height - inset);
        using var outline = new SKPath();
        outline.AddRoundRect(rect, band * .18f, band * .18f);
        var baseOpacity = alpha * frame.NeonOutlineIntensity * frame.EdgeOutlineIntensity
            * (.07f + eventLevel * (.18f + frame.CircularPulseIntensity * .10f));
        Stroke(canvas, paint, outline, frame.Palette.Accent,
            baseOpacity * (.55f + frame.EdgeOutlineGlow * .45f), Math.Max(1.2f, band * (.010f + frame.EdgeOutlineThickness * .025f)));
        Stroke(canvas, paint, outline, frame.Palette.Light,
            baseOpacity * (.35f + frame.EdgeOutlineGlow * .35f), Math.Max(.6f, band * (.003f + frame.EdgeOutlineThickness * .010f)));

        if (frame.Paused) return;
        var perimeter = Fraction(frame.Time * (.10f + frame.RhythmDensity * .31f) + frame.Seed * .23f) * 4f;
        var segment = (int)perimeter;
        var progress = perimeter - segment;
        var point = segment switch
        {
            0 => new SKPoint(inset + progress * (width - inset * 2), inset),
            1 => new SKPoint(width - inset, inset + progress * (height - inset * 2)),
            2 => new SKPoint(width - inset - progress * (width - inset * 2), height - inset),
            _ => new SKPoint(inset, height - inset - progress * (height - inset * 2))
        };
        var travelOpacity = alpha * frame.NeonOutlineIntensity * frame.EdgeOutlineIntensity * frame.EdgeOutlineGlow
            * (.12f + eventLevel * (.30f + frame.Transient * .18f));
        paint.Style = SKPaintStyle.Fill;
        paint.StrokeCap = SKStrokeCap.Round;
        paint.Color = Color(frame.Palette.Light, travelOpacity * .42f);
        canvas.DrawCircle(point, Math.Max(2.5f, band * .045f), paint);
        paint.Color = Color(frame.Palette.Light, travelOpacity);
        canvas.DrawCircle(point, Math.Max(1f, band * .014f), paint);
    }

    private static void DrawEdgeSpot(SKCanvas canvas, SKPaint paint, SKPoint center, float radius,
        Vector3 tint, float opacity)
    {
        using var shader = SKShader.CreateRadialGradient(center, radius,
            [Color(tint, opacity), Color(tint, opacity * .24f), Color(tint, 0)],
            [0f, .34f, 1f], SKShaderTileMode.Clamp);
        paint.Shader = shader;
        canvas.DrawCircle(center, radius, paint);
        paint.Shader = null;
    }

    private static void DrawCornerGlow(SKCanvas canvas, SKPaint paint, SKPoint center, float radius,
        Vector3 tint, float opacity)
    {
        using var shader = SKShader.CreateRadialGradient(center, radius,
            [Color(tint, opacity), Color(tint, opacity * .22f), Color(tint, 0)],
            [0f, .36f, 1f], SKShaderTileMode.Clamp);
        paint.Shader = shader;
        canvas.DrawCircle(center, radius, paint);
        paint.Shader = null;
    }

    private static void DrawBorderWave(SKCanvas canvas, SKPaint paint, float width, float height, float band,
        SceneFrame frame, float phase, bool horizontal, int lane)
    {
        var path = new SKPath();
        var steps = 40;
        var amplitude = band * (.12f + frame.Mid * .22f + frame.Bass * .16f);
        var offset = band * (.18f + lane * .16f);
        var speed = frame.Time * (.45f + frame.Energy * .34f);
        for (var i = 0; i <= steps; i++)
        {
            var u = i / (float)steps;
            var wave = MathF.Sin(u * 10.5f + speed + phase) * amplitude;
            wave += MathF.Sin(u * 23f - speed * .71f + phase * 1.7f) * amplitude * (.23f + frame.Treble * .13f);
            if (horizontal)
            {
                var x = u * width;
                var y = lane % 2 == 0 ? offset + wave : height - offset - wave;
                if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
            }
            else
            {
                var x = lane % 2 == 0 ? offset + wave : width - offset - wave;
                var y = u * height;
                if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
            }
        }
        var tint = lane % 2 == 0 ? frame.Palette.Accent : frame.Palette.Light;
        var intensity = frame.WaveEffectIntensity;
        Stroke(canvas, paint, path, tint, frame.OverlayOpacity * intensity * (.08f + frame.Energy * .12f), band * .13f);
        Stroke(canvas, paint, path, tint, frame.OverlayOpacity * intensity * (.18f + frame.Treble * .16f), band * .035f);
        path.Dispose();
    }

    private static void DrawEnergyBursts(SKCanvas canvas, SKPaint paint, float width, float height, float radius,
        SceneFrame frame, float alpha, float eventLevel)
    {
        var intensity = (float)frame.EnergyBurstIntensity;
        var response = Math.Clamp(eventLevel * intensity, 0, 1.6f);
        if (response < .035f) return;
        var kick = new SKPoint(width * (.16f + .04f * MathF.Sin(frame.Seed * 8)), 0);
        var snare = new SKPoint(width, height * (.28f + .09f * MathF.Sin(frame.Seed * 5 + 1)));
        var fill = new SKPoint(width * (.82f + .06f * MathF.Cos(frame.Seed * 6)), height);
        DrawEdgeSpot(canvas, paint, kick, radius * (.58f + frame.Kick * .48f), frame.Palette.Light,
            alpha * response * (.10f + frame.Kick * .30f));
        DrawEdgeSpot(canvas, paint, snare, radius * (.50f + frame.Snare * .42f), frame.Palette.Accent,
            alpha * response * (.08f + frame.Snare * .25f));
        DrawEdgeSpot(canvas, paint, fill, radius * (.56f + frame.Fill * .44f), frame.Palette.Light,
            alpha * response * (.08f + frame.Fill * .22f));
    }

    private static void DrawAurora(SKCanvas canvas, SKPaint paint, float width, float height, float band,
        SceneFrame frame, float alpha)
    {
        var intensity = (float)frame.AuroraIntensity;
        var motion = frame.Paused ? 0 : frame.Time;
        for (var layer = 0; layer < 3; layer++)
        {
            var phase = motion * (.20f + layer * .05f) + frame.Seed * 8f + layer * 1.7f;
            var topY = band * (.16f + layer * .16f);
            var bottomY = height - topY;
            using var top = OpenPath(88, p => new SKPoint(p * width,
                topY + band * (.10f + frame.Mid * .08f) * MathF.Sin(p * 9.2f + phase)
                + band * .035f * MathF.Sin(p * 23f - phase * .7f)));
            using var bottom = OpenPath(88, p => new SKPoint(p * width,
                bottomY + band * (.10f + frame.Mid * .08f) * MathF.Sin(p * 8.6f - phase + 1.2f)));
            var tint = layer % 2 == 0 ? frame.Palette.Accent : frame.Palette.Light;
            Stroke(canvas, paint, top, tint, alpha * intensity * (.08f + frame.Energy * .05f), band * (.12f - layer * .022f));
            Stroke(canvas, paint, bottom, tint, alpha * intensity * (.07f + frame.Energy * .045f), band * (.10f - layer * .018f));
            if (layer == 0)
            {
                using var left = OpenPath(72, p => new SKPoint(
                    band * (.18f + frame.Bass * .06f) * MathF.Sin(p * 8.4f + phase) + band * .14f,
                    p * height));
                using var right = OpenPath(72, p => new SKPoint(
                    width - band * (.18f + frame.Bass * .06f) * MathF.Sin(p * 8.0f - phase) - band * .14f,
                    p * height));
                Stroke(canvas, paint, left, frame.Palette.Light, alpha * intensity * .055f, band * .085f);
                Stroke(canvas, paint, right, frame.Palette.Accent, alpha * intensity * .05f, band * .085f);
            }
        }
    }

    private static void DrawLightningFractures(SKCanvas canvas, SKPaint paint, float width, float height, float band,
        SceneFrame frame, float alpha)
    {
        if (frame.Paused) return;
        var reactivePressure = frame.LightningReactive
            ? Math.Clamp(frame.Energy * .28f + frame.Kick * .42f + frame.Transient * .34f
                + frame.Fill * .18f, 0, 1) * frame.LightningReactiveLength
            : 0;
        var power = Math.Max(frame.LightningStrike, reactivePressure);
        if (power < .035f) return;

        var intensity = frame.LightningFractureIntensity;
        var length = Math.Clamp(frame.LightningMinLength
            + (frame.LightningMaxLength - frame.LightningMinLength)
            * Math.Clamp(power + reactivePressure * .35f, 0, 1), .08f, 1f);
        var strikeCount = Math.Clamp(1 + (int)MathF.Floor(power * (.65f + frame.LightningBranching * 2.2f)), 1, 3);
        var coverage = Math.Clamp(frame.LightningEdgeCoverage, .10f, 1f);
        var strikeFade = power * (.34f + frame.LightningGlow * .66f);
        var coreWidth = Math.Max(1.1f, band * (.006f + frame.LightningThickness * .022f));

        for (var i = 0; i < strikeCount; i++)
        {
            var phase = frame.Seed * 17f + i * 2.11f + frame.Time * (.5f + frame.RhythmDensity * .4f);
            var side = (int)(Fraction(frame.Seed * 7.3f + i * 1.71f) * 4);
            var anchor = .08f + Fraction(phase * .17f + i * .31f) * (.84f * coverage);
            var points = new SKPoint[8];
            using var path = new SKPath();
            for (var step = 0; step < points.Length; step++)
            {
                var p = step / (points.Length - 1f);
                var jag = band * (.03f + .075f * MathF.Sin(phase + step * 2.7f));
                var along = Math.Clamp(anchor + (p - .5f) * (.09f + coverage * .13f)
                    + MathF.Sin(phase * .6f + step * 1.4f) * .025f, .025f, .975f);
                var depth = band * (.025f + p * (.18f + length * 1.55f));
                var lateral = band * (.07f + p * .14f) * MathF.Sin(phase * .4f + step * 1.9f);
                points[step] = side switch
                {
                    0 => new SKPoint(along * width + lateral, depth + jag),
                    1 => new SKPoint(width - depth - jag, along * height + lateral),
                    2 => new SKPoint(along * width - lateral, height - depth - jag),
                    _ => new SKPoint(depth + jag, along * height - lateral)
                };
                if (step == 0) path.MoveTo(points[step]); else path.LineTo(points[step]);
            }
            var tint = i % 2 == 0 ? frame.Palette.Light : frame.Palette.Accent;
            Stroke(canvas, paint, path, tint, alpha * intensity * strikeFade
                * (.045f + frame.LightningGlow * .16f), coreWidth * (4.5f + frame.LightningGlow * 4.5f));
            Stroke(canvas, paint, path, tint, alpha * intensity * strikeFade
                * (.18f + frame.LightningGlow * .24f), coreWidth * 1.9f);
            Stroke(canvas, paint, path, frame.Palette.Light, alpha * intensity * strikeFade
                * (.28f + frame.LightningGlow * .24f), coreWidth * (.48f + frame.LightningThickness * .40f));

            var branches = Math.Clamp((int)MathF.Round(frame.LightningBranching * 2.4f), 0, 3);
            for (var branch = 0; branch < branches; branch++)
            {
                var originIndex = 2 + (branch * 2) % 4;
                using var branchPath = new SKPath();
                var origin = points[originIndex];
                var direction = branch % 2 == 0 ? 1f : -1f;
                var spread = band * (.12f + frame.LightningBranching * .34f) * direction;
                branchPath.MoveTo(origin);
                for (var step = 1; step <= 3; step++)
                {
                    var p = step / 3f;
                    var depth = band * (.08f + p * length * .68f);
                    var zig = band * .055f * MathF.Sin(phase + branch * 2.2f + step * 2.1f);
                    var along = spread * p + zig;
                    var point = side switch
                    {
                        0 => new SKPoint(origin.X + along, origin.Y + depth),
                        1 => new SKPoint(origin.X - depth, origin.Y + along),
                        2 => new SKPoint(origin.X + along, origin.Y - depth),
                        _ => new SKPoint(origin.X + depth, origin.Y + along)
                    };
                    branchPath.LineTo(point);
                }
                Stroke(canvas, paint, branchPath, tint, alpha * intensity * strikeFade
                    * frame.LightningBranching * (.10f + frame.LightningGlow * .16f), coreWidth * .72f);
            }
        }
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

    private static float Fraction(float value) => value - MathF.Floor(value);
}
