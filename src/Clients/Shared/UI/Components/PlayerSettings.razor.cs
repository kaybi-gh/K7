using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The settings of the music player or of the video player, laid out like the ones of the media
/// pages: a preview that stays in view and choices picked by their picture. Holds nothing: the
/// panel that hosts it owns the settings and saves them.
/// </summary>
public partial class PlayerSettings
{
    // What a picked color starts from: the theme already has its own choice.
    private const string FirstColor = "#ffffff";

    /// <summary>The video player instead of the music player.</summary>
    [Parameter] public bool Video { get; set; }

    [Parameter, EditorRequired] public AppearanceSettingsDto Settings { get; set; } = new();

    /// <summary>The type of device being set up. Unknown stands for all of them.</summary>
    [Parameter] public DeviceType Scope { get; set; }

    [Parameter] public EventCallback<DeviceType> ScopeChanged { get; set; }

    /// <summary>The player has settings of its own here.</summary>
    [Parameter] public bool Customized { get; set; }

    /// <summary>The look on screen is not the one this device keeps.</summary>
    [Parameter] public bool PreviewOnly { get; set; }

    [Parameter] public EventCallback<Action<AppearanceSettingsDto>> OnChange { get; set; }

    [Parameter] public EventCallback OnReset { get; set; }

    private string Note => L[(Scope, Customized) switch
    {
        (DeviceType.Unknown, true) => "PlayerNote_Own",
        (DeviceType.Unknown, false) => "MediaPageNote_Default",
        (_, true) => "MediaPageNote_OwnDevice",
        _ => "MediaPageNote_Follows"
    }];

    private IReadOnlyList<PictureChoiceOption<AudioPlayerBackground>> AudioBackgroundOptions =>
    [
        Option(AudioPlayerBackground.Blur, "AudioBackground_Blur"),
        Option(AudioPlayerBackground.Gradient, "AudioBackground_Gradient"),
        Option(AudioPlayerBackground.Plain, "AudioBackground_Plain")
    ];

    private IReadOnlyList<PictureChoiceOption<AudioLayoutChoice>> AudioLayoutOptions =>
    [
        Option(AudioLayoutChoice.Side, "AudioLayout_Side"),
        Option(AudioLayoutChoice.CenteredBelow, "AudioLayout_CenteredBelow"),
        Option(AudioLayoutChoice.CenteredAbove, "AudioLayout_CenteredAbove")
    ];

    private IReadOnlyList<PictureChoiceOption<AudioTitlePosition>> AudioTitleOptions =>
    [
        Option(AudioTitlePosition.Below, "AudioTitle_Below"),
        Option(AudioTitlePosition.Above, "AudioTitle_Above")
    ];

    private IReadOnlyList<PictureChoiceOption<AudioCoverChoice>> AudioCoverOptions =>
    [
        Option(AudioCoverChoice.Square, "AudioArtwork_Square"),
        Option(AudioCoverChoice.Round, "AudioArtwork_Round"),
        Option(AudioCoverChoice.Ring, "AudioArtwork_Ring")
    ];

    // Drawn around the cover when that is where the progress goes.
    private IReadOnlyList<PictureChoiceOption<AudioProgressChoice>> AudioProgressOptions =>
    [
        Option(AudioProgressChoice.WaveLines, "AudioProgress_WaveLines"),
        Option(AudioProgressChoice.WaveSolid, "AudioProgress_WaveSolid"),
        Option(AudioProgressChoice.Bar, "AudioProgress_Bar")
    ];

    private IReadOnlyList<PictureChoiceOption<PlayerAccent>> AudioAccentOptions =>
    [
        Option(PlayerAccent.Auto, "AudioAccent_Auto"),
        Option(PlayerAccent.Theme, "Accent_Theme"),
        Option(PlayerAccent.Custom, "Accent_Custom")
    ];

    private IReadOnlyList<PictureChoiceOption<MiniPlayerPlacement>> MiniPlayerOptions =>
    [
        Option(MiniPlayerPlacement.Auto, "MiniPlayer_Bar"),
        Option(MiniPlayerPlacement.Bottom, "MiniPlayer_Bottom")
    ];

    private IReadOnlyList<PictureChoiceOption<VideoControlsLayout>> VideoControlsOptions =>
    [
        Option(VideoControlsLayout.Inline, "VideoControls_Inline"),
        Option(VideoControlsLayout.Stacked, "VideoControls_Stacked")
    ];

    private IReadOnlyList<PictureChoiceOption<PlayerAccent>> VideoAccentOptions =>
    [
        Option(PlayerAccent.Auto, "VideoAccent_Auto"),
        Option(PlayerAccent.Theme, "Accent_Theme"),
        Option(PlayerAccent.Custom, "Accent_Custom")
    ];

    private PictureChoiceOption<TValue> Option<TValue>(TValue value, string label) where TValue : struct, Enum =>
        new(value, L[label], builder =>
        {
            builder.OpenComponent<SkinSketch>(0);
            builder.AddComponentParameter(1, nameof(SkinSketch.Choice), (Enum)value);
            builder.AddComponentParameter(2, nameof(SkinSketch.Video), Video);
            builder.AddComponentParameter(3, nameof(SkinSketch.Ring), !Video && AudioPlayerChoices.IsRing(Settings));
            builder.AddComponentParameter(4, nameof(SkinSketch.Color), (Video ? Settings.VideoAccentColor : Settings.AudioAccentColor) ?? FirstColor);
            builder.CloseComponent();
        });

    private static string? ColorOf(PlayerAccent accent) => accent is PlayerAccent.Custom ? FirstColor : null;

    private Task ChangeAsync(Action<AppearanceSettingsDto> change) => OnChange.InvokeAsync(change);
}
