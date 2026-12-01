using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.VisualTree;
using MusicScape.Audio;
using MusicScape.Media;

namespace MusicScape.Visuals;

internal readonly record struct SceneInput(Settings Settings, AudioFrame Audio, Track? Track, LyricSheet? Lyrics, bool Demo);

internal sealed class SceneView : Control
{
    private static readonly FontFamily FilmFont = new("avares://MusicScape/Assets#Instrument Serif");
    private static readonly FontFamily InterfaceFont = new("avares://Avalonia.Fonts.Inter/Assets#Inter");
    private static readonly Color CaptionColor = Color.Parse("#FFEFEB");
    private static readonly IBrush Shadow = new SolidColorBrush(Color.FromArgb(216, 13, 8, 17));
    private static readonly LyricSheet DemoLyrics = LyricSheet.Parse("""
        [00:03.00] Let the dark unfold
        [00:07.00] We trace the quiet light
        [00:11.00] 
        [00:15.00] Every color finds a voice
        [00:19.50] And the night begins to move
        [00:24.00] 
        """);

    private readonly Func<SceneInput> input;
    private readonly SceneMotion motion = new();
    private readonly bool preview, captions;
    private readonly float variant;
    private readonly Stopwatch watch = Stopwatch.StartNew();
    private bool animating, queued;
    private double lastTick;
    private SceneInput state;
    private SceneFrame frame;
    private string? trackId;
    private double titleStarted;
    private TextLayout? trackTitle, trackArtist;
    private LyricCue? shownCue;
    private TextLayout? words, wordsShadow;
    private double textWidth;
    private TextAlignment alignment;
    private float lyricAnchor;

    public SceneView(Func<SceneInput> input, bool preview = false, bool captions = true, float variant = 0)
    {
        this.input = input;
        this.preview = preview;
        this.captions = captions;
        this.variant = variant;
        IsHitTestVisible = false;
        ClipToBounds = true;
        Step();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        animating = true;
        Queue();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        animating = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void Queue()
    {
        if (!queued && animating && TopLevel.GetTopLevel(this) is { } root)
        {
            queued = true;
            root.RequestAnimationFrame(OnFrame);
        }
    }

    private void OnFrame(TimeSpan _)
    {
        queued = false;
        if (!animating) return;
        var elapsed = watch.Elapsed.TotalSeconds;
        var maxRate = preview ? 30 : state.Settings.FramesPerSecond;
        if (IsEffectivelyVisible && elapsed - lastTick >= 1d / maxRate - .002)
        {
            Step();
            InvalidateVisual();
        }
        Queue();
    }

    public void Step()
    {
        var elapsed = watch.Elapsed.TotalSeconds;
        state = input();
        frame = motion.Advance(elapsed - lastTick, state.Settings, state.Audio, state.Track, state.Demo, preview, variant);
        lastTick = elapsed;
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        if (rect.Width < 2 || rect.Height < 2) return;
        context.Custom(new SceneOperation(rect, frame));
        if (preview || !captions) return;
        DrawLyrics(context, rect);
        DrawTrack(context, rect);
    }

    private void DrawLyrics(DrawingContext context, Rect bounds)
    {
        if (!state.Settings.ShowLyrics) return;
        var position = state.Demo ? lastTick % 26 : (state.Track?.PositionNow ?? -10) + state.Settings.LyricsOffsetMs / 1000d;
        var sheet = state.Demo ? DemoLyrics : state.Lyrics;
        if (sheet?.Find(position) is not { } cue) return;
        var appear = Math.Clamp((position - cue.Time) / .55, 0, 1);
        var end = cue.Index + 1 < sheet.Cues.Length ? sheet.Cues[cue.Index + 1].Time : cue.Time + 12;
        var dissolve = Math.Clamp((end - position) / .34, 0, 1);
        var progress = 1 - Math.Pow(1 - appear, 3);
        if (shownCue != cue || Math.Abs(textWidth - bounds.Width) >= 2)
            LayoutLyrics(cue, bounds);

        if (words is null || wordsShadow is null) return;
        var x = alignment switch
        {
            TextAlignment.Left => bounds.Width * .10,
            TextAlignment.Right => bounds.Width * .28,
            _ => bounds.Width * .15
        };
        var reduced = state.Settings.ReducedMotion;
        var y = bounds.Height * lyricAnchor - words.Height / 2 + (reduced ? 0 : (1 - progress) * 20);
        y = Math.Clamp(y, 25, Math.Max(25, bounds.Height - words.Height - 40));
        var opacity = Math.Clamp(.1 + .9 * progress, 0, 1) * dissolve;
        var pivot = new Point(x + words.MaxWidth * .5, y + words.Height * .5);
        var size = reduced ? 1 : .94 + progress * .06;
        var angle = reduced ? 0 : (1 - progress) * (cue.Index % 2 == 0 ? .025 : -.025);
        var transform = Matrix.CreateTranslation(-pivot.X, -pivot.Y) * Matrix.CreateScale(size, size) *
            Matrix.CreateRotation(angle) * Matrix.CreateTranslation(pivot.X, pivot.Y);
        using (context.PushTransform(transform))
        using (context.PushOpacity(opacity))
        {
            wordsShadow.Draw(context, new Point(x + 1.8, y + 2.2));
            if (frame.Overlay) wordsShadow.Draw(context, new Point(x - .5, y + 1.6));
            words.Draw(context, new Point(x, y));
        }
    }

    private void LayoutLyrics(LyricCue cue, Rect bounds)
    {
        shownCue = cue;
        textWidth = bounds.Width;
        var position = (cue.Index + (int)(frame.Seed * 5)) % 5;
        (alignment, lyricAnchor) = position switch
        {
            0 => (TextAlignment.Center, .69f),
            1 => (TextAlignment.Left, .36f),
            2 => (TextAlignment.Right, .61f),
            3 => (TextAlignment.Center, .48f),
            _ => (TextAlignment.Left, .76f)
        };
        var compact = cue.Text.EnumerateRunes().Count() > 55;
        var size = Math.Clamp(Math.Min(bounds.Width * .082, bounds.Height * .116), 23, 118) * (compact ? .73 : 1);
        var flow = FlowDirection.LeftToRight;
        foreach (var rune in cue.Text.EnumerateRunes())
        {
            if (rune.Value is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF)
            {
                flow = FlowDirection.RightToLeft;
                break;
            }
            var category = System.Text.Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.OtherLetter) break;
        }
        var serif = position != 1 && position != 4;
        var face = new Typeface(serif ? FilmFont : InterfaceFont, serif && position == 2 ? FontStyle.Italic : FontStyle.Normal,
            serif ? FontWeight.Normal : FontWeight.SemiBold);
        var width = bounds.Width * (alignment == TextAlignment.Center ? .70 : .62);
        words = new TextLayout(cue.Text, face, size, new SolidColorBrush(CaptionColor), alignment, TextWrapping.Wrap,
            TextTrimming.WordEllipsis, flowDirection: flow, maxWidth: width, maxLines: 4);
        wordsShadow = new TextLayout(cue.Text, face, size, Shadow, alignment, TextWrapping.Wrap,
            TextTrimming.WordEllipsis, flowDirection: flow, maxWidth: width, maxLines: 4);
    }

    private void DrawTrack(DrawingContext context, Rect bounds)
    {
        if (!state.Settings.ShowTrack || state.Track is not { } track)
        {
            trackId = null;
            return;
        }
        if (track.Identity != trackId)
        {
            trackId = track.Identity;
            titleStarted = lastTick;
            var face = new Typeface(InterfaceFont, FontStyle.Normal, FontWeight.SemiBold);
            var artistFace = new Typeface(InterfaceFont);
            trackTitle = new TextLayout(track.Title, face, 21, Brushes.White,
                textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(140, bounds.Width * .52), maxLines: 1);
            trackArtist = new TextLayout(track.Artist, artistFace, 13, new SolidColorBrush(Color.Parse("#E1C8D8")),
                textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(140, bounds.Width * .52), maxLines: 1);
        }
        var elapsed = lastTick - titleStarted;
        if (elapsed >= 6 || trackTitle is null || trackArtist is null) return;
        using (context.PushOpacity(Math.Clamp(elapsed / .43, 0, 1) * Math.Clamp((6 - elapsed) / 1.25, 0, 1)))
        {
            var x = Math.Max(22, bounds.Width * .05);
            var y = bounds.Height - Math.Max(90, bounds.Height * .11);
            var detail = Math.Max(trackTitle.Width, trackArtist.Width);
            if (frame.Overlay)
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(173, 24, 17, 29)), null,
                    new Rect(x - 14, y - 9, detail + 40, 67), 10, 10);
            context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#F8C1B6")), 2), new Point(x, y + 1), new Point(x, y + 42));
            trackTitle.Draw(context, new Point(x + 12, y));
            trackArtist.Draw(context, new Point(x + 12, y + 27));
        }
    }

    private sealed class SceneOperation(Rect bounds, SceneFrame frame) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => false;
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature) return;
            using var lease = feature.Lease();
            ScenePainter.Render(lease.SkCanvas, (float)bounds.Width, (float)bounds.Height, frame, lease.GrContext is not null);
        }
    }
}
