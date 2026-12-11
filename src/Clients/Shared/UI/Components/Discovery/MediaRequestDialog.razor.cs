using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// What the request dialog chose. <paramref name="FollowOnly"/> is set when a series is only
/// followed and nothing is asked now: only the follows in <paramref name="Options"/> are started.
/// A series followed as it is watched whose first missing season can be asked is a request
/// (<see cref="MediaRequestOptionsExtensions.StartsWatching"/>), not a follow alone.
/// </summary>
public sealed record MediaRequestChoice(MediaRequestOptions Options, bool FollowOnly);

/// <summary>
/// The request of a series or an artist. A series: only what the account can use
/// (<see cref="SerieRequestPlan"/>): the whole series, a tick list of its seasons (those on the
/// server or already asked are shown and cannot be ticked; no list when the account may neither
/// choose seasons nor take the whole series), the follows, and the remaining quota. The whole
/// series and following as it is watched exclude each other, and so do the two follows; a way
/// that is the only one left is shown on and locked. An artist: the kinds of release and the follow of what
/// it releases next. A movie or an album: only the library it goes to. Every kind shows the
/// library: a list when the account may choose among several (the default preselected), a
/// line with the reason when the title already has one. Closes with a <see cref="MediaRequestChoice"/>.
/// </summary>
public partial class MediaRequestDialog
{
    private readonly HashSet<int> _seasons = [];
    private readonly HashSet<string> _artistKinds = new(StringComparer.Ordinal) { MusicReleaseKinds.Album };
    private IReadOnlyList<ExternalSeasonDto> _requestable = [];
    private SerieRequestPlan _plan = new();
    private bool _whole;
    private bool _followUpcoming;
    private bool _followWatching;
    private bool _followArtist;
    private bool _upcomingOnly;
    private Guid? _libraryId;
    private DestinationProfilesDto? _profiles;
    private int _profileId;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary><see cref="MediaType.Serie"/>, <see cref="MediaType.MusicArtist"/>, or a movie or an album for the library alone.</summary>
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

    /// <summary>The libraries the title may go to (see <see cref="RequestDestinationDto"/>).</summary>
    [Parameter] public IReadOnlyList<RequestDestinationDto> Destinations { get; set; } = [];

    /// <summary>The account may choose the quality profile (advanced right).</summary>
    [Parameter] public bool CanChooseProfile { get; set; }

    private bool IsSerieOrArtist => MediaType is MediaType.Serie or MediaType.MusicArtist;

    /// <summary>The profiles of the library chosen, when the account may choose and the service answered.</summary>
    private bool ChoosesProfile => CanChooseProfile && _profiles is { Success: true, Profiles.Count: > 0 };

    private RequestDestinationDto? LockedDestination => Destinations.FirstOrDefault(d => d.LockedReason is not null);

    /// <summary>The account picks the library only when there are several.</summary>
    private bool ChoosesLibrary => LockedDestination is null && Destinations.Count > 1;

    private bool MayWhole => RequestRights.Contains(MediaRequestRights.SerieWhole);

    private bool MaySeason => RequestRights.Contains(MediaRequestRights.SerieSeason);

    private bool MayFollowUpcoming => _plan.MayFollowUpcoming;

    private bool MayFollowWatching => _plan.MayFollowWatching;

    /// <summary>The list of seasons helps only an account that may choose them or take them all.</summary>
    private bool ShowsSeasons => Seasons.Count > 0 && (MaySeason || MayWhole);

    // The way left alone is the request: shown on, and locked.
    private bool OnlyWay => _plan.OptionCount == 1;

    // The whole series costs as many seasons as it has left to ask; following as it is watched excludes it.
    private bool WholeOverQuota => QuotaRemaining is { } remaining && remaining < _requestable.Count;

    private bool WholeDisabled => WholeOverQuota || _followWatching || (OnlyWay && _whole);

    private bool UpcomingDisabled => _followWatching || (OnlyWay && _followUpcoming);

    private bool WatchingDisabled => _whole || (OnlyWay && _followWatching);

    // Following as it is watched with no season ticked asks the first season the server lacks.
    private int? WatchingStartSeason => _followWatching && !_whole && _seasons.Count == 0 ? _plan.StartSeason : null;

    private bool MayRequestDiscography => RequestRights.Contains(MediaRequestRights.MusicDiscography);

    private bool MayFollowArtist => RequestRights.Contains(MediaRequestRights.MusicFollow);

    /// <summary>The kinds of release the account may ask for with an artist.</summary>
    private IReadOnlyList<string> AllowedKinds => MediaRequestRights.ReleaseKindsOf(RequestRights);

    private bool ArtistFollows() => MayFollowArtist && (_followArtist || !MayRequestDiscography);

    private bool ArtistUpcomingOnly() => ArtistFollows() && (_upcomingOnly || !MayRequestDiscography);

    private bool CanSend => MediaType switch
    {
        MediaType.Serie => _whole || _seasons.Count > 0 || _followUpcoming || _followWatching,
        MediaType.MusicArtist => _artistKinds.Count > 0,
        _ => true
    };

    protected override async Task OnInitializedAsync()
    {
        _libraryId = RequestDestinationLocks.Preselected(Destinations);
        InitArtistKinds();
        InitSeasons();
        await LoadProfilesAsync();
    }

    // Albums unless the account may not ask for them: then its first kind.
    private void InitArtistKinds()
    {
        if (AllowedKinds.Contains(MusicReleaseKinds.Album))
            return;

        _artistKinds.Clear();
        _artistKinds.Add(AllowedKinds[0]);
    }

    private void InitSeasons()
    {
        _requestable = [.. Seasons.Where(s => s.CanRequest)];
        _plan = SerieRequestPlan.Of(Seasons, Follows, RequestRights, QuotaRemaining);
        if (OnlyWay)
        {
            // The one way left is what the dialog sends: a library or a profile is what it opened for.
            _whole = _plan.MayWhole;
            _followUpcoming = _plan.MayFollowUpcoming;
            _followWatching = _plan.MayFollowWatching;
        }

        if (!MaySeason)
        {
            // Only the whole series may be asked: it is the request, when the quota allows it.
            _whole = _whole || (_plan.MayWhole && !_plan.MayFollowWatching);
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
        _whole = whole && !WholeOverQuota && !_followWatching;
        if (_whole)
            _seasons.Clear();
    }

    private void SetFollowUpcoming(bool follow) => _followUpcoming = follow && !_followWatching;

    // Following as it is watched asks one season at a time: not the whole series, and the upcoming
    // seasons would be redundant.
    private void SetFollowWatching(bool follow)
    {
        _followWatching = follow && !_whole;
        if (_followWatching)
            _followUpcoming = false;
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

    private async Task SetLibraryAsync(Guid? libraryId)
    {
        _libraryId = libraryId;
        await LoadProfilesAsync();
    }

    // A profile belongs to the service of a library: another library reads its own.
    private async Task LoadProfilesAsync()
    {
        _profiles = null;
        _profileId = 0;
        if (!CanChooseProfile || _libraryId is not { } libraryId)
            return;

        try
        {
            _profiles = await Discovery.GetDestinationProfilesAsync(libraryId);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            _profiles = null;
        }

        _profileId = _profiles?.DefaultProfileId ?? 0;
    }

    private string LockedText(RequestDestinationDto destination) => string.Format(
        destination.LockedReason == RequestDestinationLocks.ArtistInCatalog ? L["LockedArtist"] : L["LockedSerie"],
        destination.Title);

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
        // The library goes only when the account chose it: else the server preselects the same one.
        var libraryId = ChoosesLibrary ? _libraryId : null;

        // The profile goes only when it is not the one of the library.
        int? profileId = ChoosesProfile && _profileId > 0 && _profileId != _profiles!.DefaultProfileId ? _profileId : null;
        if (MediaType == MediaType.MusicArtist)
        {
            return new MediaRequestChoice(
                new MediaRequestOptions
                {
                    ReleaseKinds = MusicReleaseKinds.Normalize(_artistKinds.Where(AllowedKinds.Contains)),
                    FollowNewReleases = ArtistFollows(),
                    SkipBackCatalog = ArtistUpcomingOnly(),
                    LibraryId = libraryId,
                    QualityProfileId = profileId
                },
                false);
        }

        if (MediaType != MediaType.Serie)
            return new MediaRequestChoice(new MediaRequestOptions { LibraryId = libraryId, QualityProfileId = profileId }, false);

        var options = new MediaRequestOptions
        {
            WholeSeries = _whole,
            Seasons = _whole ? [] : [.. _seasons.Order()],
            FollowUpcomingSeasons = _followUpcoming && !_followWatching,
            FollowWhileWatching = _followWatching && !_whole,
            LibraryId = libraryId,
            QualityProfileId = profileId
        };

        // Nothing asked now: the follows alone, unless following as it is watched starts with a season.
        var followOnly = !_whole && _seasons.Count == 0 && !(options.FollowWhileWatching && _plan.StartSeason is not null);
        return new MediaRequestChoice(options, followOnly);
    }
}
