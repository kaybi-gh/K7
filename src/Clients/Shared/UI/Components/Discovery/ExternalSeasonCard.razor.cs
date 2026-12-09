using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// One season of a series outside the catalog, or of a series the server has only in part:
/// its name, how many episodes it has, its year and where it stands for the server.
/// </summary>
public partial class ExternalSeasonCard
{
    private MediaCardViewModel _model = default!;

    /// <summary>The season and where it stands.</summary>
    [Parameter, EditorRequired] public ExternalSeasonDto Season { get; set; } = default!;

    /// <summary>The card opens the request dialog: set when the account may ask for the season.</summary>
    [Parameter] public bool Clickable { get; set; }

    /// <summary>Raised when a clickable card is chosen.</summary>
    [Parameter] public EventCallback OnClick { get; set; }

    private string StateName => Season.State.ToString().ToLowerInvariant();

    private string StateLabel => L[$"State{Season.State}"];

    private string ChipVariant => Season.State == ExternalSeasonState.Absent ? "outlined" : "filled";

    private string ChipColor => Season.State switch
    {
        ExternalSeasonState.Present => "success",
        ExternalSeasonState.Partial => "primary",
        ExternalSeasonState.Requested => "warning",
        _ => ""
    };

    private string ChipIcon => Season.State switch
    {
        ExternalSeasonState.Present => "check-circle",
        ExternalSeasonState.Partial => "circle-half",
        ExternalSeasonState.Requested => "hourglass",
        _ => "cloud-slash"
    };

    protected override void OnParametersSet()
    {
        _model = new MediaCardViewModel
        {
            Id = $"season-{Season.Number}",
            Title = string.IsNullOrWhiteSpace(Season.Name) ? string.Format(L["SeasonNumber"], Season.Number) : Season.Name,
            PictureUrl = Season.PosterUrl,
            MediaType = MediaType.SerieSeason,
            SeasonNumber = Season.Number,
            AdditionalInformations = Details()
        };
    }

    // Under the name: how many episodes, how many the server has of a season it has in part,
    // and the year.
    private string? Details()
    {
        List<string> parts = [];
        if (Season.State == ExternalSeasonState.Partial && Season.EpisodeCount > 0)
            parts.Add(string.Format(L["EpisodesPartial"], Season.AvailableEpisodeCount, Season.EpisodeCount));
        else if (Season.EpisodeCount > 0)
            parts.Add(string.Format(L["Episodes"], Season.EpisodeCount));

        if (Season.Year is { } year)
            parts.Add(year.ToString());

        return parts.Count > 0 ? string.Join(" - ", parts) : null;
    }
}
