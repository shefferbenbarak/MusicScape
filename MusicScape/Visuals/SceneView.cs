using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
        [00:03.00] while quiet colors gather
        [00:03.00] around the edge of night
        [00:09.00] We trace the quiet light
        [00:11.00] 
        [00:15.00] Every color finds a voice in the room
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
    private LyricSheet? formattedLyrics, formattedLyricsSource;
    private int formattedMaxWords;
    private bool formattedSplit;
    private string? lyricLayoutKey;
    private LyricCue? shownCue;
    private string? lyricPlacementKey;
    private int lyricPlacementSlot;
    private float laidOutVibe = -1;
    private TextLayout? words, wordsShadow, wordsGlow;
    private LyricLayer[] progressiveLines = [];
    private int layoutMaxLines;
    private bool layoutProgressive;
    private double textWidth;
    private TextAlignment alignment;
    private float lyricAnchor;
    private float lyricX, lyricWidth;
    private float placementFromX = .5f, placementFromY = .82f;
    private float placementTargetX = .5f, placementTargetY = .82f;
    private double placementTransitionStart;
    private bool placementInitialized;
    private Rect lyricHitBounds;
    private bool draggingLyrics;

    public event Action<double, double>? LyricDragged;

    public SceneView(Func<SceneInput> input, bool preview = false, bool captions = true, float variant = 0)
    {
        this.input = input;
        this.preview = preview;
        this.captions = captions;
        this.variant = variant;
        IsHitTestVisible = preview;
        ClipToBounds = true;
        if (preview)
        {
            PointerPressed += PreviewPointerPressed;
            PointerMoved += PreviewPointerMoved;
            PointerReleased += PreviewPointerReleased;
            PointerCaptureLost += PreviewPointerCaptureLost;
        }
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
        var maxRate = state.Settings.FramesPerSecond;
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
        var placementKey = $"{state.Track?.Identity ?? (state.Demo ? "demo" : "waiting")}|{state.Settings.LyricPosition}|{state.Settings.LyricPositionX:0.000}|{state.Settings.LyricPositionY:0.000}|{state.Settings.LyricAlignment}|{state.Settings.LyricMovementMode}|{state.Settings.Vibe}";
        if (placementKey != lyricPlacementKey)
        {
            lyricPlacementKey = placementKey;
            lyricPlacementSlot = StableSlot(placementKey);
            ResetLyricLayout();
        }
        var sourceLyrics = state.Demo ? DemoLyrics : state.Lyrics;
        if (!ReferenceEquals(sourceLyrics, formattedLyricsSource) || formattedMaxWords != state.Settings.MaxLyricWords ||
            formattedSplit != state.Settings.LimitLyricWords)
        {
            formattedLyricsSource = sourceLyrics;
            formattedMaxWords = state.Settings.MaxLyricWords;
            formattedSplit = state.Settings.LimitLyricWords;
            formattedLyrics = sourceLyrics is null ? null : formattedSplit
                ? sourceLyrics.WithPhraseLimit(formattedMaxWords) : sourceLyrics;
            ResetLyricLayout();
        }
        var layoutKey = $"{state.Settings.Mode}|{state.Settings.LyricFontScale:0.###}|"
            + $"{state.Settings.LyricLineSpacing:0.###}|{state.Settings.TypographyIntensity:0.###}|"
            + $"{state.Settings.LyricAlignment}|{state.Settings.MaxLyricLines}|{state.Settings.ProgressiveLyrics}";
        if (layoutKey != lyricLayoutKey)
        {
            lyricLayoutKey = layoutKey;
            ResetLyricLayout();
        }
        frame = motion.Advance(elapsed - lastTick, state.Settings, state.Audio, state.Track, state.Demo, variant);
        lastTick = elapsed;
    }

    private void ResetLyricLayout()
    {
        shownCue = null;
        words = null;
        wordsShadow = null;
        wordsGlow = null;
        progressiveLines = [];
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        if (rect.Width < 2 || rect.Height < 2) return;
        context.Custom(new SceneOperation(rect, frame));
        if (!captions) return;
        DrawLyrics(context, rect);
        DrawTrack(context, rect);
    }

    private void DrawLyrics(DrawingContext context, Rect bounds)
    {
        lyricHitBounds = new Rect();
        if (!state.Settings.ShowLyrics) return;
        var position = state.Demo ? lastTick % 26 : (state.Track?.PositionNow ?? -10) + state.Settings.LyricsOffsetMs / 1000d;
        var sheet = formattedLyrics;
        if (sheet?.Find(position) is not { } cue) return;
        if (state.Settings.ProgressiveLyrics && state.Settings.LimitLyricWords)
        {
            DrawProgressiveLyrics(context, bounds, sheet, cue, position);
            return;
        }
        var entranceDuration = frame.Vibe is 0 or 3 or 4 ? .34 : .68;
        var appear = Math.Clamp((position - cue.Time) / (entranceDuration / Math.Max(.15, state.Settings.LyricAnimationSpeed)), 0, 1);
        var end = cue.Index + 1 < sheet.Cues.Length ? sheet.Cues[cue.Index + 1].Time : cue.Time + 12;
        var dissolve = Math.Clamp((end - position) / .34, 0, 1);
        var progress = 1 - Math.Pow(1 - appear, 3);
        if (shownCue != cue || Math.Abs(textWidth - bounds.Width) >= 2 || Math.Abs(laidOutVibe - frame.Vibe) > .45f)
            LayoutLyrics(cue, bounds);

        if (words is null || wordsShadow is null) return;
        var (animatedX, animatedY) = AnimatedPlacement();
        var customPosition = state.Settings.LyricPosition == LyricPositionMode.Custom;
        var x = frame.Overlay || customPosition ? bounds.Width * animatedX : alignment switch
        {
            TextAlignment.Left => bounds.Width * .10,
            TextAlignment.Right => bounds.Width * .28,
            _ => bounds.Width * .15
        };
        var reduced = state.Settings.ReducedMotion;
        var lyricAnimation = (float)Math.Clamp(state.Settings.LyricAnimationIntensity, 0, 1.8);
        var entranceDistance = (frame.Vibe is 0 or 4 ? 13 : 20) * lyricAnimation;
        var y = bounds.Height * (frame.Overlay || customPosition ? animatedY : lyricAnchor) - words.Height / 2
            + (reduced ? 0 : (1 - progress) * entranceDistance);
        lyricHitBounds = new Rect(x, y, words.MaxWidth, words.Height);
        y = Math.Clamp(y, 25, Math.Max(25, bounds.Height - words.Height - 40));
        var opacity = Math.Clamp(.1 + .9 * progress, 0, 1) * dissolve * state.Settings.LyricOpacity;
        var pivot = new Point(x + words.MaxWidth * .5, y + words.Height * .5);
        var size = reduced ? 1 : .94 + progress * .06;
        var angle = reduced ? 0 : (1 - progress) * (cue.Index % 2 == 0 ? .025 : -.025) * lyricAnimation;
        var transform = Matrix.CreateTranslation(-pivot.X, -pivot.Y) * Matrix.CreateScale(size, size) *
            Matrix.CreateRotation(angle) * Matrix.CreateTranslation(pivot.X, pivot.Y);
        using (context.PushTransform(transform))
        using (context.PushOpacity(opacity))
        {
            if (frame.Overlay && wordsGlow is not null)
            {
                using (context.PushOpacity(.16 + state.Settings.TypographyIntensity * .14
                    + frame.Transient * .11 + (frame.Vibe is 0 or 4 ? .08 : 0)))
                {
                    wordsGlow.Draw(context, new Point(x - .9, y + 1.2));
                    wordsGlow.Draw(context, new Point(x + .9, y - .6));
                }
            }
            wordsShadow.Draw(context, new Point(x + 1.8, y + 2.2));
            if (frame.Overlay) wordsShadow.Draw(context, new Point(x - .5, y + 1.6));
            words.Draw(context, new Point(x, y));
        }
    }

    private void DrawProgressiveLyrics(DrawingContext context, Rect bounds, LyricSheet sheet, LyricCue cue, double position)
    {
        var group = cue.Group >= 0 ? cue.Group : cue.Index;
        var groupCues = sheet.Cues.Where(item => (item.Group >= 0 ? item.Group : item.Index) == group).ToArray();
        if (groupCues.Length == 0) groupCues = [cue];
        var visible = groupCues.Where(item => item.Time <= position).TakeLast(Math.Clamp(state.Settings.MaxLyricLines, 1, 4)).ToArray();
        if (visible.Length == 0) visible = [cue];
        var lastGroupIndex = Array.FindLastIndex(sheet.Cues,
            item => (item.Group >= 0 ? item.Group : item.Index) == group);
        var groupEnd = lastGroupIndex + 1 < sheet.Cues.Length ? sheet.Cues[lastGroupIndex + 1].Time
            : groupCues[^1].Time + Math.Max(4, groupCues.Length * 1.4);
        var dissolve = Math.Clamp((groupEnd - position) / (.42 / Math.Max(.15, state.Settings.LyricAnimationSpeed)), 0, 1);
        if (shownCue != cue || Math.Abs(textWidth - bounds.Width) >= 2 || Math.Abs(laidOutVibe - frame.Vibe) > .45f
            || layoutMaxLines != state.Settings.MaxLyricLines || !layoutProgressive)
            LayoutProgressiveLyrics(visible, bounds);

        if (progressiveLines.Length == 0) return;
        var reduced = state.Settings.ReducedMotion;
        var lyricAnimation = (float)Math.Clamp(state.Settings.LyricAnimationIntensity, 0, 1.8);
        var (animatedX, animatedY) = AnimatedPlacement();
        var spacing = (float)(state.Settings.LyricLineSpacing * progressiveLines[0].Words.Height);
        var totalHeight = progressiveLines.Sum(line => line.Words.Height) + spacing * Math.Max(0, progressiveLines.Length - 1);
        var customPosition = state.Settings.LyricPosition == LyricPositionMode.Custom;
        var x = frame.Overlay || customPosition ? bounds.Width * animatedX : alignment switch
        {
            TextAlignment.Left => bounds.Width * .10,
            TextAlignment.Right => bounds.Width * .28,
            _ => bounds.Width * .15
        };
        var top = bounds.Height * (frame.Overlay || customPosition ? animatedY : lyricAnchor) - totalHeight / 2;
        lyricHitBounds = new Rect(x, top, progressiveLines.Max(line => line.Words.MaxWidth), totalHeight);
        var sharp = frame.Vibe is 0 or 3 or 4;
        foreach (var line in progressiveLines)
        {
            var lineAppear = Math.Clamp((position - line.Cue.Time) /
                ((sharp ? .30 : .58) / Math.Max(.15, state.Settings.LyricAnimationSpeed)), 0, 1);
            var lineProgress = 1 - Math.Pow(1 - lineAppear, 3);
            var y = top + (reduced ? 0 : (1 - lineProgress) * (sharp ? 10 : 16) * lyricAnimation);
            y = Math.Clamp(y, 20, Math.Max(20, bounds.Height - line.Words.Height - 30));
            var lineOpacity = Math.Clamp(.12 + .88 * lineProgress, 0, 1) * dissolve * state.Settings.LyricOpacity;
            DrawLyricLayer(context, line, x, y, lineOpacity, line.Cue.Index);
            top += line.Words.Height + spacing;
        }
    }

    private void DrawLyricLayer(DrawingContext context, LyricLayer line, double x, double y, double opacity, int cueIndex)
    {
        var pivot = new Point(x + line.Words.MaxWidth * .5, y + line.Words.Height * .5);
        var transform = Matrix.CreateTranslation(-pivot.X, -pivot.Y) * Matrix.CreateScale(1, 1) *
            Matrix.CreateRotation(state.Settings.ReducedMotion ? 0 : ((cueIndex % 2 == 0 ? .012 : -.012) *
                Math.Clamp(state.Settings.LyricAnimationIntensity, 0, 1.8))) *
            Matrix.CreateTranslation(pivot.X, pivot.Y);
        using (context.PushTransform(transform))
        using (context.PushOpacity(opacity))
        {
            if (frame.Overlay)
            {
                using (context.PushOpacity(.12 + state.Settings.TypographyIntensity * .12 + frame.Transient * .10))
                {
                    line.Glow.Draw(context, new Point(x - .8, y + 1.0));
                    line.Glow.Draw(context, new Point(x + .8, y - .5));
                }
            }
            line.Shadow.Draw(context, new Point(x + 1.5, y + 1.9));
            line.Words.Draw(context, new Point(x, y));
        }
    }

    private void LayoutLyrics(LyricCue cue, Rect bounds)
    {
        shownCue = cue;
        laidOutVibe = frame.Vibe;
        layoutProgressive = false;
        layoutMaxLines = 0;
        textWidth = bounds.Width;
        var position = state.Settings.LyricPosition == LyricPositionMode.Adaptive
            ? AdaptiveSlot(cue.Index) : lyricPlacementSlot;
        (alignment, lyricAnchor) = position switch
        {
            0 => (TextAlignment.Center, .69f),
            1 => (TextAlignment.Left, .36f),
            2 => (TextAlignment.Right, .61f),
            3 => (TextAlignment.Center, .48f),
            _ => (TextAlignment.Left, .76f)
        };
        lyricX = alignment switch
        {
            TextAlignment.Left => .10f,
            TextAlignment.Right => .28f,
            _ => .15f
        };
        lyricWidth = alignment == TextAlignment.Center ? .70f : .62f;
        if (state.Settings.LyricPosition == LyricPositionMode.Custom)
            lyricWidth = frame.Overlay ? .42f : .62f;
        else if (frame.Overlay)
            SetOverlayLyricPlacement(position, bounds, cue.Index);

        ApplyLyricAlignment();
        if (state.Settings.LyricPosition == LyricPositionMode.Custom)
            SetCustomLyricPlacement();
        BeginPlacementTransition();
        var layer = CreateLyricLayer(cue, bounds, position);
        words = layer.Words;
        wordsShadow = layer.Shadow;
        wordsGlow = layer.Glow;
    }

    private void LayoutProgressiveLyrics(LyricCue[] cues, Rect bounds)
    {
        shownCue = cues[^1];
        laidOutVibe = frame.Vibe;
        layoutProgressive = true;
        layoutMaxLines = state.Settings.MaxLyricLines;
        textWidth = bounds.Width;
        var position = state.Settings.LyricPosition == LyricPositionMode.Adaptive
            ? AdaptiveSlot(cues[^1].Index) : lyricPlacementSlot;
        (alignment, lyricAnchor) = position switch
        {
            0 => (TextAlignment.Center, .69f),
            1 => (TextAlignment.Left, .36f),
            2 => (TextAlignment.Right, .61f),
            _ => (TextAlignment.Center, .48f)
        };
        lyricX = alignment switch
        {
            TextAlignment.Left => .10f,
            TextAlignment.Right => .28f,
            _ => .15f
        };
        lyricWidth = alignment == TextAlignment.Center ? .70f : .62f;
        if (state.Settings.LyricPosition == LyricPositionMode.Custom)
            lyricWidth = frame.Overlay ? .42f : .62f;
        else if (frame.Overlay)
            SetOverlayLyricPlacement(position, bounds, cues[^1].Index);
        ApplyLyricAlignment();
        if (state.Settings.LyricPosition == LyricPositionMode.Custom)
            SetCustomLyricPlacement();
        BeginPlacementTransition();
        progressiveLines = cues.Select(cue => CreateLyricLayer(cue, bounds, position)).ToArray();
    }

    private LyricLayer CreateLyricLayer(LyricCue cue, Rect bounds, int position)
    {
        var compact = cue.Text.EnumerateRunes().Count() > 48;
        var overlayBase = Math.Min(bounds.Width * .064, bounds.Height * .090);
        var fullBase = Math.Min(bounds.Width * .082, bounds.Height * .116);
        var size = Math.Clamp(frame.Overlay ? overlayBase : fullBase, 20, 118) *
            (frame.Overlay ? (float)state.Settings.LyricFontScale : 1f) * (compact ? .82f : 1f);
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
        var typography = (float)state.Settings.TypographyIntensity;
        var expressive = frame.Vibe is 1 or 2 or 6;
        var sharp = frame.Vibe is 0 or 3 or 4;
        var serif = frame.Overlay ? expressive || position != 1 || typography > .4f : position != 1 && position != 4;
        var italic = serif && (position == 2 || expressive || (frame.Overlay && typography > .72f && cue.Index % 3 == 0));
        var face = new Typeface(serif ? FilmFont : InterfaceFont, italic ? FontStyle.Italic : FontStyle.Normal,
            sharp && frame.Overlay ? FontWeight.SemiBold : serif && typography > .74f ? FontWeight.SemiBold
                : serif ? FontWeight.Normal : FontWeight.SemiBold);
        var width = bounds.Width * lyricWidth;
        var lineHeight = size * (1 + Math.Clamp(state.Settings.LyricLineSpacing, 0, .60));
        var words = new TextLayout(cue.Text, face, size, new SolidColorBrush(CaptionColor), alignment, TextWrapping.Wrap,
            TextTrimming.WordEllipsis, flowDirection: flow, maxWidth: width, lineHeight: lineHeight, maxLines: 4);
        var wordsShadow = new TextLayout(cue.Text, face, size, Shadow, alignment, TextWrapping.Wrap,
            TextTrimming.WordEllipsis, flowDirection: flow, maxWidth: width, lineHeight: lineHeight, maxLines: 4);
        var wordsGlow = new TextLayout(cue.Text, face, size,
            new SolidColorBrush(ToAvaloniaColor(frame.Palette.Accent, (byte)(92 + typography * 70))), alignment,
            TextWrapping.Wrap, TextTrimming.WordEllipsis, flowDirection: flow, maxWidth: width, lineHeight: lineHeight, maxLines: 4);
        return new LyricLayer(cue, words, wordsShadow, wordsGlow);
    }

    private void SetOverlayLyricPlacement(int position, Rect bounds, int cueIndex)
    {
        var mode = state.Settings.LyricPosition;
        if (mode == LyricPositionMode.Custom)
        {
            SetCustomLyricPlacement();
            return;
        }
        switch (mode)
        {
            case LyricPositionMode.TopLeft:
                SetFixedOverlayPlacement(TextAlignment.Left, .055f, .13f, .38f);
                return;
            case LyricPositionMode.TopRight:
                SetFixedOverlayPlacement(TextAlignment.Right, .565f, .13f, .38f);
                return;
            case LyricPositionMode.BottomLeft:
                SetFixedOverlayPlacement(TextAlignment.Left, .055f, .87f, .38f);
                return;
            case LyricPositionMode.BottomRight:
                SetFixedOverlayPlacement(TextAlignment.Right, .565f, .87f, .38f);
                return;
            case LyricPositionMode.TopEdge:
                SetFixedOverlayPlacement(TextAlignment.Center, .22f, .11f, .56f);
                return;
            case LyricPositionMode.BottomEdge:
                SetFixedOverlayPlacement(TextAlignment.Center, .22f, .89f, .56f);
                return;
            case LyricPositionMode.LeftEdge:
                SetFixedOverlayPlacement(TextAlignment.Left, .045f, .50f, .34f);
                return;
            case LyricPositionMode.RightEdge:
                SetFixedOverlayPlacement(TextAlignment.Right, .615f, .50f, .34f);
                return;
        }
        // Keep old saved modes deterministic for settings written by earlier builds.
        if (mode == LyricPositionMode.Edges)
        {
            SetFixedOverlayPlacement(TextAlignment.Center, .22f, .89f, .56f);
            return;
        }
        if (mode == LyricPositionMode.Corners)
        {
            SetFixedOverlayPlacement(TextAlignment.Left, .055f, .87f, .38f);
            return;
        }
        var slot = mode == LyricPositionMode.Adaptive ? AdaptiveSlot(cueIndex) : lyricPlacementSlot;
        var sideMode = mode == LyricPositionMode.Edges ||
            mode == LyricPositionMode.Adaptive && slot % 2 == 0;
        if (sideMode)
        {
            lyricWidth = .36f;
            switch (slot)
            {
                case 0: alignment = TextAlignment.Center; lyricAnchor = .13f; lyricX = .32f; break;
                case 1: alignment = TextAlignment.Right; lyricAnchor = .48f; lyricX = .58f; break;
                case 2: alignment = TextAlignment.Center; lyricAnchor = .87f; lyricX = .32f; break;
                default: alignment = TextAlignment.Left; lyricAnchor = .52f; lyricX = .055f; break;
            }
        }
        else
        {
            lyricWidth = .39f;
            switch (slot)
            {
                case 0: alignment = TextAlignment.Left; lyricAnchor = .15f; lyricX = .055f; break;
                case 1: alignment = TextAlignment.Right; lyricAnchor = .15f; lyricX = .56f; break;
                case 2: alignment = TextAlignment.Right; lyricAnchor = .85f; lyricX = .56f; break;
                default: alignment = TextAlignment.Left; lyricAnchor = .85f; lyricX = .055f; break;
            }
        }
    }

    private void SetFixedOverlayPlacement(TextAlignment textAlignment, float x, float anchor, float width)
    {
        alignment = textAlignment;
        lyricX = x;
        lyricAnchor = anchor;
        lyricWidth = width;
    }

    private void ApplyLyricAlignment()
    {
        switch (state.Settings.LyricAlignment)
        {
            case LyricAlignmentMode.Left:
                alignment = TextAlignment.Left;
                break;
            case LyricAlignmentMode.Center:
                alignment = TextAlignment.Center;
                break;
            case LyricAlignmentMode.Right:
                alignment = TextAlignment.Right;
                break;
        }
    }

    private void SetCustomLyricPlacement()
    {
        lyricX = Math.Clamp((float)state.Settings.LyricPositionX - lyricWidth * .5f, .02f, .98f - lyricWidth);
        lyricAnchor = Math.Clamp((float)state.Settings.LyricPositionY, .04f, .96f);
    }

    private void BeginPlacementTransition()
    {
        var current = placementInitialized ? AdaptivePlacement() : (placementTargetX, placementTargetY);
        placementFromX = current.Item1;
        placementFromY = current.Item2;
        placementTargetX = lyricX;
        placementTargetY = lyricAnchor;
        placementTransitionStart = frame.Time;
        placementInitialized = true;
    }

    private (float X, float Y) AdaptivePlacement()
    {
        if (state.Settings.LyricMovementMode != LyricMovementMode.Adaptive)
            return (placementTargetX, placementTargetY);
        var progress = Math.Clamp((float)((frame.Time - placementTransitionStart) / 1.15), 0, 1);
        var eased = progress * progress * (3 - 2 * progress);
        return (Lerp(placementFromX, placementTargetX, eased), Lerp(placementFromY, placementTargetY, eased));
    }

    private (float X, float Y) AnimatedPlacement()
    {
        var (x, y) = state.Settings.LyricMovementMode == LyricMovementMode.Adaptive
            ? AdaptivePlacement() : (lyricX, lyricAnchor);
        if (state.Settings.ReducedMotion || state.Settings.LyricMovementMode == LyricMovementMode.Static)
            return (x, y);

        var distance = (float)Math.Clamp(state.Settings.LyricMovementIntensity, 0, 1) * .12f;
        var speed = (float)Math.Clamp(state.Settings.LyricMovementSpeed, 0, 1.5);
        var phase = (float)(frame.Time * (.22 + speed * .72));
        switch (state.Settings.LyricMovementMode)
        {
            case LyricMovementMode.Drift:
                x += MathF.Sin(phase + lyricPlacementSlot) * distance;
                y += MathF.Cos(phase * .83f + lyricPlacementSlot * 1.7f) * distance * .68f;
                break;
            case LyricMovementMode.Slide:
                var direction = (float)(state.Settings.LyricMovementDirection * Math.PI / 180d);
                var travel = MathF.Sin(phase) * distance;
                x += MathF.Cos(direction) * travel;
                y += MathF.Sin(direction) * travel;
                break;
            case LyricMovementMode.Adaptive:
                var response = Math.Clamp(frame.Transient * .65f + frame.Fill * .25f + frame.Pulse * .10f, 0, 1);
                x += MathF.Sin(phase * .55f + lyricPlacementSlot) * distance * .35f * response;
                y += MathF.Cos(phase * .41f + lyricPlacementSlot) * distance * .24f * response;
                break;
        }
        return (Math.Clamp(x, .01f, .99f), Math.Clamp(y, .01f, .99f));
    }

    private static float Lerp(float from, float to, float amount) => from + (to - from) * amount;

    private static int AdaptiveSlot(int cueIndex) => StableSlot($"adaptive:{cueIndex}");

    private void PreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!preview || !lyricHitBounds.Contains(e.GetPosition(this))) return;
        draggingLyrics = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void PreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!draggingLyrics || Bounds.Width < 2 || Bounds.Height < 2) return;
        var point = e.GetPosition(this);
        LyricDragged?.Invoke(Math.Clamp(point.X / Bounds.Width, .05, .95),
            Math.Clamp(point.Y / Bounds.Height, .05, .95));
        e.Handled = true;
    }

    private void PreviewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!draggingLyrics) return;
        draggingLyrics = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void PreviewPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => draggingLyrics = false;

    private static int StableSlot(string value)
    {
        unchecked
        {
            var hash = 17;
            foreach (var character in value) hash = hash * 31 + character;
            return (hash & int.MaxValue) % 4;
        }
    }

    private static Color ToAvaloniaColor(Vector3 color, byte alpha) => Color.FromArgb(alpha,
        (byte)Math.Clamp(color.X * 255, 0, 255), (byte)Math.Clamp(color.Y * 255, 0, 255),
        (byte)Math.Clamp(color.Z * 255, 0, 255));

    private readonly record struct LyricLayer(LyricCue Cue, TextLayout Words, TextLayout Shadow, TextLayout Glow);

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
