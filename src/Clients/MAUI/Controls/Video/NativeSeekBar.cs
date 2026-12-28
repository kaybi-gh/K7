using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Native seek bar: progress, buffered, chapter ticks, pointer scrub, TV step scrub.
/// </summary>
public sealed class NativeSeekBar : GraphicsView
{
    /// <summary>Color of the played part until the one of the media is known.</summary>
    public static readonly Color DefaultProgressColor = Color.FromArgb(PlayerAccentCss.NeutralProgress);

    /// <summary>
    /// Color of the played part. One player at a time: the overlay sets it from the appearance
    /// settings (the color of the media, or the accent of the theme).
    /// </summary>
    public static Color ProgressColor { get; set; } = DefaultProgressColor;

    public static readonly BindableProperty PlayerProperty =
        BindableProperty.Create(nameof(Player), typeof(IPlayerService), typeof(NativeSeekBar));

    public static readonly BindableProperty ChaptersProperty =
        BindableProperty.Create(
            nameof(Chapters),
            typeof(IReadOnlyList<SeekBarChapterBuilder.Marker>),
            typeof(NativeSeekBar),
            defaultValue: Array.Empty<SeekBarChapterBuilder.Marker>(),
            propertyChanged: (b, _, _) => ((NativeSeekBar)b).Invalidate());

    public static readonly BindableProperty PreviewTimeProperty =
        BindableProperty.Create(
            nameof(PreviewTime),
            typeof(double?),
            typeof(NativeSeekBar),
            propertyChanged: (b, _, _) => ((NativeSeekBar)b).Invalidate());

    public event EventHandler<bool>? DragChanged;
    public event EventHandler<double>? SeekCommitted;
    public event EventHandler<double>? HoverChanged;
    public event EventHandler? HoverEnded;
    public event EventHandler<double>? PreviewMoved;

    private bool _dragging;
    private bool _hovering;
    private double? _dragTime;
    private readonly SeekBarDrawable _drawable;

    public NativeSeekBar()
    {
        HeightRequest = 28;
        _drawable = new SeekBarDrawable(this);
        Drawable = _drawable;
        StartInteraction += OnStartInteraction;
        DragInteraction += OnDragInteraction;
        EndInteraction += OnEndInteraction;

        if (!NativePointerInput.SupportsHoverRecognizers)
            return;

        var pointer = new PointerGestureRecognizer();
        pointer.PointerMoved += OnPointerMoved;
        pointer.PointerExited += OnPointerExited;
        GestureRecognizers.Add(pointer);
    }

    public IPlayerService? Player
    {
        get => (IPlayerService?)GetValue(PlayerProperty);
        set => SetValue(PlayerProperty, value);
    }

    public IReadOnlyList<SeekBarChapterBuilder.Marker> Chapters
    {
        get => (IReadOnlyList<SeekBarChapterBuilder.Marker>)GetValue(ChaptersProperty);
        set => SetValue(ChaptersProperty, value);
    }

    public double? PreviewTime
    {
        get => (double?)GetValue(PreviewTimeProperty);
        set => SetValue(PreviewTimeProperty, value);
    }

    public bool IsDragging => _dragging;

    /// <summary>The cursor is moved by the keyboard or the remote, and waits for a confirmation.</summary>
    public bool IsKeyEditing { get; private set; }

    public double DisplayTime
    {
        get
        {
            if (_dragTime is double drag)
                return drag;
            if (PreviewTime is double preview)
                return preview;
            return Player?.CurrentTime ?? 0;
        }
    }

    public void Refresh() => Invalidate();

    public void BeginEdit()
    {
        if (_dragging)
            return;
        _dragging = true;
        IsKeyEditing = true;
        _dragTime = Player?.CurrentTime ?? 0;
        DragChanged?.Invoke(this, true);
        Refresh();
    }

    public void ScrubBy(double deltaSeconds)
    {
        if (!_dragging)
            BeginEdit();

        var duration = Math.Max(Player?.Duration ?? 0, 0.001);
        var next = Math.Clamp((_dragTime ?? Player?.CurrentTime ?? 0) + deltaSeconds, 0, duration);
        _dragTime = next;
        Refresh();
        PreviewMoved?.Invoke(this, next);
    }

    public void HoverAt(double x)
    {
        if (_dragging || Player is null || Player.Duration <= 0)
            return;

        _hovering = true;
        var time = TimeFromX((float)x);
        PreviewTime = time;
        Refresh();
        HoverChanged?.Invoke(this, time);
        PreviewMoved?.Invoke(this, time);
    }

    public void EndHover()
    {
        if (_dragging)
            return;

        _hovering = false;
        PreviewTime = null;
        Refresh();
        HoverEnded?.Invoke(this, EventArgs.Empty);
    }

    public void CommitEdit()
    {
        if (!_dragging)
            return;

        var time = _dragTime ?? Player?.CurrentTime ?? 0;
        _dragging = false;
        IsKeyEditing = false;
        _dragTime = null;
        Player?.Seek(time);
        SeekCommitted?.Invoke(this, time);
        DragChanged?.Invoke(this, false);
        Refresh();
    }

    public void CancelEdit()
    {
        if (!_dragging)
            return;

        _dragging = false;
        IsKeyEditing = false;
        _dragTime = null;
        DragChanged?.Invoke(this, false);
        Refresh();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragging || Player is null || Player.Duration <= 0)
            return;

        var point = e.GetPosition(this);
        if (point is null)
            return;

        HoverAt(point.Value.X);
    }

    private void OnPointerExited(object? sender, PointerEventArgs e) => EndHover();

    private void OnStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0 || Player is null || Player.Duration <= 0)
            return;

        _dragging = true;
        IsKeyEditing = false;
        _dragTime = TimeFromX(e.Touches[0].X);
        DragChanged?.Invoke(this, true);
        Refresh();
        PreviewMoved?.Invoke(this, _dragTime.Value);
    }

    private void OnDragInteraction(object? sender, TouchEventArgs e)
    {
        if (!_dragging || e.Touches.Length == 0)
            return;

        _dragTime = TimeFromX(e.Touches[0].X);
        Refresh();
        PreviewMoved?.Invoke(this, _dragTime.Value);
    }

    private void OnEndInteraction(object? sender, TouchEventArgs e)
    {
        if (!_dragging)
            return;

        CommitEdit();
    }

    private double TimeFromX(float x)
    {
        var duration = Math.Max(Player?.Duration ?? 0, 0.001);
        var ratio = Math.Clamp(x / Math.Max(Width, 1), 0, 1);
        return ratio * duration;
    }

    private sealed class SeekBarDrawable(NativeSeekBar owner) : IDrawable
    {
        private const float ChapterGapPx = 3f;
        private const float TrackHeight = 6f;
        private const float TrackHeightFocused = 8f;

        // Half of the handle and the air next to it, like the bar of the web player.
        private const float HandleRoom = 4f;

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var player = owner.Player;
            var duration = player?.Duration ?? 0;
            if (duration <= 0 || dirtyRect.Width <= 0)
                return;

            var trackY = dirtyRect.Height / 2f;
            var trackHeight = owner._dragging || owner._hovering ? TrackHeightFocused : TrackHeight;
            var currentTime = owner.DisplayTime;
            var bufferedTime = player?.BufferedTime ?? 0;
            var chapters = owner.Chapters;

            // The line of the web seek bar: under the pointer or while the position is being changed.
            // The bar opens around it, and is whole the rest of the time.
            var handleX = dirtyRect.Width * (float)Math.Clamp(currentTime / duration, 0, 1);
            var showHandle = owner._dragging || owner._hovering || owner.IsKeyEditing;
            var cutAt = showHandle ? handleX : (float?)null;

            if (chapters.Count == 0)
            {
                DrawSolidTrack(canvas, dirtyRect, trackY, trackHeight, duration, currentTime, bufferedTime, cutAt);
            }
            else
            {
                DrawChapterTubes(
                    canvas, dirtyRect, trackY, trackHeight, duration, currentTime, bufferedTime, chapters, cutAt);
            }

            // Where playback still is, and where Back returns.
            if (owner.IsKeyEditing)
            {
                var origin = Math.Clamp((player?.CurrentTime ?? 0) / duration, 0, 1);
                canvas.FillColor = Color.FromArgb("#B3FFFFFF");
                canvas.FillRoundedRectangle(
                    new RectF(dirtyRect.Width * (float)origin - 1, trackY - 7, 2, 14),
                    1);
            }

            if (!showHandle)
                return;

            canvas.FillColor = Colors.White;
            canvas.FillRoundedRectangle(
                new RectF(handleX - 2, trackY - 10, 4, 20),
                2);
        }

        private static void DrawSolidTrack(
            ICanvas canvas,
            RectF dirtyRect,
            float trackY,
            float trackHeight,
            double duration,
            double currentTime,
            double bufferedTime,
            float? cutAt)
        {
            canvas.FillColor = Color.FromArgb("#4DFFFFFF");
            FillBar(canvas, new RectF(0, trackY - trackHeight / 2f, dirtyRect.Width, trackHeight), cutAt);

            var buffered = Math.Clamp(bufferedTime / duration, 0, 1);
            canvas.FillColor = Color.FromArgb("#33FFFFFF");
            FillBar(canvas, new RectF(0, trackY - trackHeight / 2f, dirtyRect.Width * (float)buffered, trackHeight), cutAt);

            var current = Math.Clamp(currentTime / duration, 0, 1);
            canvas.FillColor = ProgressColor;
            FillBar(canvas, new RectF(0, trackY - trackHeight / 2f, dirtyRect.Width * (float)current, trackHeight), cutAt);
        }

        // A bar, in two parts with rounded ends when the handle stands in it.
        private static void FillBar(ICanvas canvas, RectF bar, float? cutAt)
        {
            if (cutAt is not { } x || x + HandleRoom <= bar.Left || x - HandleRoom >= bar.Right)
            {
                FillPart(canvas, bar, bar.Left, bar.Right);
                return;
            }

            FillPart(canvas, bar, bar.Left, x - HandleRoom);
            FillPart(canvas, bar, x + HandleRoom, bar.Right);
        }

        private static void FillPart(ICanvas canvas, RectF bar, float left, float right)
        {
            if (right > left)
                canvas.FillRoundedRectangle(new RectF(left, bar.Y, right - left, bar.Height), 4);
        }

        private static void DrawChapterTubes(
            ICanvas canvas,
            RectF dirtyRect,
            float trackY,
            float trackHeight,
            double duration,
            double currentTime,
            double bufferedTime,
            IReadOnlyList<SeekBarChapterBuilder.Marker> chapters,
            float? cutAt)
        {
            var segments = new List<(double Start, double End)>(chapters.Count);
            for (var i = 0; i < chapters.Count; i++)
            {
                var start = chapters[i].StartSeconds;
                var end = i + 1 < chapters.Count ? chapters[i + 1].StartSeconds : duration;
                if (end <= start)
                    continue;
                segments.Add((start, end));
            }

            if (segments.Count == 0)
            {
                DrawSolidTrack(canvas, dirtyRect, trackY, trackHeight, duration, currentTime, bufferedTime, cutAt);
                return;
            }

            var gapsTotal = Math.Max(0, segments.Count - 1) * ChapterGapPx;
            var usableWidth = Math.Max(0, dirtyRect.Width - gapsTotal);

            for (var i = 0; i < segments.Count; i++)
            {
                var (start, end) = segments[i];
                var startFrac = start / duration;
                var durFrac = (end - start) / duration;
                var left = (float)(startFrac * usableWidth) + i * ChapterGapPx;
                var width = Math.Max(2f, (float)(durFrac * usableWidth));
                var tube = new RectF(left, trackY - trackHeight / 2f, width, trackHeight);

                canvas.FillColor = Color.FromArgb("#4DFFFFFF");
                FillBar(canvas, tube, cutAt);

                // Buffered relative to this segment.
                var bufferedInSeg = Math.Clamp((bufferedTime - start) / (end - start), 0, 1);
                if (bufferedInSeg > 0)
                {
                    canvas.FillColor = Color.FromArgb("#33FFFFFF");
                    FillBar(canvas, new RectF(left, tube.Y, width * (float)bufferedInSeg, trackHeight), cutAt);
                }

                var progressInSeg = Math.Clamp((currentTime - start) / (end - start), 0, 1);
                if (progressInSeg > 0)
                {
                    canvas.FillColor = ProgressColor;
                    FillBar(canvas, new RectF(left, tube.Y, width * (float)progressInSeg, trackHeight), cutAt);
                }
            }
        }
    }
}

public static class NativeTimeFormatting
{
    public static string Format(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            seconds = 0;

        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1
            ? ts.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : ts.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}
