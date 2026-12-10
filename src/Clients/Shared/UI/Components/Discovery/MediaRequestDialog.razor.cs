using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// What the request dialog chose. <paramref name="FollowOnly"/> is set when a series is only
/// followed: no season is asked, only the follows in <paramref name="Options"/> are started.
/// </summary>
public sealed record MediaRequestChoice(MediaRequestOptions Options, bool FollowOnly);

/// <summary>
/// The request of a series or an artist. A series: the whole series or a tick list of its
/// seasons (those on the server or already asked are shown and cannot be ticked), the two
/// follows and the remaining quota. An artist: the kinds of release and the follow of what
/// it releases next. Closes with a <see cref="MediaRequestChoice"/>.
/// </summary>
public partial class MediaRequestDialog
{
    private readonly HashSet<int> _seasons = [];
    private readonly HashSet<string> _artistKinds = new(StringComparer.Ordinal) { MusicReleaseKinds.Album };
    private IReadOnlyList<ExternalSeasonDto> _requestable = [];
    private bool _whole;
    private bool _followUpcoming;
    private bool _followWatching;
    private bool _followArtist;
    private bool _upcomingOnly;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary><see cref="MediaType.Serie"/> or <see cref="MediaType.MusicArtist"/>.</summary>
    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    /// <summary>The seasons of the series and where each stands.</summary>
    [Parameter] public IReadOnlyList<ExternalSeasonDto> Seasons { get; set; } = [];

    /// <summary>The follows the series already has: an option taken by someone is not offered again.</summary>
    [Parameter] public IReadOnlyList<SerieFollowDto> Follows { get; set; } = [];

    /// <summary>The rights of the account in the family of the title (<see cref="MediaRequestRights"/>).</summary>
    [Parameter] public IReadOnlyList<string> RequestRights { get; set; } = [];

    /// <summary>What is left of the quota: seasons for a series, requests otherwise. Null when unlimited.</summary>
    [Parameter] public int? QuotaRemaining { get; set; }

    /// <summary>The seasons ticked when the dialog opens, such as the tile that opened it.</summary>
    [Parameter] public IReadOnlyList<int> InitialSeasons { get; set; } = [];

    private bool MayWhole => RequestRights.Contains(MediaRequestRights.SerieWhole);

    private bool MaySeason => RequestRights.Contains(MediaRequestRights.SerieSeason);

    private bool MayFollowUpcoming =>
        RequestRights.Contains(MediaRequestRights.SerieUpcoming) && Follows.All(f => f.Kind != SerieFollowKind.Upcoming);

    private bool MayFollowWatching =>
        RequestRights.Contains(MediaRequestRights.SerieWatching) && Follows.All(f => f.Kind != SerieFollowKind.Watching);

    // The whole series costs as many seasons as it has left to ask.
    private bool WholeDisabled => QuotaRemaining is { } remaining && remaining < _requestable.Count;

    private bool MayRequestDiscography => RequestRights.Contains(MediaRequestRights.MusicDiscography);

    private bool MayFollowArtist => RequestRights.Contains(MediaRequestRights.MusicFollow);

    private bool ArtistFollows() => MayFollowArtist && (_followArtist || !MayRequestDiscography);

    private bool ArtistUpcomingOnly() => ArtistFollows() && (_upcomingOnly || !MayRequestDiscography);

    private bool CanSend => MediaType == MediaType.Serie
        ? _whole || _seasons.Count > 0 || _followUpcoming || _followWatching
        : _artistKinds.Count > 0;

    protected override void OnInitialized()
    {
        _requestable = [.. Seasons.Where(s => s.CanRequest)];
        if (!MaySeason)
        {
            // Only the whole series may be asked: it is the request, when the quota allows it.
            _whole = MayWhole && _requestable.Count > 0 && !WholeDisabled;
            return;
        }

        foreach (var number in InitialSeasons)
        {
            if (_requestable.Any(s => s.Number == number) && !QuotaReached)
                _seasons.Add(number);
        }
    }

    private bool QuotaReached => QuotaRemaining is { } remaining && _seasons.Count >= remaining;

    private bool IsSeasonChecked(ExternalSeasonDto season) =>
        season.CanRequest && (_whole || _seasons.Contains(season.Number));

    private bool IsSeasonDisabled(ExternalSeasonDto season) =>
        !season.CanRequest || _whole || !MaySeason || (!_seasons.Contains(season.Number) && QuotaReached);

    private void OnSeasonChanged((ExternalSeasonDto Season, bool Checked) change)
    {
        if (change.Checked && !QuotaReached)
            _seasons.Add(change.Season.Number);
        else if (!change.Checked)
            _seasons.Remove(change.Season.Number);
    }

    private void SetWhole(bool whole)
    {
        _whole = whole && !WholeDisabled;
        if (_whole)
            _seasons.Clear();
    }

    private void SetArtistKind(string kind, bool wanted)
    {
        if (wanted)
            _artistKinds.Add(kind);
        else
            _artistKinds.Remove(kind);
    }

    private string SeasonName(ExternalSeasonDto season) =>
        string.IsNullOrWhiteSpace(season.Name) ? string.Format(L["SeasonNumber"], season.Number) : season.Name;

    // Who follows: the author reads it is theirs, an administrator reads the name; the server
    // sends no name to anybody else.
    private string FollowTaken(SerieFollowDto follow)
    {
        var watching = follow.Kind == SerieFollowKind.Watching;
        if (follow.IsOwn)
            return watching ? L["WatchingTakenByYou"] : L["UpcomingTakenByYou"];
        if (string.IsNullOrEmpty(follow.UserName))
            return watching ? L["WatchingTakenByOther"] : L["UpcomingTakenByOther"];
        return string.Format(watching ? L["WatchingTaken"] : L["UpcomingTaken"], follow.UserName);
    }

    private string ReleaseKindLabel(string kind) => kind switch
    {
        MusicReleaseKinds.Ep => L["KindEps"],
        MusicReleaseKinds.Single => L["KindSingles"],
        _ => L["KindAlbums"]
    };

    private void Cancel() => Dialog.Cancel();

    private void Send()
    {
        if (!CanSend)
            return;

        Dialog.Close(K7DialogResult.Ok(Choose()));
    }

    /// <summary>What the dialog sends, as the request options of the server.</summary>
    public MediaRequestChoice Choose()
    {
        if (MediaType != MediaType.Serie)
        {
            return new MediaRequestChoice(
                new MediaRequestOptions
                {
                    ReleaseKinds = MusicReleaseKinds.Normalize(_artistKinds),
                    FollowNewReleases = ArtistFollows(),
                    SkipBackCatalog = ArtistUpcomingOnly()
                },
                false);
        }

        var options = new MediaRequestOptions
        {
            WholeSeries = _whole,
            Seasons = _whole ? [] : [.. _seasons.Order()],
            FollowUpcomingSeasons = _followUpcoming,
            FollowWhileWatching = _followWatching
        };
        return new MediaRequestChoice(options, !_whole && _seasons.Count == 0);
    }
}
