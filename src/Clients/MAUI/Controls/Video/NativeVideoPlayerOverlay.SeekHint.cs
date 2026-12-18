using K7.Clients.Shared.Helpers;
using Microsoft.Maui.Controls.Shapes;
using DeviceType = K7.Server.Domain.Enums.DeviceType;

namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Line above the seek bar that says what the keys do there: how to navigate while the bar has
/// the focus, then how to confirm or cancel while the cursor moves. Never shown for a pointer.
/// </summary>
public sealed partial class NativeVideoPlayerOverlay
{
    private const double SeekHintGap = 12;

    private readonly Border _seekHint = new();
    private readonly Label _seekHintSelectKey = CreateSeekHintLabel();
    private readonly Label _seekHintSelectText = CreateSeekHintLabel();
    private readonly Label _seekHintCancelKey = CreateSeekHintLabel();
    private HorizontalStackLayout _seekHintArrows = null!;
    private HorizontalStackLayout _seekHintSelect = null!;
    private HorizontalStackLayout _seekHintCancel = null!;
    private bool _seekBarHighlighted;

    private void BuildSeekHint()
    {
        var left = CreateSeekHintLabel();
        left.Text = "\u2190";
        var right = CreateSeekHintLabel();
        right.Text = "\u2192";
        var navigate = CreateSeekHintLabel();
        navigate.Text = NativeStrings.SeekHintNavigate;
        var cancel = CreateSeekHintLabel();
        cancel.Text = NativeStrings.SeekHintCancel;

        _seekHintArrows = CreateSeekHintItem(
            new HorizontalStackLayout { Spacing = 4, Children = { CreateKeyCap(left), CreateKeyCap(right) } },
            navigate);
        _seekHintSelect = CreateSeekHintItem(CreateKeyCap(_seekHintSelectKey), _seekHintSelectText);
        _seekHintCancel = CreateSeekHintItem(CreateKeyCap(_seekHintCancelKey), cancel);

        _seekHint.Content = new HorizontalStackLayout
        {
            Spacing = 24,
            Children = { _seekHintArrows, _seekHintSelect, _seekHintCancel }
        };
        _seekHint.BackgroundColor = Color.FromArgb("#B3000000");
        _seekHint.Stroke = Colors.Transparent;
        _seekHint.StrokeShape = new RoundRectangle { CornerRadius = 12 };
        _seekHint.Padding = new Thickness(16, 8);
        _seekHint.HorizontalOptions = LayoutOptions.Start;
        _seekHint.VerticalOptions = LayoutOptions.Start;
        _seekHint.InputTransparent = true;
        _seekHint.IsVisible = false;
        _seekHint.SizeChanged += (_, _) => PositionSeekHint();
        _bottomBar.SizeChanged += (_, _) => PositionSeekHint();
        Children.Add(_seekHint);
    }

    private static Label CreateSeekHintLabel() => new()
    {
        TextColor = Colors.White,
        FontSize = 14,
        VerticalOptions = LayoutOptions.Center
    };

    private static HorizontalStackLayout CreateSeekHintItem(View keys, Label text) => new()
    {
        Spacing = 8,
        Children = { keys, text }
    };

    private static Border CreateKeyCap(Label label)
    {
        label.FontAttributes = FontAttributes.Bold;
        return new Border
        {
            Content = label,
            BackgroundColor = Color.FromArgb("#33FFFFFF"),
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 4 },
            Padding = new Thickness(8, 3),
            VerticalOptions = LayoutOptions.Center
        };
    }

    private void UpdateSeekHint()
    {
        var pointerDrag = _seekBar.IsDragging && !_seekBar.IsKeyEditing;
        var hint = !_seekBarHighlighted || pointerDrag || IsPhoneOrTablet() || !IsChromeVisible
            ? SeekBarKeyHint.None
            : SeekBarKeyPolicy.GetHint(_seekBar.IsKeyEditing, _tvFocusOnSeekBar, _seekBarOnOwnLine);

        if (hint == SeekBarKeyHint.None)
        {
            _seekHint.IsVisible = false;
            return;
        }

        var tv = _deviceType == DeviceType.TV;
        var confirm = hint == SeekBarKeyHint.ConfirmOrCancel;
        _seekHintSelectKey.Text = tv ? "OK" : NativeStrings.KeyEnter;
        _seekHintSelectText.Text = confirm ? NativeStrings.SeekHintPlayHere : NativeStrings.SeekHintNavigate;
        _seekHintCancelKey.Text = tv ? NativeStrings.KeyBack : NativeStrings.KeyEscape;

        _seekHintArrows.IsVisible = hint != SeekBarKeyHint.PressSelectToNavigate;
        _seekHintSelect.IsVisible = hint != SeekBarKeyHint.UseArrowsToNavigate;
        _seekHintCancel.IsVisible = confirm;

        _seekHint.IsVisible = true;
        PositionSeekHint();
    }

    private void PositionSeekHint()
    {
        if (!_seekHint.IsVisible)
            return;

        // At the end of the bar the preview rarely gets there. Alone on its line, the bar has the
        // buttons at both ends above it: stay between them.
        var barX = GetAbsoluteX(_seekBar);
        var free = _seekBar.Width - _seekHint.Width;
        _seekHint.TranslationX = Math.Max(0, barX + (_seekBarOnOwnLine ? free / 2 : free));
        _seekHint.TranslationY = Math.Max(0, GetAbsoluteY(_seekBar) - SeekHintHeight - SeekHintGap);
        if (_seekPreview.IsVisible)
            PositionSeekPreview(_seekBar.DisplayTime);
    }

    private double SeekHintHeight => _seekHint.Height > 1 ? _seekHint.Height : 40;
}
