using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// What an account may ask for, one set of values per family of media. A family whose set is
/// empty cannot be asked for at all. A family added later gets its own constants and its own
/// list, without touching the others.
/// </summary>
public static class MediaRequestRights
{
    /// <summary>A movie.</summary>
    public const string MovieRequest = "movie.request";

    /// <summary>Every value of the movie family. One value: the settings show it as a switch.</summary>
    public static IReadOnlyList<string> Movies { get; } = [MovieRequest];

    /// <summary>The whole discography of an artist: a request for an artist that takes what is already out.</summary>
    public const string MusicDiscography = "music.discography";

    /// <summary>One album on its own.</summary>
    public const string MusicAlbum = "music.album";

    /// <summary>What an artist releases from now on.</summary>
    public const string MusicFollow = "music.follow";

    /// <summary>What may be asked of the music: an album, a discography, a follow. The settings show them in one choice.</summary>
    public static IReadOnlyList<string> MusicRequests { get; } = [MusicDiscography, MusicAlbum, MusicFollow];

    /// <summary>Releases of the kind <see cref="MusicReleaseKinds.Album"/>, and the other long releases (live, compilations, soundtracks).</summary>
    public const string MusicKindAlbum = "music.kind.album";

    /// <summary>Releases of the kind <see cref="MusicReleaseKinds.Ep"/>.</summary>
    public const string MusicKindEp = "music.kind.ep";

    /// <summary>Releases of the kind <see cref="MusicReleaseKinds.Single"/>.</summary>
    public const string MusicKindSingle = "music.kind.single";

    /// <summary>
    /// The kinds of release an account may ask for, by one album, with an artist or by a follow.
    /// The settings show them in a choice of their own. A list that names none of them allows
    /// every kind: what the account may ask is then said by <see cref="MusicRequests"/> alone.
    /// </summary>
    public static IReadOnlyList<string> MusicReleaseKindRights { get; } = [MusicKindAlbum, MusicKindEp, MusicKindSingle];

    /// <summary>Every value of the music family, in the order they are shown.</summary>
    public static IReadOnlyList<string> Music { get; } = [.. MusicRequests, .. MusicReleaseKindRights];

    /// <summary>The value that allows a kind of release; <see cref="MusicReleaseKinds.Other"/> and an unknown kind go with the albums.</summary>
    public static string ReleaseKindRight(string? kind) => kind switch
    {
        MusicReleaseKinds.Ep => MusicKindEp,
        MusicReleaseKinds.Single => MusicKindSingle,
        _ => MusicKindAlbum
    };

    /// <summary>The kinds of release among <see cref="MusicReleaseKinds.Requestable"/> that <paramref name="rights"/> allow; every kind when they name none.</summary>
    public static IReadOnlyList<string> ReleaseKindsOf(IReadOnlyCollection<string> rights)
    {
        var named = MusicReleaseKinds.Requestable.Where(kind => rights.Contains(ReleaseKindRight(kind))).ToList();
        return named.Count == 0 ? MusicReleaseKinds.Requestable : named;
    }

    /// <summary>The kind among <see cref="MusicReleaseKinds.Requestable"/> a release counts as: the long ones that are not albums go with the albums.</summary>
    public static string RequestableKindOf(string? kind) =>
        kind is MusicReleaseKinds.Ep or MusicReleaseKinds.Single ? kind : MusicReleaseKinds.Album;

    /// <summary>True when <paramref name="rights"/> allow a release of <paramref name="kind"/>.</summary>
    public static bool AllowsReleaseKind(IReadOnlyCollection<string> rights, string? kind) =>
        ReleaseKindsOf(rights).Contains(RequestableKindOf(kind));

    /// <summary>A whole series: every season the server misses, and the ones it will get.</summary>
    public const string SerieWhole = "serie.whole";

    /// <summary>Seasons of a series chosen one by one.</summary>
    public const string SerieSeason = "serie.season";

    /// <summary>The seasons a series announces from now on, asked for as they come.</summary>
    public const string SerieUpcoming = "serie.upcoming";

    /// <summary>The next season of a series, asked for when someone nears the end of the last one the server has.</summary>
    public const string SerieWatching = "serie.watching";

    /// <summary>Every value of the series family, in the order they are shown.</summary>
    public static IReadOnlyList<string> Series { get; } = [SerieWhole, SerieSeason, SerieUpcoming, SerieWatching];

    /// <summary>
    /// Choose the quality profile of a request, among the profiles of the service of its
    /// library, for every kind of title. Not the series type, which belongs to the library.
    /// </summary>
    public const string ProfileChoice = "request.profile";

    /// <summary>The advanced values, for every kind of title. None by default; an administrator has them all.</summary>
    public static IReadOnlyList<string> Advanced { get; } = [ProfileChoice];

    /// <summary>The requests of movies are accepted at once, without an administrator.</summary>
    public const string MovieAuto = "movie.auto";

    /// <summary>The requests of series (and the follows of a series) are accepted at once.</summary>
    public const string SerieAuto = "serie.auto";

    /// <summary>The requests of albums and artists are accepted at once. Following what an artist releases still waits for an administrator.</summary>
    public const string MusicAuto = "music.auto";

    /// <summary>
    /// Auto-approval, one value per kind of title. Kept apart from the families, which hold what
    /// may be asked: none by default, an administrator has them all. The server default comes
    /// from <see cref="DiscoverySettingsDto.DefaultAutoApproval"/>.
    /// </summary>
    public static IReadOnlyList<string> AutoApproval { get; } = [MovieAuto, SerieAuto, MusicAuto];

    /// <summary>The auto-approval value of a kind of title, null for a kind that cannot be asked for.</summary>
    public static string? AutoApprovalOf(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieAuto,
        MediaType.Serie => SerieAuto,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicAuto,
        _ => null
    };

    /// <summary>Movies are suggested to the account in Discover.</summary>
    public const string MovieDiscover = "movie.discover";

    /// <summary>Series are suggested to the account in Discover.</summary>
    public const string SerieDiscover = "serie.discover";

    /// <summary>Music (artists and albums) is suggested to the account in Discover.</summary>
    public const string MusicDiscover = "music.discover";

    /// <summary>
    /// The kinds of Discover an account sees, one value per kind, in the order of the tabs of the
    /// page. Every value by default: an account sees every kind the server suggests, and an
    /// administrator always does. A value only narrows what the server suggests
    /// (<see cref="DiscoverySettingsDto.Discovers"/>); <c>Capability.CanDiscover</c> stays the
    /// switch of the whole page.
    /// </summary>
    public static IReadOnlyList<string> Discover { get; } = [MovieDiscover, SerieDiscover, MusicDiscover];

    /// <summary>The Discover value of a kind of title, null for a kind Discover does not suggest.</summary>
    public static string? DiscoverOf(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieDiscover,
        MediaType.Serie => SerieDiscover,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicDiscover,
        _ => null
    };

    /// <summary>The values of <paramref name="family"/> among <paramref name="rights"/>, each once, in the order of the family.</summary>
    public static List<string> Normalize(IEnumerable<string>? rights, IReadOnlyList<string> family)
    {
        var asked = (rights ?? []).Where(r => r is not null).Select(r => r.Trim()).ToHashSet(StringComparer.Ordinal);
        return family.Where(asked.Contains).ToList();
    }

    /// <summary>
    /// The kinds of release of a music choice as values to show: every kind when it names none,
    /// as <see cref="ReleaseKindsOf"/> reads it.
    /// </summary>
    public static IReadOnlyList<string> ReleaseKindRightsOf(IReadOnlyCollection<string> rights) =>
        [.. ReleaseKindsOf(rights).Select(ReleaseKindRight)];

    /// <summary>
    /// A music choice with its kinds of release named: every kind when it names none. Two choices
    /// that allow the same then read the same.
    /// </summary>
    public static List<string> WithReleaseKinds(IEnumerable<string>? rights)
    {
        var music = Normalize(rights, Music);
        return MusicReleaseKindRights.Any(music.Contains) ? music : Normalize([.. music, .. MusicReleaseKindRights], Music);
    }

    /// <summary>
    /// <paramref name="rights"/> with the values of <paramref name="part"/> replaced by those
    /// picked, in the order of <paramref name="family"/>: two choices of one family edit it apart.
    /// </summary>
    public static List<string> ReplacePart(
        IEnumerable<string> rights, IReadOnlyList<string> part, IEnumerable<string> picked, IReadOnlyList<string> family) =>
        Normalize([.. rights.Where(r => !part.Contains(r)), .. picked.Where(part.Contains)], family);

    /// <summary>The values a family offers. Empty for a kind of media that has no choice.</summary>
    public static IReadOnlyList<string> FamilyOf(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => Movies,
        MediaType.MusicAlbum or MediaType.MusicArtist => Music,
        MediaType.Serie => Series,
        _ => []
    };

    /// <summary>
    /// The values a request needs, all of them. A request for an artist asks for its
    /// discography, unless it only follows what comes next; following needs its own value.
    /// A request for a series asks for the whole series when it names no season, for seasons
    /// one by one otherwise, plus the value of each follow it starts; one that only follows the
    /// series as it is watched needs that follow alone, the season it starts with included.
    /// </summary>
    public static IReadOnlyList<string> Required(MediaType mediaType, MediaRequestOptions? options = null)
    {
        switch (mediaType)
        {
            case MediaType.Movie:
                return [MovieRequest];
            case MediaType.MusicAlbum:
                return [MusicAlbum];
            case MediaType.MusicArtist:
                var follow = options?.FollowNewReleases ?? false;
                var onlyUpcoming = follow && (options?.SkipBackCatalog ?? false);
                var required = new List<string>(2);
                if (!onlyUpcoming)
                    required.Add(MusicDiscography);
                if (follow)
                    required.Add(MusicFollow);
                return required;
            case MediaType.Serie:
                // Following as it is watched asks its first season itself: the follow is the right it needs.
                if (options.StartsWatching())
                    return FollowsOf(options);

                var serie = new List<string>(3) { options.AsksWholeSeries() ? SerieWhole : SerieSeason };
                serie.AddRange(FollowsOf(options));
                return serie;
            default:
                return [];
        }
    }

    /// <summary>The values the follows of a series need, without what the request itself asks.</summary>
    public static IReadOnlyList<string> FollowsOf(MediaRequestOptions? options)
    {
        var follows = new List<string>(2);
        if (options?.FollowUpcomingSeasons == true)
            follows.Add(SerieUpcoming);
        if (options?.FollowWhileWatching == true)
            follows.Add(SerieWatching);
        return follows;
    }

    /// <summary>True when some request of this kind fits the rights: a page offers the button then.</summary>
    public static bool AllowsAny(MediaType mediaType, IReadOnlyCollection<string> rights) => mediaType switch
    {
        MediaType.Movie => rights.Contains(MovieRequest),
        MediaType.MusicAlbum => rights.Contains(MusicAlbum),
        MediaType.MusicArtist => rights.Contains(MusicDiscography) || rights.Contains(MusicFollow),
        MediaType.Serie => Series.Any(rights.Contains),
        _ => true
    };
}

/// <summary>The rights of the server, given to an account that has none of its own.</summary>
public sealed record MediaRequestRightsDto
{
    /// <summary>Among <see cref="MediaRequestRights.Movies"/>. Every value by default.</summary>
    public List<string> Movies { get; init; } = [.. MediaRequestRights.Movies];

    /// <summary>Among <see cref="MediaRequestRights.Music"/>. Every value by default.</summary>
    public List<string> Music { get; init; } = [.. MediaRequestRights.Music];

    /// <summary>Among <see cref="MediaRequestRights.Series"/>. Every value by default.</summary>
    public List<string> Series { get; init; } = [.. MediaRequestRights.Series];

    /// <summary>Among <see cref="MediaRequestRights.Advanced"/>. None by default.</summary>
    public List<string> Advanced { get; init; } = [];

    /// <summary>Among <see cref="MediaRequestRights.AutoApproval"/>. None by default.</summary>
    public List<string> AutoApproval { get; init; } = [];
}

/// <summary>The four quotas a request counts against, one per kind of title.</summary>
public static class MediaRequestQuotaKinds
{
    public const string Movie = "movie";
    public const string Serie = "serie";
    public const string Album = "album";
    public const string Artist = "artist";

    public static IReadOnlyList<string> All { get; } = [Movie, Serie, Album, Artist];

    public static string Of(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => Serie,
        MediaType.MusicAlbum => Album,
        MediaType.MusicArtist => Artist,
        _ => Movie
    };
}

/// <summary>Where the quota of one kind comes from for one account.</summary>
public enum MediaRequestQuotaMode
{
    /// <summary>The quota of the server.</summary>
    Server = 0,

    /// <summary>A limit and a period of its own.</summary>
    Custom = 1,

    /// <summary>No limit.</summary>
    Unlimited = 2
}

/// <summary>A number of requests over a number of days. A limit of 0 means no limit.</summary>
public sealed record MediaRequestQuotaDto
{
    public int Limit { get; init; }
    public int Days { get; init; } = 7;
}

public sealed record MediaRequestQuotaOverrideDto
{
    public MediaRequestQuotaMode Mode { get; init; }

    /// <summary>Only read in <see cref="MediaRequestQuotaMode.Custom"/>: from 1.</summary>
    public int Limit { get; init; } = 1;

    /// <summary>
    /// Counted in <see cref="MediaRequestQuotaMode.Custom"/>. Also kept in
    /// <see cref="MediaRequestQuotaMode.Unlimited"/>, where nothing is counted, so the period an
    /// administrator typed next to a limit of 0 reads back as typed.
    /// </summary>
    public int Days { get; init; } = 7;
}

/// <summary>What an administrator set for one account, apart from the server. Everything follows the server by default.</summary>
public sealed record UserMediaRequestPolicyDto
{
    /// <summary>
    /// By <see cref="MediaRequestQuotaKinds"/>. A kind that is missing, or in
    /// <see cref="MediaRequestQuotaMode.Server"/>, follows the server.
    /// </summary>
    public Dictionary<string, MediaRequestQuotaOverrideDto> Quotas { get; init; } = [];

    /// <summary>Among <see cref="MediaRequestRights.Movies"/>. Null follows <see cref="DiscoverySettingsDto.DefaultRequestRights"/>.</summary>
    public List<string>? MovieRights { get; init; }

    /// <summary>Among <see cref="MediaRequestRights.Music"/>. Null follows <see cref="DiscoverySettingsDto.DefaultRequestRights"/>.</summary>
    public List<string>? MusicRights { get; init; }

    /// <summary>Among <see cref="MediaRequestRights.Series"/>. Null follows <see cref="DiscoverySettingsDto.DefaultRequestRights"/>.</summary>
    public List<string>? SerieRights { get; init; }

    /// <summary>Among <see cref="MediaRequestRights.Advanced"/>. Null follows <see cref="DiscoverySettingsDto.DefaultRequestRights"/>.</summary>
    public List<string>? AdvancedRights { get; init; }

    /// <summary>Among <see cref="MediaRequestRights.AutoApproval"/>. Null follows <see cref="DiscoverySettingsDto.DefaultAutoApproval"/>.</summary>
    public List<string>? AutoApprovalRights { get; init; }

    /// <summary>
    /// Among <see cref="MediaRequestRights.Discover"/>: the kinds of Discover the account sees,
    /// in place of what the server suggests (a kind the server does not suggest may be given to
    /// a few accounts this way). Null sees the kinds the server suggests.
    /// </summary>
    public List<string>? DiscoverRights { get; init; }

    /// <summary>The override of one kind, the server when there is none.</summary>
    public MediaRequestQuotaOverrideDto QuotaOf(string kind) =>
        Quotas.TryGetValue(kind, out var quota) && quota is not null ? quota : new MediaRequestQuotaOverrideDto();

    /// <summary>Nothing differs from the server.</summary>
    public bool IsDefault =>
        MovieRights is null && MusicRights is null && SerieRights is null && AdvancedRights is null && AutoApprovalRights is null
        && DiscoverRights is null
        && Quotas.Values.All(q => q is null || q.Mode == MediaRequestQuotaMode.Server);
}

/// <summary>What the sheet of an account in the admin shows about its requests.</summary>
public sealed record AdminUserMediaRequestsDto
{
    /// <summary>Requests are on on the server: the quotas and the rights of requests show only then.</summary>
    public bool RequestsEnabled { get; init; }

    /// <summary>Requests the account made, the albums an artist brought aside.</summary>
    public int RequestCount { get; init; }

    /// <summary>Problem reports are on on the server: the section also shows then, with its count only.</summary>
    public bool IssuesEnabled { get; init; }

    /// <summary>Problems the account reported, open or closed.</summary>
    public int IssueCount { get; init; }

    public UserMediaRequestPolicyDto Policy { get; init; } = new();

    /// <summary>
    /// The Discover values (<see cref="MediaRequestRights.Discover"/>) of the kinds the server
    /// suggests: what an account without its own kinds sees. Empty while Discover is off on the server.
    /// </summary>
    public List<string> SuggestedDiscoverRights { get; init; } = [];

    /// <summary>The Discover page is on on the server: an account may then be given its own kinds.</summary>
    public bool DiscoverEnabled { get; init; }

    /// <summary>The quotas of the server, by <see cref="MediaRequestQuotaKinds"/>, to say what "server" means.</summary>
    public Dictionary<string, MediaRequestQuotaDto> ServerQuotas { get; init; } = [];

    /// <summary>The rights of the server.</summary>
    public MediaRequestRightsDto DefaultRights { get; init; } = new();
}
