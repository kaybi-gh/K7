using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using Microsoft.Maui.Controls.Shapes;

namespace K7.Clients.MAUI.Controls.Video;

public enum NativeSettingsPage
{
    Root,
    Audio,
    Subtitles,
    Quality,
    Speed,
    Aspect
}

/// <summary>
/// Two-level playback settings panel (audio / subs / quality / speed / aspect).
/// Visual + TV focus parity with Blazor <c>PlaybackSettingsMenu</c>.
/// </summary>
public sealed class NativePlaybackSettingsPanel : Border
{
    private const double MinPanelWidth = 200;
    private const double MaxPanelWidth = 672;

    private readonly IPlayerService _player;
    private readonly VerticalStackLayout _list = new() { Spacing = 0 };
    private readonly ScrollView _scroll;
    private readonly Grid _root = new();
    private readonly Label _titleLabel = new();
    private readonly Button _headerActionButton = new();
    private readonly List<Row> _rows = [];
    private NativeSettingsPage _page = NativeSettingsPage.Root;
    private NativeSettingsPage? _builtPage;
    private int _focusedIndex = -1;
    private double _availableWidth;

    public event EventHandler? Closed;
    public event EventHandler? OpenedChanged;
    public event EventHandler<bool>? StatsToggled;

    public bool IsOpen { get; private set; }
    public bool ShowStatsToggle { get; set; }
    public bool StatsEnabled { get; set; }

    public NativePlaybackSettingsPanel(IPlayerService player)
    {
        _player = player;
        IsVisible = false;
        BackgroundColor = Color.FromArgb("#F2121212");
        Stroke = Color.FromArgb("#33FFFFFF");
        StrokeThickness = 1;
        StrokeShape = new RoundRectangle { CornerRadius = 10 };
        Padding = 0;
        MinimumWidthRequest = MinPanelWidth;
        MaximumWidthRequest = MaxPanelWidth;
        WidthRequest = MinPanelWidth;
        // Height hugs content; MaximumHeightRequest is set by the overlay to
        // (screen - bottom chrome) so long lists scroll instead of growing forever.

        _titleLabel.TextColor = Colors.White;
        _titleLabel.FontSize = 14;
        _titleLabel.FontAttributes = FontAttributes.Bold;
        _titleLabel.VerticalOptions = LayoutOptions.Center;
        _titleLabel.LineBreakMode = LineBreakMode.TailTruncation;
        _titleLabel.HorizontalOptions = LayoutOptions.Fill;

        StyleHeaderButton(_headerActionButton);
        NativeOverlayHover.Attach(_headerActionButton, hovered =>
            _headerActionButton.BackgroundColor = hovered
                ? NativeOverlayHover.Highlight
                : Colors.Transparent);
        _headerActionButton.Clicked += (_, _) =>
        {
            if (_page == NativeSettingsPage.Root)
                Close();
            else
            {
                _page = NativeSettingsPage.Root;
                Rebuild();
            }
        };

        var header = new Grid
        {
            Padding = new Thickness(8, 8, 8, 8),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 8,
            MinimumHeightRequest = 44
        };
        Grid.SetColumn(_headerActionButton, 0);
        Grid.SetColumn(_titleLabel, 1);
        header.Children.Add(_headerActionButton);
        header.Children.Add(_titleLabel);

        var headerRule = new BoxView
        {
            Color = Color.FromArgb("#33FFFFFF"),
            HeightRequest = 1
        };

        var headerStack = new VerticalStackLayout
        {
            Spacing = 0,
            Children = { header, headerRule }
        };

        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        _list.Padding = new Thickness(4, 4, 4, 8);
        _scroll = new ScrollView
        {
            Content = _list,
            Orientation = ScrollOrientation.Vertical,
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalScrollBarVisibility = ScrollBarVisibility.Default
        };
        Grid.SetRow(headerStack, 0);
        Grid.SetRow(_scroll, 1);
        _root.Children.Add(headerStack);
        _root.Children.Add(_scroll);

        Content = _root;
        DisableAndroidPlatformFocus(this);
        DisableAndroidPlatformFocus(_headerActionButton);
        DisableAndroidPlatformFocus(_scroll);
    }

    /// <summary>
    /// Caps the panel to the space above the bottom transport bar. Content shorter than
    /// <paramref name="availableHeight"/> keeps its natural height; longer content scrolls.
    /// </summary>
    public void SetAvailableHeight(double availableHeight)
    {
        if (availableHeight <= 0)
            return;

        MaximumHeightRequest = availableHeight;
        // Clear any forced height so short menus do not leave empty space.
        HeightRequest = -1;
    }

    /// <summary>
    /// Caps the panel to the free width above the transport bar. The panel then
    /// grows to the longest label instead of staying on a fixed 280px column.
    /// </summary>
    public void SetAvailableWidth(double availableWidth)
    {
        if (availableWidth <= 0)
            return;

        _availableWidth = availableWidth;
        MaximumWidthRequest = Math.Max(MinPanelWidth, Math.Min(availableWidth, MaxPanelWidth));
        ApplyContentWidth();
    }

    private void ApplyContentWidth()
    {
        var longest = _titleLabel.Text?.Length ?? 0;
        foreach (var row in _rows)
        {
            if (row.Label.Length > longest)
                longest = row.Label.Length;
        }

        // Open Sans at 15px is about 8px per Latin character. Accented titles need slack.
        var textWidth = longest * 9.0;
        var chrome = 8 + 24 + 22 + 8 + 20 + 8 + 24;
        var desired = textWidth + chrome;
        var cap = _availableWidth > 0
            ? Math.Min(_availableWidth, MaxPanelWidth)
            : MaxPanelWidth;
        cap = Math.Max(MinPanelWidth, cap);
        WidthRequest = Math.Clamp(desired, MinPanelWidth, cap);
    }

    public void Open()
    {
        _page = NativeSettingsPage.Root;
        IsOpen = true;
        IsVisible = true;
        // Prefer the pre-warmed root list from SetActive; only rebuild when empty or stale.
        if (_rows.Count == 0 || _builtPage != NativeSettingsPage.Root)
            Rebuild();
        else
        {
            UpdateHeader();
            SetFocusedIndex(0);
        }

        OpenedChanged?.Invoke(this, EventArgs.Empty);
        var focusLabel = _focusedIndex >= 0 && _focusedIndex < _rows.Count
            ? _rows[_focusedIndex].Label
            : "";
        NativeVideoDebug.Warn(
            "Settings.Open page=" + _page
            + " rows=" + _rows.Count
            + " focusIdx=" + _focusedIndex
            + " focusLabel=" + focusLabel
            + " statsToggle=" + ShowStatsToggle
            + " statsOn=" + StatsEnabled
            + " w=" + Width.ToString("0")
            + " h=" + Height.ToString("0"));
    }

    /// <summary>
    /// Lays the panel's native view out once, off-screen and fully transparent, without
    /// entering the interactive open state. On Amlogic this one-time native measure/arrange
    /// clears the periodic HEVC frame drops that otherwise appear once chrome hides (the same
    /// effect a real settings open produces). Pair with <see cref="EndPrewarmNativeLayout"/>.
    /// </summary>
    public void PrewarmNativeLayout()
    {
        if (_rows.Count == 0 || _builtPage != NativeSettingsPage.Root)
        {
            _page = NativeSettingsPage.Root;
            Rebuild();
        }

        Opacity = 0;
        InputTransparent = true;
        IsVisible = true;
    }

    public void EndPrewarmNativeLayout()
    {
        IsVisible = false;
        Opacity = 1;
        InputTransparent = false;
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        IsVisible = false;
        NativeVideoDebug.Warn("Settings.Close");
        Closed?.Invoke(this, EventArgs.Empty);
        OpenedChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool TryHandleBack()
    {
        if (!IsOpen)
            return false;

        if (_page != NativeSettingsPage.Root)
        {
            _page = NativeSettingsPage.Root;
            Rebuild();
            return true;
        }

        Close();
        return true;
    }

    public bool MoveFocus(int direction)
    {
        if (!IsOpen || _rows.Count == 0)
            return false;

        var next = NativeSettingsFocusNavigator.MoveFocus(_focusedIndex, _rows.Count, direction);
        SetFocusedIndex(next);
        return true;
    }

    public bool ActivateFocused()
    {
        if (!IsOpen || _focusedIndex < 0 || _focusedIndex >= _rows.Count)
            return false;

        _rows[_focusedIndex].Activate();
        return true;
    }

    public void Rebuild()
    {
        _list.Children.Clear();
        _rows.Clear();
        _focusedIndex = -1;
        UpdateHeader();
        switch (_page)
        {
            case NativeSettingsPage.Root:
                BuildRoot();
                break;
            case NativeSettingsPage.Audio:
                BuildAudio();
                break;
            case NativeSettingsPage.Subtitles:
                BuildSubtitles();
                break;
            case NativeSettingsPage.Quality:
                BuildQuality();
                break;
            case NativeSettingsPage.Speed:
                BuildSpeed();
                break;
            case NativeSettingsPage.Aspect:
                BuildAspect();
                break;
        }

        _builtPage = _page;
        ApplyContentWidth();
        SetFocusedIndex(_rows.Count > 0 ? 0 : -1);
    }

    private void UpdateHeader()
    {
        if (_page == NativeSettingsPage.Root)
        {
            _titleLabel.Text = NativeStrings.PlaybackSettings;
            _headerActionButton.Text = NativePlayerGlyphs.Close;
            _headerActionButton.IsVisible = true;
        }
        else
        {
            _titleLabel.Text = _page switch
            {
                NativeSettingsPage.Audio => NativeStrings.Audio,
                NativeSettingsPage.Subtitles => NativeStrings.Subtitles,
                NativeSettingsPage.Quality => NativeStrings.Quality,
                NativeSettingsPage.Speed => NativeStrings.Speed,
                NativeSettingsPage.Aspect => NativeStrings.AspectRatio,
                _ => NativeStrings.PlaybackSettings
            };
            _headerActionButton.Text = NativePlayerGlyphs.CaretLeft;
            _headerActionButton.IsVisible = true;
        }
    }

    private void BuildRoot()
    {
        if (_player.AudioTracks.Count > 1)
            AddNavRow(NativePlayerGlyphs.SpeakerHigh, NativeStrings.Audio, () => { _page = NativeSettingsPage.Audio; Rebuild(); });
        if (_player.SubtitleTracks.Count > 0)
            AddNavRow(NativePlayerGlyphs.Subtitles, NativeStrings.Subtitles, () => { _page = NativeSettingsPage.Subtitles; Rebuild(); });
        if (_player.AvailableQualities.Count > 1)
            AddNavRow(NativePlayerGlyphs.SlidersHorizontal, NativeStrings.Quality, () => { _page = NativeSettingsPage.Quality; Rebuild(); });
        AddNavRow(NativePlayerGlyphs.Gauge, NativeStrings.Speed, () => { _page = NativeSettingsPage.Speed; Rebuild(); });
        AddNavRow(NativePlayerGlyphs.FrameCorners, NativeStrings.AspectRatio, () => { _page = NativeSettingsPage.Aspect; Rebuild(); });
        if (ShowStatsToggle)
        {
            AddSelectRow(
                NativeStrings.PlaybackStats,
                StatsEnabled,
                () =>
                {
                    StatsEnabled = !StatsEnabled;
                    StatsToggled?.Invoke(this, StatsEnabled);
                },
                leadingGlyph: NativePlayerGlyphs.ChartLine);
        }
    }

    private void BuildAudio()
    {
        foreach (var track in _player.AudioTracks)
        {
            var selected = ReferenceEquals(track, _player.SelectedAudioTrack)
                || (_player.SelectedAudioTrack is not null && track.Index == _player.SelectedAudioTrack.Index);
            AddSelectRow(
                FormatAudio(track),
                selected,
                () => _ = _player.ChangeAudioTrackAsync(track),
                NativeLanguageFlags.CreateFlagView(track.Language, track.Name));
        }
    }

    private void BuildSubtitles()
    {
        AddSelectRow(NativeStrings.SubtitlesOff, _player.SelectedSubtitleTrack is null, () => _ = _player.ChangeSubtitleTrackAsync(null));
        foreach (var track in _player.SubtitleTracks)
        {
            var selected = _player.SelectedSubtitleTrack is not null && track.Index == _player.SelectedSubtitleTrack.Index;
            AddSelectRow(
                FormatSubtitle(track),
                selected,
                () => _ = _player.ChangeSubtitleTrackAsync(track),
                NativeLanguageFlags.CreateFlagView(track.Language, track.Name));
        }
    }

    private void BuildQuality()
    {
        foreach (var quality in _player.AvailableQualities)
        {
            var selected = _player.SelectedQuality?.Label == quality.Label
                && _player.SelectedQuality?.IsAuto == quality.IsAuto
                && _player.SelectedQuality?.IsOriginal == quality.IsOriginal;
            AddSelectRow(
                quality.IsAuto ? NativeStrings.QualityAuto : quality.Label,
                selected,
                () => _ = _player.ChangeQualityAsync(quality));
        }
    }

    private void BuildSpeed()
    {
        double[] speeds = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0];
        foreach (var speed in speeds)
        {
            var selected = Math.Abs(_player.PlaybackRate - speed) < 0.01;
            var label = Math.Abs(speed - 1.0) < 0.01 ? NativeStrings.Normal : $"{speed:0.##}x";
            AddSelectRow(label, selected, () => _player.SetPlaybackRate(speed));
        }
    }

    private void BuildAspect()
    {
        AddSelectRow(NativeStrings.Fit, _player.AspectRatio == AspectRatioMode.Fit, () => _player.SetAspectRatioMode(AspectRatioMode.Fit));
        AddSelectRow(NativeStrings.Fill, _player.AspectRatio == AspectRatioMode.Fill, () => _player.SetAspectRatioMode(AspectRatioMode.Fill));
        AddSelectRow(NativeStrings.Stretch, _player.AspectRatio == AspectRatioMode.Stretch, () => _player.SetAspectRatioMode(AspectRatioMode.Stretch));
    }

    private void AddNavRow(string glyph, string text, Action action)
    {
        var content = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 10
        };
        var icon = new Label
        {
            Text = glyph,
            FontFamily = NativePlayerGlyphs.FontFamily,
            TextColor = Colors.White,
            FontSize = 16,
            VerticalOptions = LayoutOptions.Center,
            FontAutoScalingEnabled = false
        };
        var label = new Label
        {
            Text = text,
            TextColor = Colors.White,
            FontSize = 15,
            VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            FontAutoScalingEnabled = false
        };
        var chevron = new Label
        {
            Text = NativePlayerGlyphs.CaretRight,
            FontFamily = NativePlayerGlyphs.FontFamily,
            TextColor = Color.FromArgb("#99FFFFFF"),
            FontSize = 14,
            VerticalOptions = LayoutOptions.Center,
            FontAutoScalingEnabled = false
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(label, 1);
        Grid.SetColumn(chevron, 2);
        content.Children.Add(icon);
        content.Children.Add(label);
        content.Children.Add(chevron);
        AddRowView(content, selected: false, action, text);
    }

    private void AddSelectRow(
        string text,
        bool selected,
        Action action,
        View? flag = null,
        string? leadingGlyph = null)
    {
        var content = NativeIconText.CreateContent(
            selected ? NativePlayerGlyphs.CheckCircle : leadingGlyph,
            text,
            leading: flag);
        AddRowView(content, selected, () =>
        {
            action();
            Rebuild();
        }, text);
    }

    private void AddRowView(View content, bool selected, Action action, string label)
    {
        var border = new Border
        {
            Stroke = Colors.Transparent,
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            BackgroundColor = selected ? Color.FromArgb("#33FFFFFF") : Colors.Transparent,
            Padding = new Thickness(12, 11),
            Content = content,
            HorizontalOptions = LayoutOptions.Fill,
            Margin = new Thickness(4, 2)
        };

        var row = new Row(border, action) { Selected = selected, Label = label };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => row.Activate();
        border.GestureRecognizers.Add(tap);
        NativeOverlayHover.Attach(border, hovered =>
        {
            if (!hovered)
                return;

            var index = _rows.FindIndex(r => ReferenceEquals(r.View, border));
            if (index >= 0)
                SetFocusedIndex(index);
        });
        _rows.Add(row);
        _list.Children.Add(border);
        DisableAndroidPlatformFocus(border);
    }

    private void SetFocusedIndex(int index)
    {
        if (index == _focusedIndex)
            return;

        if (_focusedIndex >= 0 && _focusedIndex < _rows.Count)
            ApplyRowVisual(_rows[_focusedIndex], focused: false);

        _focusedIndex = NativeSettingsFocusNavigator.ClampFocus(index, _rows.Count);

        if (_focusedIndex >= 0 && _focusedIndex < _rows.Count)
        {
            ApplyRowVisual(_rows[_focusedIndex], focused: true);
            _ = ScrollFocusedRowIntoViewAsync();
        }
    }

    private async Task ScrollFocusedRowIntoViewAsync()
    {
        if (_focusedIndex < 0 || _focusedIndex >= _rows.Count)
            return;

        var view = _rows[_focusedIndex].View;
        try
        {
            // MakeVisible keeps neighbouring rows on-screen while D-pad walks a long list.
            await _scroll.ScrollToAsync(view, ScrollToPosition.MakeVisible, animated: false);
        }
        catch
        {
            // Layout may not be ready on the first Open frame.
        }
    }

    private static void ApplyRowVisual(Row row, bool focused)
    {
        row.View.StrokeThickness = 2;
        if (focused)
        {
            row.View.BackgroundColor = Color.FromArgb("#66FFFFFF");
            row.View.Stroke = Colors.White;
        }
        else
        {
            row.View.Stroke = Colors.Transparent;
            row.View.BackgroundColor = row.Selected
                ? Color.FromArgb("#33FFFFFF")
                : Colors.Transparent;
        }
    }

    private static void StyleHeaderButton(Button button)
    {
        button.BackgroundColor = Colors.Transparent;
        button.TextColor = Color.FromArgb("#CCFFFFFF");
        button.FontFamily = NativePlayerGlyphs.FontFamily;
        button.FontSize = 18;
        button.WidthRequest = 36;
        button.HeightRequest = 36;
        button.Padding = 0;
        button.BorderWidth = 0;
        button.CornerRadius = 8;
        button.FontAutoScalingEnabled = false;
        NativeOverlayHover.ApplyHandCursor(button);
    }

    private string FormatAudio(AudioFileTrackDto track) =>
        AudioTrackDisplayHelper.FormatLabel(
            track,
            _player.Source.OriginalLanguage,
            NativeStrings.OriginalLanguage);

    private static string FormatSubtitle(SubtitleFileTrackDto track)
    {
        var type = track.IsHearingImpaired
            ? NativeStrings.SubtitleTypeHearingImpaired
            : track.IsForced
                ? NativeStrings.SubtitleTypeForced
                : NativeStrings.SubtitleTypeFull;
        return AudioTrackDisplayHelper.FormatSubtitleLabel(track, type);
    }

    private sealed class Row(Border view, Action activate)
    {
        public Border View { get; } = view;
        public string Label { get; set; } = "";
        public bool Selected { get; set; }
        public void Activate() => activate();
    }

    /// <summary>
    /// Software focus rings only. A focusable header Button stole window focus from
    /// SurfaceView and stopped Amlogic HEVC drops; do not rely on that.
    /// </summary>
    private static void DisableAndroidPlatformFocus(VisualElement element)
    {
#if ANDROID
        void Apply()
        {
            if (element.Handler?.PlatformView is Android.Views.View view)
            {
                view.Focusable = false;
                view.FocusableInTouchMode = false;
            }
        }

        Apply();
        element.HandlerChanged += (_, _) => Apply();
#else
        _ = element;
#endif
    }
}

/// <summary>
/// Flag for a language track. Bundled flag-icons PNGs when the country is in the LibMan set.
/// Other countries use the regional-indicator emoji, which stays on the device.
/// </summary>
public static class NativeLanguageFlags
{
    private static readonly HashSet<string> BundledFlags = new(StringComparer.Ordinal)
    {
        "br", "cn", "cz", "de", "dk", "es", "fi", "fr", "gb", "gr", "hu", "id", "il", "in",
        "it", "jp", "kr", "nl", "no", "pl", "ro", "ru", "sa", "se", "th", "tr", "ua", "vn"
    };

    public static string? GetCountryCode(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
            return null;

        var option = SupportedLanguages.FindByCode(languageCode);
        var countryCode = option?.CountryCode;
        if (string.IsNullOrWhiteSpace(countryCode) || countryCode.Length != 2)
            return null;

        return countryCode.ToLowerInvariant();
    }

    public static View? CreateFlagView(string? languageCode, string? trackTitle = null)
    {
        var resolved = LanguageNormalizer.ResolveTrackLanguage(languageCode, trackTitle);
        var country = GetCountryCode(resolved);
        if (country is null)
            return null;

        if (BundledFlags.Contains(country))
        {
            return new Image
            {
                Source = ImageSource.FromFile(country + ".png"),
                WidthRequest = 22,
                HeightRequest = 16,
                Aspect = Aspect.AspectFit,
                VerticalOptions = LayoutOptions.Center
            };
        }

        return new Label
        {
            Text = ToRegionalIndicator(country),
            FontSize = 16,
            TextColor = Colors.White,
            VerticalOptions = LayoutOptions.Center,
            FontAutoScalingEnabled = false
        };
    }

    private static string ToRegionalIndicator(string country)
    {
        var upper = country.ToUpperInvariant();
        return string.Concat(upper.Select(letter => char.ConvertFromUtf32(letter + 0x1F1A5)));
    }
}
