using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The settings an account chose for itself, each with its value and the one of the server.
/// Read only without <see cref="FollowServer"/>, as administrators see it.
/// </summary>
public partial class SettingOverridesList
{
    private static readonly string[] _videoSections =
    [
        InheritedSettingsSectionNames.VideoPlayer,
        InheritedSettingsSectionNames.VideoPlaybackPolicy
    ];

    private static readonly string[] _audioSections =
    [
        InheritedSettingsSectionNames.AudioPlayer,
        InheritedSettingsSectionNames.AudioPlaybackPolicy
    ];

    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<SettingOverrideDto> Choices { get; set; } = [];

    /// <summary>Raised to give a setting back to the server.</summary>
    [Parameter] public EventCallback<SettingOverrideDto> FollowServer { get; set; }

    [Parameter] public bool Disabled { get; set; }

    private IEnumerable<(string TitleKey, List<SettingOverrideDto> Choices)> Groups =>
        new[]
        {
            ("Video", Of(_videoSections)),
            ("Tracks", Of([InheritedSettingsSectionNames.TrackSelection])),
            ("Audio", Of(_audioSections))
        }.Where(group => group.Item2.Count > 0);

    private List<SettingOverrideDto> Of(string[] sections) =>
        Choices.Where(choice => sections.Contains(choice.Section) && InheritedSettingTexts.IsListed(choice)).ToList();

    private string ValuesText(InheritedSettingTexts texts, SettingOverrideDto choice)
    {
        if (choice.SameAsInherited)
            return string.Format(L[choice.LibraryId is null ? "SameAsServer" : "SameAsGlobal"], texts.Value(choice));

        return string.Format(
            L[choice.LibraryId is null ? "Values" : "ValuesGlobal"],
            texts.Value(choice),
            texts.Inherited(choice));
    }

    private string FollowLabel(SettingOverrideDto choice) =>
        L[choice.LibraryId is null ? "FollowServer" : "FollowGlobal"];
}
