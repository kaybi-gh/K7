using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Mappings;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class SocialUserProfileView
{
    [Inject] private IReviewService ReviewService { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IUserAdminService UserAdminService { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;

    [Parameter] public Func<CancellationToken, Task<SocialUserProfileDto?>> LoadProfileAsync { get; set; } = default!;
    [Parameter] public bool CanCopyPlaylist { get; set; }
    [Parameter] public Func<Guid, CancellationToken, Task<Guid>>? CopyPlaylistAsync { get; set; }

    private SocialUserProfileDto? _profile;
    private bool _loading = true;
    private bool _canCopyPlaylist;
    private Carousel? _reviewsCarousel;
    private List<SocialUserReviewViewDto> _recentReviews = [];
    private List<SocialUserPlaybackViewDto> _recentPlayback = [];
    private bool _showPlaybackSection;
    private bool _showTasteSection;
    private List<TasteDomainGroup> _tasteDomains = [];
    private List<TabOption<ProfileTab>> _tabs = [];
    private ProfileTab _tab;
    private Guid? _studioGroupId;
    private Guid? _networkGroupId;
    private Guid? _avatarUserId;
    private bool _isOwnProfile;
    private readonly HashSet<Guid> _blurredReviewIds = [];
    private ReviewPreferencesDto _reviewPreferences = new();

    private const int MaxPlaybackItems = 10;
    private const float PlaybackRowHeight = 48;

    private string PlaybackTableHeight =>
        FormattableString.Invariant($"calc(var(--k7-data-table-row-height) * {_recentPlayback.Count + 1})");

    protected override async Task OnParametersSetAsync()
    {
        _loading = true;
        _canCopyPlaylist = CanCopyPlaylist && CopyPlaylistAsync is not null;
        var me = await UserAdminService.GetCurrentUserAsync();
        _profile = await LoadProfileAsync(CancellationToken.None);
        _isOwnProfile = me?.Id is Guid viewerId && _profile?.Identity.LocalUserId == viewerId;
        _avatarUserId = _profile?.Identity.LocalUserId ?? _profile?.Identity.OriginUserId;
        _recentPlayback = _profile?.RecentPlayback.Take(MaxPlaybackItems).ToList() ?? [];
        _showPlaybackSection = _profile?.VisibleSections.PlaybackHistory ?? false;
        _recentReviews = _profile?.RecentReviews.ToList() ?? [];
        // Video and music are two tastes, shown one under the other.
        _tasteDomains = _profile?.TasteProfile?.Affinities
            .GroupBy(a => a.Domain)
            .OrderBy(d => d.Key)
            .Select(d => new TasteDomainGroup(
                d.Key,
                d.GroupBy(a => a.Kind).Select(g => new TasteGroup(g.Key, g.ToList())).ToList()))
            .ToList() ?? [];

        // On their own profile a user sees the section even when empty, to learn it exists.
        _showTasteSection = _tasteDomains.Count > 0
            || (_isOwnProfile && (_profile?.VisibleSections.TasteProfile ?? false));

        BuildTabs();
        if (_tasteDomains.Count > 0)
            await LoadBrowseGroupsAsync();

        await UpdateSpoilerStateAsync();

        if (_reviewsCarousel is not null)
            await _reviewsCarousel.NotifyItemsChangedAsync();

        _loading = false;
    }

    private void OnTabChanged(ProfileTab tab) => _tab = tab;

    /// <summary>Only the tabs with something to show; the one in front stays when it still exists.</summary>
    private void BuildTabs()
    {
        var tabs = new List<TabOption<ProfileTab>>();
        if (_showTasteSection)
            tabs.Add(new(ProfileTab.Taste, L["TabTaste"], Phosphor.Sparkle));
        if (_recentReviews.Count > 0)
            tabs.Add(new(ProfileTab.Reviews, L["TabReviews"], Phosphor.Star));
        if (_profile is { } profile && (profile.Collections.Count > 0 || profile.Playlists.Count > 0 || profile.DynamicPlaylists.Count > 0))
            tabs.Add(new(ProfileTab.Lists, L["TabLists"], Phosphor.BookmarkSimple));
        if (_showPlaybackSection)
            tabs.Add(new(ProfileTab.Activity, L["TabActivity"], Phosphor.ClockCounterClockwise));
        if (_profile?.Retrospective is { IsEmpty: false })
            tabs.Add(new(ProfileTab.Retrospective, L["TabRetrospective"], Phosphor.PresentationChart));

        _tabs = tabs;
        if (tabs.Count > 0 && tabs.All(t => t.Value != _tab))
            _tab = tabs[0].Value;
    }

    /// <summary>
    /// A studio or a network is browsed inside a library group: studios in the first movie
    /// group (series when there is none), networks in the first series group.
    /// </summary>
    private async Task LoadBrowseGroupsAsync()
    {
        try
        {
            var groups = await LibraryService.GetLibraryGroupsAsync();
            _networkGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Serie)?.Id;
            _studioGroupId = groups.FirstOrDefault(g => g.MediaType == LibraryMediaType.Movie)?.Id ?? _networkGroupId;
        }
        catch
        {
            // Without the groups, studios and networks simply show without a link.
        }
    }

    /// <summary>
    /// Where an affinity leads. Genres and decades have no link: they span several libraries,
    /// which are browsed apart.
    /// </summary>
    private string? GetTasteHref(TasteAffinityDto affinity) => affinity.Kind switch
    {
        TasteAffinityKind.Director or TasteAffinityKind.Actor when affinity.EntityId is { } id => $"/persons/{id}",
        TasteAffinityKind.Artist when affinity.EntityId is { } id => $"/music/artists/{id}",
        TasteAffinityKind.Studio when _studioGroupId is { } groupId =>
            LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(groupId, studio: affinity.DisplayName),
        TasteAffinityKind.Network when _networkGroupId is { } groupId =>
            LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(groupId, network: affinity.DisplayName),
        _ => null
    };

    private static string GetTasteWidthClass(TasteAffinityDto affinity) =>
        $"taste-row--w{Math.Clamp((int)Math.Ceiling(affinity.Score * 10), 1, 10)}";

    private static string GetTasteDomainIcon(TasteDomain domain) =>
        domain == TasteDomain.Music ? Phosphor.MusicNotes : Phosphor.FilmStrip;

    private string GetTasteDomainLabel(TasteDomain domain) =>
        domain == TasteDomain.Music ? L["TasteMusic"] : L["TasteVideo"];

    /// <summary>
    /// What a domain rests on. Music is counted in plays as well: an album enters the profile
    /// from its first track, so the number of albums alone would overstate it.
    /// </summary>
    private string GetTasteDomainBasis(TasteDomain domain)
    {
        var taste = _profile!.TasteProfile!;
        if (domain == TasteDomain.Video)
        {
            return taste.VideoSampleSize == 1
                ? L["TasteVideoBasisOne"]
                : string.Format(L["TasteVideoBasis"], taste.VideoSampleSize);
        }

        if (taste.MusicSampleSize == 1)
            return L["TasteMusicBasisOne"];

        return taste.MusicPlayCount > 1
            ? string.Format(L["TasteMusicBasis"], taste.MusicPlayCount, taste.MusicSampleSize)
            : string.Format(L["TasteMusicBasisAlbums"], taste.MusicSampleSize);
    }

    private static string GetTasteItemCountKey(TasteDomain domain) =>
        domain == TasteDomain.Music ? "TasteAlbumCount" : "TasteItemCount";

    private static string GetTasteKindIcon(TasteAffinityKind kind, TasteDomain domain) => kind switch
    {
        TasteAffinityKind.Genre when domain == TasteDomain.Music => Phosphor.VinylRecord,
        TasteAffinityKind.Genre => Phosphor.MaskHappy,
        TasteAffinityKind.Studio => Phosphor.Buildings,
        TasteAffinityKind.Network => Phosphor.Television,
        TasteAffinityKind.Director => Phosphor.FilmSlate,
        TasteAffinityKind.Actor => Phosphor.Users,
        TasteAffinityKind.Artist => Phosphor.MicrophoneStage,
        _ => Phosphor.CalendarBlank
    };

    private string GetTasteKindLabel(TasteAffinityKind kind) => kind switch
    {
        TasteAffinityKind.Genre => L["TasteGenres"],
        TasteAffinityKind.Studio => L["TasteStudios"],
        TasteAffinityKind.Network => L["TasteNetworks"],
        TasteAffinityKind.Director => L["TasteDirectors"],
        TasteAffinityKind.Actor => L["TasteActors"],
        TasteAffinityKind.Artist => L["TasteArtists"],
        _ => L["TasteDecades"]
    };

    private async Task UpdateSpoilerStateAsync()
    {
        _blurredReviewIds.Clear();

        if (_recentReviews.Count == 0 || _isOwnProfile)
            return;

        _reviewPreferences = await ReviewService.GetReviewPreferencesAsync();
        if (!_reviewPreferences.BlurReviewsForUnwatchedMedia)
            return;

        var mediaIds = _recentReviews
            .Select(r => r.Media.LocalMediaId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var watchedTasks = mediaIds.Select(async mediaId =>
        {
            var media = await MediaService.GetMediaAsync(mediaId);
            var state = media?.UserState;
            return (mediaId, Watched: state is not null && (state.IsCompleted || state.PlayCount > 0));
        });

        var watchedResults = await Task.WhenAll(watchedTasks);
        var watchedByMediaId = watchedResults.ToDictionary(r => r.mediaId, r => r.Watched);

        foreach (var review in _recentReviews)
        {
            if (review.Media.LocalMediaId is not Guid mediaId)
                continue;

            if (!watchedByMediaId.GetValueOrDefault(mediaId))
                _blurredReviewIds.Add(review.Id);
        }
    }

    private bool IsReviewSpoilerBlurred(SocialUserReviewViewDto review) =>
        !_isOwnProfile && _reviewPreferences.BlurReviewsForUnwatchedMedia && _blurredReviewIds.Contains(review.Id);

    private void OnPlaybackRowClick(SocialUserPlaybackViewDto entry)
    {
        var href = SocialUserNavigation.GetPlaybackHref(entry);
        if (href is not null)
            NavigationManager.NavigateTo(href);
    }

    private string FormatMediaType(MediaType? mediaType) =>
        mediaType is MediaType type ? MediaTypeLabelHelper.Format(type, S) : "-";

    private Task OpenReviewAsync(SocialUserReviewViewDto review)
    {
        if (_profile is null)
            return Task.CompletedTask;

        var cardModel = MediaReviewCardModel.FromProfileReview(review, _profile.Identity);
        return MediaReviewDetailDialogHelper.OpenAsync(DialogService, DetailDialogL, cardModel);
    }

    private async Task OnCopyPlaylistAsync(Guid playlistId)
    {
        if (CopyPlaylistAsync is null)
            return;

        try
        {
            var id = await CopyPlaylistAsync(playlistId, CancellationToken.None);
            Snackbar.Add(L["PlaylistCopied"], K7Severity.Success);
            NavigationManager.NavigateTo($"/playlists/{id}");
        }
        catch
        {
            Snackbar.Add(L["PlaylistCopyFailed"], K7Severity.Error);
        }
    }

    private MediaCardViewModel GetCollectionCardModel(SocialUserCollectionCardDto collection) =>
        collection.ToCardViewModel(GetCollectionSubtitle(collection));

    private MediaCardViewModel GetPlaylistCardModel(SocialUserPlaylistCardDto playlist) =>
        playlist.ToCardViewModel(GetPlaylistSubtitle(playlist));

    private string GetCollectionHref(SocialUserCollectionCardDto collection) =>
        $"/collections/{collection.Id}";

    private string GetPlaylistHref(SocialUserPlaylistCardDto playlist) =>
        playlist.IsDynamic ? $"/dynamic-playlists/{playlist.Id}" : $"/playlists/{playlist.Id}";

    private string GetCollectionSubtitle(SocialUserCollectionCardDto collection) =>
        $"{collection.ItemCount} {L["Items"]}";

    private string GetPlaylistSubtitle(SocialUserPlaylistCardDto playlist) =>
        $"{playlist.ItemCount} {L["Items"]}";

    private enum ProfileTab
    {
        Taste,
        Reviews,
        Lists,
        Activity,
        Retrospective
    }

    private sealed record TasteGroup(TasteAffinityKind Kind, List<TasteAffinityDto> Affinities);

    private sealed record TasteDomainGroup(TasteDomain Domain, List<TasteGroup> Groups);
}
