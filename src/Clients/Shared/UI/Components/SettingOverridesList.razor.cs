using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The settings an account chose for itself: a table per page of the settings, with the value of
/// the account next to the one of the server. Read only without <see cref="FollowServer"/>, as
/// administrators see it.
/// </summary>
public partial class SettingOverridesList
{
    private string _filter = "";

    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<SettingOverrideDto> Choices { get; set; } = [];

    /// <summary>Raised to give a setting back to the server.</summary>
    [Parameter] public EventCallback<SettingOverrideDto> FollowServer { get; set; }

    /// <summary>Opens the page of a setting, for a host that has to close first. Without it, names are plain links.</summary>
    [Parameter] public EventCallback<string> OnOpen { get; set; }

    [Parameter] public bool Disabled { get; set; }

    private bool ReadOnly => !FollowServer.HasDelegate;

    /// <summary>The settings pages, in the order of the menu, then their sub-pages.</summary>
    private List<Category> Categories
    {
        get
        {
            var pages = SettingsCatalog.Pages.ToList();
            return Choices
                .Where(InheritedSettingTexts.IsListed)
                .Select(choice => (Choice: choice, Page: InheritedSettingTexts.Page(choice)))
                .OrderBy(item => pages.IndexOf(item.Page))
                .GroupBy(item => item.Page.Parent!)
                .Select(category => new Category(
                    category.Key.Id,
                    Localize(category.Key),
                    IconOf(category.Key),
                    [.. category.GroupBy(item => (item.Page.Title, Whole: item.Choice.IsWhole ? item.Choice : null), item => item.Choice)
                        .Select(group => new Group(Localize(group.Key.Title), [.. group], group.Key.Whole))]))
                .ToList();
        }
    }

    private static string IconOf(SettingsCatalogText category) => category.Source.Name switch
    {
        nameof(InterfaceSettingsSplit) => Phosphor.Layout,
        nameof(NavigationSettingsSplit) => Phosphor.NavigationArrow,
        nameof(Pages.SettingsAudioPlayerPage) => Phosphor.MusicNotes,
        _ => Phosphor.Play
    };

    private List<ButtonGroupOption<string>> FilterOptions(List<Category> categories) =>
    [
        new("", $"{L["All"]} ({categories.Sum(category => category.Count)})"),
        .. categories.Select(category => new ButtonGroupOption<string>(category.Id, $"{category.Title} ({category.Count})"))
    ];

    private string Localize(SettingsCatalogText text) => Localizers.Create(text.Source)[text.Key];

    private string FollowLabel(SettingOverrideDto choice) =>
        L[choice.LibraryId is null ? "FollowServer" : "FollowGlobal"];

    private sealed record Category(string Id, string Title, string Icon, IReadOnlyList<Group> Groups)
    {
        public int Count => Groups.Sum(group => group.Whole is { } page ? Math.Max(1, page.Details.Count) : group.Choices.Count);
    }

    /// <param name="Whole">Set for a page that is given back at once: its rows are its details.</param>
    private sealed record Group(string Title, IReadOnlyList<SettingOverrideDto> Choices, SettingOverrideDto? Whole);
}
