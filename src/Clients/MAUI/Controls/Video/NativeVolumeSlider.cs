using K7.Clients.Shared.Helpers;

namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Vertical volume bar matching <c>K7Slider</c> on the web: filled from the bottom, cut in two at the
/// value, with the line handle only while it is being changed.
/// WinUI <see cref="Slider"/> stays horizontal even when taller than wide.
/// </summary>
public sealed class NativeVolumeSlider : GraphicsView
{
    public event EventHandler<double>? ValueChanged;

    private double _value = 1;
    private bool _dragging;

    public NativeVolumeSlider()
    {
        WidthRequest = 48;
        HeightRequest = 200;
        Drawable = new VolumeDrawable(this);

        if (NativePointerInput.SupportsHoverRecognizers)
        {
            var pointer = new PointerGestureRecognizer();
            pointer.PointerPressed += (_, e) => ApplyFromPointer(e, dragging: true);
            pointer.PointerMoved += (_, e) =>
            {
                if (_dragging)
                    ApplyFromPointer(e, dragging: true);
            };
            pointer.PointerReleased += (_, _) => EndDrag();
            pointer.PointerExited += (_, _) => EndDrag();
            GestureRecognizers.Add(pointer);
        }

        StartInteraction += (_, e) =>
        {
            if (e.Touches.Length == 0)
                return;
            ApplyFromY(e.Touches[0].Y, dragging: true);
        };
        DragInteraction += (_, e) =>
        {
            if (!_dragging || e.Touches.Length == 0)
                return;
            ApplyFromY(e.Touches[0].Y, dragging: true);
        };
        EndInteraction += (_, _) => EndDrag();
    }

    public bool IsDragging => _dragging;

    /// <summary>The bar keeps its place, without its color.</summary>
    public bool IsMuted
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            Invalidate();
        }
    }

    public double Value
    {
        get => _value;
        set
        {
            var next = Math.Clamp(value, 0, 1);
            if (Math.Abs(_value - next) < 0.001)
                return;

            _value = next;
            Invalidate();
        }
    }

    private void ApplyFromPointer(PointerEventArgs e, bool dragging)
    {
        var point = e.GetPosition(this);
        if (point is null)
            return;

        ApplyFromY(point.Value.Y, dragging);
    }

    private void ApplyFromY(double y, bool dragging)
    {
        if (_dragging != dragging)
        {
            _dragging = dragging;
            Invalidate();
        }

        var travel = Math.Max(Height - 2 * VolumeDrawable.Margin, 1);
        var next = Math.Clamp(1 - ((y - VolumeDrawable.Margin) / travel), 0, 1);
        if (Math.Abs(_value - next) < 0.001)
            return;

        _value = next;
        Invalidate();
        ValueChanged?.Invoke(this, _value);
    }

    private void EndDrag()
    {
        if (!_dragging)
            return;

        _dragging = false;
        Invalidate();
    }

    private sealed class VolumeDrawable(NativeVolumeSlider owner) : IDrawable
    {
        /// <summary>Room above and under the bar, for the handle.</summary>
        public const float Margin = 8f;

        // Sizes of K7Slider.
        private const float Thickness = 14f;
        private const float HandleThickness = 4f;
        private const float HandleOverflow = 6f;
        private const float RestGap = 1f;
        private const float HandleGap = 4f;

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var left = (dirtyRect.Width - Thickness) / 2f;
            var top = Margin;
            var bottom = dirtyRect.Height - Margin;
            if (bottom <= top)
                return;

            var value = (float)owner._value;
            var at = bottom - (bottom - top) * value;
            var gap = owner._dragging ? HandleGap : RestGap;

            // On an end, at rest: one whole bar.
            var restEnd = value <= 0 && !owner._dragging ? bottom : at - gap;
            var fillStart = value >= 1 && !owner._dragging ? top : at + gap;

            if (restEnd > top && (value < 1 || owner._dragging))
            {
                canvas.FillColor = Color.FromArgb("#29FFFFFF");
                FillPart(canvas, left, top, restEnd, roundTop: true, roundBottom: restEnd >= bottom);
            }

            if (fillStart < bottom && (value > 0 || owner._dragging))
            {
                canvas.FillColor = owner.IsMuted ? Color.FromArgb("#61FFFFFF") : NativeSeekBar.ProgressColor;
                FillPart(canvas, left, fillStart, bottom, roundTop: fillStart <= top, roundBottom: true);
            }

            if (!owner._dragging)
                return;

            canvas.FillColor = Colors.White;
            canvas.FillRoundedRectangle(
                new RectF(left - HandleOverflow, at - HandleThickness / 2f, Thickness + 2 * HandleOverflow, HandleThickness),
                HandleThickness / 2f);
        }

        // Round ends outside, softer ones at the cut.
        private static void FillPart(ICanvas canvas, float left, float top, float bottom, bool roundTop, bool roundBottom)
        {
            var limit = (bottom - top) / 2f;
            var topRadius = Math.Min(roundTop ? Thickness / 2f : 4f, limit);
            var bottomRadius = Math.Min(roundBottom ? Thickness / 2f : 4f, limit);
            canvas.FillRoundedRectangle(left, top, Thickness, bottom - top, topRadius, topRadius, bottomRadius, bottomRadius);
        }
    }
}
