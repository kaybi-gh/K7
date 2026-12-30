using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Shared.Dtos.Discovery;

/// <summary>What the discovery and media request features are allowed to do on this server.</summary>
public sealed record DiscoverySettingsDto
{
    /// <summary>
    /// The Discover page and the pages of titles outside the catalog. Off on a new server, like
    /// the requests and the problem reports; a server that saved its settings keeps its value.
    /// </summary>
    public bool DiscoverEnabled { get; init; }

    public bool RequestsEnabled { get; init; }

    /// <summary>
    /// Users may report a problem on a media of the catalog. Independent from the requests:
    /// off by default.
    /// </summary>
    public bool IssuesEnabled { get; init; }

    /// <summary>Movies are suggested on the Discover page. Only read when <see cref="DiscoverEnabled"/> is on.</summary>
    public bool MovieDiscoverEnabled { get; init; } = true;

    /// <summary>Series are suggested on the Discover page.</summary>
    public bool SerieDiscoverEnabled { get; init; } = true;

    /// <summary>Artists and albums are suggested on the Discover page.</summary>
    public bool MusicDiscoverEnabled { get; init; } = true;

    /// <summary>Movies can be asked for. Only read when <see cref="RequestsEnabled"/> is on.</summary>
    public bool MovieRequestsEnabled { get; init; } = true;

    /// <summary>Series can be asked for.</summary>
    public bool SerieRequestsEnabled { get; init; } = true;

    /// <summary>Albums and artists can be asked for.</summary>
    public bool MusicRequestsEnabled { get; init; } = true;

    /// <summary>Movies one user may request in <see cref="MovieQuotaDays"/> days. 0 means no limit.</summary>
    public int MovieQuotaLimit { get; init; }
    public int MovieQuotaDays { get; init; } = 7;

    /// <summary>Seasons one user may request in <see cref="SerieQuotaDays"/> days (a request made before seasons counts one). 0 means no limit.</summary>
    public int SerieQuotaLimit { get; init; }
    public int SerieQuotaDays { get; init; } = 7;

    /// <summary>Albums one user may request in <see cref="MusicQuotaDays"/> days. 0 means no limit.</summary>
    public int MusicQuotaLimit { get; init; }
    public int MusicQuotaDays { get; init; } = 7;

    /// <summary>
    /// Artists one user may request in <see cref="ArtistQuotaDays"/> days. An artist brings many
    /// albums at once, so it has a quota of its own. 0 means no limit.
    /// </summary>
    public int ArtistQuotaLimit { get; init; }
    public int ArtistQuotaDays { get; init; } = 7;

    /// <summary>
    /// A pending movie request is accepted once this many accounts wait for it (see
    /// <see cref="ApprovalThresholdRules"/>). 0 means off, the default.
    /// </summary>
    public int MovieApprovalThreshold { get; init; }

    /// <summary>The same for a request of seasons of a series. 0 means off.</summary>
    public int SerieApprovalThreshold { get; init; }

    /// <summary>The same for an album or an artist (an artist that is followed aside). 0 means off.</summary>
    public int MusicApprovalThreshold { get; init; }

    /// <summary>
    /// What an account may ask for when an administrator set nothing for it. Edited with the
    /// requests, apart from the switches of the Discover page.
    /// </summary>
    public MediaRequestRightsDto DefaultRequestRights { get; init; } = new();

    /// <summary>
    /// The services that can fetch a title, each set up once. Where each library sends its
    /// requests is kept with the libraries (<see cref="LibraryDestinationDto"/>).
    /// </summary>
    public List<MediaServiceDto> Services { get; init; } = [];

    /// <summary>How long a list read at the provider is kept, in hours. One of <see cref="DiscoveryCacheRules.Choices"/>.</summary>
    public int CatalogCacheHours { get; init; } = DiscoveryCacheRules.DefaultHours;

    /// <summary>
    /// Lets a short part of each track of an album be heard on its page. The parts are asked
    /// from another service than the album, by the names of the artist and of the album.
    /// </summary>
    public bool MusicPreviewsEnabled { get; init; } = true;

    /// <summary>True when titles of this kind are suggested, the main switch aside.</summary>
    public bool Discovers(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieDiscoverEnabled,
        MediaType.Serie => SerieDiscoverEnabled,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicDiscoverEnabled,
        _ => false
    };

    /// <summary>
    /// The Discover values (<see cref="MediaRequestRights.Discover"/>) of the kinds the server
    /// suggests, in their order. Empty while Discover is off.
    /// </summary>
    public List<string> SuggestedDiscoverRights()
    {
        if (!DiscoverEnabled)
            return [];

        var rights = new List<string>(3);
        if (MovieDiscoverEnabled)
            rights.Add(MediaRequestRights.MovieDiscover);
        if (SerieDiscoverEnabled)
            rights.Add(MediaRequestRights.SerieDiscover);
        if (MusicDiscoverEnabled)
            rights.Add(MediaRequestRights.MusicDiscover);
        return rights;
    }

    /// <summary>The quota of the server for this kind of title. A limit of 0 means no limit.</summary>
    public MediaRequestQuotaDto Quota(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => new MediaRequestQuotaDto { Limit = SerieQuotaLimit, Days = SerieQuotaDays },
        MediaType.MusicAlbum => new MediaRequestQuotaDto { Limit = MusicQuotaLimit, Days = MusicQuotaDays },
        MediaType.MusicArtist => new MediaRequestQuotaDto { Limit = ArtistQuotaLimit, Days = ArtistQuotaDays },
        _ => new MediaRequestQuotaDto { Limit = MovieQuotaLimit, Days = MovieQuotaDays }
    };

    /// <summary>True when titles of this kind can be asked for, the main switch aside.</summary>
    public bool Requests(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieRequestsEnabled,
        MediaType.Serie => SerieRequestsEnabled,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicRequestsEnabled,
        _ => false
    };

    /// <summary>
    /// The kinds whose requests are accepted at once for an account that has no right of its
    /// own (<see cref="MediaRequestRights.AutoApproval"/>). None by default.
    /// </summary>
    public List<string> DefaultAutoApproval() =>
        MediaRequestRights.Normalize(DefaultRequestRights.AutoApproval, MediaRequestRights.AutoApproval);

    /// <summary>The number of accounts that accepts a pending request of this kind. 0 means off.</summary>
    public int ApprovalThreshold(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieApprovalThreshold,
        MediaType.Serie => SerieApprovalThreshold,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicApprovalThreshold,
        _ => 0
    };
}

/// <summary>The bounds of an approval threshold: off, or at least two accounts.</summary>
public static class ApprovalThresholdRules
{
    public const int Off = 0;
    public const int Min = 2;
    public const int Max = 100;

    public static bool IsValid(int threshold) => threshold == Off || threshold is >= Min and <= Max;
}

public static class DiscoveryCacheRules
{
    public const int DefaultHours = 12;

    /// <summary>From one hour to one week.</summary>
    public static IReadOnlyList<int> Choices { get; } = [1, 6, 12, 24, 72, 168];

    /// <summary>A duration that is not one of the choices counts as the default.</summary>
    public static int Normalize(int hours) => Choices.Contains(hours) ? hours : DefaultHours;
}

/// <summary>Connection to one service that fetches titles, such as a Radarr or a Sonarr instance.</summary>
public sealed record MediaServiceDto
{
    /// <summary>Short stable name, stored on the requests the service took. See <see cref="MediaServiceKinds.NewId"/>.</summary>
    public string Id { get; init; } = "";

    /// <summary>One of <see cref="MediaServiceKinds"/>.</summary>
    public string Kind { get; init; } = "";

    /// <summary>What the administrator calls it.</summary>
    public string Name { get; init; } = "";
    public string BaseUrl { get; init; } = "";

    /// <summary>
    /// The key, when an administrator types one. The server never sends it back: what it
    /// returns is empty, and <see cref="HasApiKey"/> says a key is kept. Sent back empty, the
    /// kept key stays, as long as the address did not change.
    /// </summary>
    public string ApiKey { get; init; } = "";

    /// <summary>The server keeps a key for this service.</summary>
    public bool HasApiKey { get; init; }
}

/// <summary>What a driver is given to add a title: the destination of a library, with the profile a request chose.</summary>
public sealed record MediaServiceRouteDto
{
    /// <summary>Id of a <see cref="MediaServiceDto"/>.</summary>
    public string? ServiceId { get; init; }
    public int QualityProfileId { get; init; }
    public string RootFolderPath { get; init; } = "";

    /// <summary>Only for a kind of service that has metadata profiles (<see cref="MediaServiceKinds.NeedsMetadataProfile"/>).</summary>
    public int MetadataProfileId { get; init; }

    /// <summary>Only for Sonarr: one of <see cref="SonarrSeriesTypes"/>. Null adds a series as standard.</summary>
    public string? SeriesType { get; init; }
}

/// <summary>How Sonarr numbers the episodes of a series it adds. It comes from the library, never from the requester.</summary>
public static class SonarrSeriesTypes
{
    public const string Standard = "standard";
    public const string Anime = "anime";
    public const string Daily = "daily";

    public static IReadOnlyList<string> All { get; } = [Standard, Anime, Daily];

    /// <summary>A known type, or <see cref="Standard"/>.</summary>
    public static string Normalize(string? seriesType) =>
        All.FirstOrDefault(t => string.Equals(t, seriesType?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Standard;
}

/// <summary>The kinds of service K7 can hand a request to.</summary>
public static class MediaServiceKinds
{
    public const string Radarr = "radarr";
    public const string Sonarr = "sonarr";
    public const string Lidarr = "lidarr";
    public const int MaxIdLength = 50;
    public const int MaxNameLength = 100;

    public static IReadOnlyList<string> All { get; } = [Radarr, Sonarr, Lidarr];

    /// <summary>The kinds of title a kind of service can fetch.</summary>
    public static bool Supports(string? kind, MediaType mediaType) => kind switch
    {
        Radarr => mediaType == MediaType.Movie,
        Sonarr => mediaType == MediaType.Serie,
        Lidarr => mediaType is MediaType.MusicAlbum or MediaType.MusicArtist,
        _ => false
    };

    /// <summary>The kind asks for a metadata profile besides the quality profile.</summary>
    public static bool NeedsMetadataProfile(string? kind) => kind == Lidarr;

    /// <summary>Product name, shown as is.</summary>
    public static string DisplayName(string? kind) => kind switch
    {
        Radarr => "Radarr",
        Sonarr => "Sonarr",
        Lidarr => "Lidarr",
        _ => kind ?? ""
    };

    /// <summary>Example address of a fresh install.</summary>
    public static string ExampleUrl(string? kind) => kind switch
    {
        Radarr => "http://radarr:7878",
        Sonarr => "http://sonarr:8989",
        Lidarr => "http://lidarr:8686",
        _ => ""
    };

    /// <summary>An id no service of <paramref name="existing"/> has: the kind, then the kind and a number.</summary>
    public static string NewId(string kind, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(kind))
            return kind;

        for (var i = 2; ; i++)
        {
            var id = $"{kind}-{i}";
            if (!taken.Contains(id))
                return id;
        }
    }

    /// <summary>Lower-case letters, digits and dashes, short enough to be stored on a request.</summary>
    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id)
        && id.Length <= MaxIdLength
        && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}

/// <summary>The card of Explore that opens Discover.</summary>
public sealed record DiscoveryCardDto
{
    /// <summary>The picture an administrator chose. Null for the automatic one.</summary>
    public Guid? PictureId { get; init; }
    public string? DominantColor { get; init; }

    /// <summary>The backdrop of the last title added that suits every audience, among those the account sees.</summary>
    public Guid? DefaultPictureId { get; init; }
    public string? DefaultDominantColor { get; init; }

    /// <summary>The color an administrator chose, as #RRGGBB. Null for the one of K7.</summary>
    public string? Color { get; init; }

    /// <summary>The text under the title. Null for the one of K7.</summary>
    public string? Description { get; init; }
}

public sealed record UpdateDiscoveryCardRequest
{
    public Guid? PictureId { get; init; }
    public string? Color { get; init; }
    public string? Description { get; init; }
}

/// <summary>What the signed-in account may use, server settings and its own restrictions combined.</summary>
public sealed record DiscoveryAvailabilityDto
{
    /// <summary>
    /// The account sees the Discover page: at least one kind of title is suggested to it, among
    /// those it may see and has not hidden (<see cref="Visibility"/>).
    /// </summary>
    public bool DiscoverEnabled { get; init; }

    /// <summary>
    /// The account may see the Discover page, whatever it chose: its settings offer to show or
    /// hide it, and to pick its kinds among <see cref="AllowedDiscoverKinds"/>.
    /// </summary>
    public bool DiscoverAllowed { get; init; }

    /// <summary>
    /// The kinds of Discover (<see cref="MediaRequestRights.Discover"/>) the account may pick:
    /// those an administrator gives it, else those the server suggests. Every kind for an
    /// administrator.
    /// </summary>
    public IReadOnlyList<string> AllowedDiscoverKinds { get; init; } = [];

    /// <summary>
    /// The kinds shown while the account chose none: every kind it may see, or for an
    /// administrator the kinds the server suggests.
    /// </summary>
    public IReadOnlyList<string> DefaultDiscoverKinds { get; init; } = [];

    /// <summary>What the account chose to see of Discover. Its default hides nothing.</summary>
    public DiscoveryVisibilityDto Visibility { get; init; } = new();

    /// <summary>The account may ask for a title of one kind at least.</summary>
    public bool RequestsEnabled { get; init; }

    /// <summary>The account may report a problem on a media of the catalog.</summary>
    public bool IssuesEnabled { get; init; }

    public bool MovieDiscoverEnabled { get; init; }
    public bool SerieDiscoverEnabled { get; init; }
    public bool MusicDiscoverEnabled { get; init; }

    /// <summary>
    /// Where the account stands against each quota that limits it, for the kinds it may ask for:
    /// movies, series (in seasons), albums, artists. Empty for an administrator, without limits,
    /// or with requests off.
    /// </summary>
    public IReadOnlyList<MediaRequestQuotaStatusDto> Quotas { get; init; } = [];

    /// <summary>
    /// Titles of this kind are suggested to the account, and their pages open. An artist and an
    /// album follow the music.
    /// </summary>
    public bool Discovers(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => MovieDiscoverEnabled,
        MediaType.Serie => SerieDiscoverEnabled,
        MediaType.MusicAlbum or MediaType.MusicArtist => MusicDiscoverEnabled,
        _ => false
    };
}

/// <summary>
/// What one account chose to see of Discover, within what it may see. Kept apart from the rows
/// of the page (<see cref="DiscoveryPreferencesDto"/>), which follow a default of the server:
/// this choice has none, its default is what an administrator gives.
/// </summary>
public sealed record DiscoveryVisibilityDto
{
    /// <summary>The account hides the Discover page.</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// The kinds of Discover (<see cref="MediaRequestRights.Discover"/>) the account hides. Null
    /// follows the default: nothing hidden, or for an administrator the kinds the server does
    /// not suggest. Kept as hidden rather than shown, so a kind an administrator gives later
    /// shows up.
    /// </summary>
    public List<string>? HiddenKinds { get; init; }

    /// <summary>True when the account follows the default: nothing of its own to keep.</summary>
    public bool IsDefault => !Hidden && HiddenKinds is null;

    /// <summary>Known kinds only, in their order; an empty list stays a choice.</summary>
    public static DiscoveryVisibilityDto Normalize(DiscoveryVisibilityDto? visibility) =>
        new()
        {
            Hidden = visibility?.Hidden ?? false,
            HiddenKinds = visibility?.HiddenKinds is { } kinds
                ? MediaRequestRights.Normalize(kinds, MediaRequestRights.Discover)
                : null
        };

    /// <summary>
    /// The kinds the account sees: those it may see (<paramref name="allowed"/>) less those it
    /// hides, or less those outside <paramref name="defaults"/> while it hides none of its own.
    /// </summary>
    public IReadOnlyList<string> Shown(IReadOnlyCollection<string> allowed, IReadOnlyCollection<string> defaults) =>
        MediaRequestRights.Discover
            .Where(kind => allowed.Contains(kind) && (HiddenKinds is { } hidden ? !hidden.Contains(kind) : defaults.Contains(kind)))
            .ToList();

    /// <summary>
    /// The choice that shows <paramref name="picked"/> among <paramref name="allowed"/>. A kind
    /// hidden while it may not be seen stays hidden for the day it is given again; a choice that
    /// shows what <paramref name="defaults"/> shows follows the default again.
    /// </summary>
    public DiscoveryVisibilityDto WithShown(
        IReadOnlyCollection<string> allowed, IReadOnlyCollection<string> defaults, IEnumerable<string> picked)
    {
        var shown = picked.ToHashSet(StringComparer.Ordinal);
        var kept = (HiddenKinds ?? []).Where(kind => !allowed.Contains(kind)).ToList();
        var hidden = MediaRequestRights.Normalize(
            kept.Concat(allowed.Where(kind => !shown.Contains(kind))), MediaRequestRights.Discover);
        var hiddenByDefault = MediaRequestRights.Normalize(
            allowed.Where(kind => !defaults.Contains(kind)), MediaRequestRights.Discover);
        var followsDefault = kept.Count == 0 && hidden.SequenceEqual(hiddenByDefault);
        return this with { HiddenKinds = followsDefault ? null : hidden };
    }
}

/// <summary>Where one account stands against the quota of one kind of title, over its sliding period.</summary>
public sealed record MediaRequestQuotaStatusDto
{
    /// <summary>Movie, Serie, MusicAlbum or MusicArtist.</summary>
    public MediaType MediaType { get; init; }

    /// <summary>What the period allows: requests, or seasons for a series.</summary>
    public int Limit { get; init; }

    /// <summary>What is left now, between 0 and <see cref="Limit"/>.</summary>
    public int Remaining { get; init; }

    /// <summary>The length of the sliding period, in days.</summary>
    public int Days { get; init; }

    /// <summary>When the oldest request still counted leaves the period and gives back what it cost. Null when none counts.</summary>
    public DateTimeOffset? NextReturnAt { get; init; }
}

/// <summary>
/// A movie, a series, an artist or an album as the metadata provider lists it, in the catalog or not.
/// </summary>
public record ExternalTitleDto
{
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }

    /// <summary>The artist of an album.</summary>
    public string? Subtitle { get; init; }

    /// <summary>For an album, one of <see cref="MusicReleaseKinds"/>.</summary>
    public string? ReleaseKind { get; init; }

    /// <summary>Identifier of the artist of an album, to open its page.</summary>
    public string? ArtistExternalId { get; init; }
    public string? PosterUrl { get; init; }
    public string? BackdropUrl { get; init; }
    public string? Overview { get; init; }

    /// <summary>Provider rating, from 0 to 10.</summary>
    public double? Rating { get; init; }

    /// <summary>The catalog media of this title, when the server has it and the account may open it.</summary>
    public Guid? CatalogMediaId { get; init; }

    /// <summary>
    /// A movie the server has as a special of a series (TheTVDB lists many anime movies among
    /// the specials), that the account may open: <see cref="CatalogMediaId"/> is then the
    /// episode. Null for anything else.
    /// </summary>
    public CatalogSpecialDto? CatalogSpecial { get; init; }

    /// <summary>
    /// Where the account stands with <see cref="CatalogMediaId"/>: progress, watched. Only the
    /// lists that show it fill it (the related movies of a series). Null otherwise.
    /// </summary>
    public K7.Shared.Dtos.Entities.UserMediaStateDto? CatalogUserState { get; init; }

    /// <summary>The title is in the default wish collection of the account.</summary>
    public bool InWishes { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }

    /// <summary>
    /// The download service (Radarr, Sonarr, Lidarr) already watches for the title on its own,
    /// without a request of K7: <see cref="RequestStatus"/> then reads as approved, and asking
    /// for it again is not offered.
    /// </summary>
    public bool InService { get; init; }

    /// <summary>The account is one of the accounts waiting for an open request of the title.</summary>
    public bool RequestedByYou { get; init; }

    /// <summary>
    /// What a menu of the card may offer the account about a request, decided by the server from
    /// the rights and the quota of the account: nothing, ask for it, add its voice to a pending
    /// request, or ask with a quota used up. Only filled in the lists of Discover.
    /// </summary>
    public ExternalTitleRequestAction RequestAction { get; init; }

    /// <summary>
    /// With <see cref="ExternalTitleRequestAction.Join"/>: the pending request the account may add
    /// its voice to. Null when a series has several, to pick on its page.
    /// </summary>
    public Guid? JoinableRequestId { get; init; }
}

/// <summary>What the menu of a card may offer about a request (see <see cref="ExternalTitleDto.RequestAction"/>).</summary>
public enum ExternalTitleRequestAction
{
    /// <summary>Nothing: no right, or requests or Discover off.</summary>
    None = 0,

    /// <summary>The account may ask for the title.</summary>
    Request = 1,

    /// <summary>Someone else asked and the request waits: the account may say it wants it too.</summary>
    Join = 2,

    /// <summary>The account could ask or add its voice, but its quota is used up.</summary>
    QuotaReached = 3,

    /// <summary>
    /// The account may request, but the title stands somewhere already: on the server, asked by
    /// the account, accepted, or watched by a service. The menu says where it stands.
    /// </summary>
    State = 4
}

public sealed record ExternalTitleDetailsDto : ExternalTitleDto
{
    public IReadOnlyList<string> Genres { get; init; } = [];
    public string? ContentRating { get; init; }
    public int? RuntimeMinutes { get; init; }
    public string? Tagline { get; init; }

    /// <summary>Trailers and teasers of the provider, to watch before the server has the title.</summary>
    public IReadOnlyList<TrailerDto> Trailers { get; init; } = [];

    /// <summary>The tracks of an album, as the provider lists them.</summary>
    public IReadOnlyList<ExternalTrackDto> Tracks { get; init; } = [];

    /// <summary>What an artist released, latest first, each with what the server knows about it.</summary>
    public IReadOnlyList<ExternalTitleDto> Releases { get; init; } = [];

    /// <summary>Who made a movie or a series and who plays in it: those behind the camera first.</summary>
    public IReadOnlyList<ExternalCreditDto> Credits { get; init; } = [];
    public MediaRequestDto? Request { get; init; }

    /// <summary>
    /// The pending requests of other accounts the account may add its voice to ("I want it
    /// too"), the earliest first: one for a title, one per set of seasons for a series. They
    /// name no account. Empty unless <see cref="ExternalTitleDto.RequestAction"/> is Join or QuotaReached.
    /// </summary>
    public IReadOnlyList<MediaRequestDto> JoinableRequests { get; init; } = [];

    /// <summary>The account may send a request for this title now.</summary>
    public bool CanRequest { get; init; }

    /// <summary>For an artist: its new releases are asked for, and the account may stop that.</summary>
    public bool CanUnfollow { get; init; }

    /// <summary>
    /// Requests left in the current quota period, seasons for a series. Null when there is no limit.
    /// </summary>
    public int? QuotaRemaining { get; init; }

    /// <summary>For a series: its seasons at the provider, specials aside, each with where it stands on the server.</summary>
    public IReadOnlyList<ExternalSeasonDto> Seasons { get; init; } = [];

    /// <summary>For a series: what asks for its seasons on its own, and who started it.</summary>
    public IReadOnlyList<SerieFollowDto> SerieFollows { get; init; } = [];

    /// <summary>
    /// The libraries this account may send the title to (see <see cref="RequestDestinationDto"/>).
    /// Empty when the kind has no library linked: the request is handled by hand.
    /// </summary>
    public IReadOnlyList<RequestDestinationDto> Destinations { get; init; } = [];

    /// <summary>The account may choose the quality profile (<see cref="MediaRequestRights.ProfileChoice"/>).</summary>
    public bool CanChooseProfile { get; init; }

    /// <summary>
    /// What the account may ask for in the family of this title, among <see cref="MediaRequestRights"/>:
    /// the page hides what is not allowed. Every value for an administrator, empty for a kind
    /// that has no choice.
    /// </summary>
    public IReadOnlyList<string> RequestRights { get; init; } = [];
}

public sealed record ExternalTrackDto
{
    public required int Position { get; init; }
    public required string Title { get; init; }
    public int? DurationSeconds { get; init; }
}

/// <summary>Someone credited on a movie or a series the server may not have.</summary>
public sealed record ExternalCreditDto
{
    public required string PersonExternalId { get; init; }
    public required string Name { get; init; }

    /// <summary>Who an actor plays. Null for someone behind the camera.</summary>
    public string? Character { get; init; }

    /// <summary>One of <see cref="ExternalCreditJobs"/> for someone behind the camera. Null for an actor.</summary>
    public string? Job { get; init; }
    public string? PictureUrl { get; init; }

    /// <summary>The person in the catalog, when the server has them.</summary>
    public Guid? CatalogPersonId { get; init; }
}

/// <summary>What someone behind the camera did, as <see cref="ExternalCreditDto.Job"/> gives it.</summary>
public static class ExternalCreditJobs
{
    public const string Director = "director";
    public const string Creator = "creator";
}

/// <summary>A person as the metadata provider describes them, with the titles they are known for.</summary>
public sealed record ExternalPersonDto
{
    public required string ExternalId { get; init; }
    public required string Name { get; init; }
    public string? PictureUrl { get; init; }
    public string? Biography { get; init; }
    public DateOnly? Birthday { get; init; }
    public DateOnly? Deathday { get; init; }
    public string? BirthPlace { get; init; }

    /// <summary>The person in the catalog, when the server has them.</summary>
    public Guid? CatalogPersonId { get; init; }

    /// <summary>Movies and series the person made or played in, most popular first, each with what the server knows about it.</summary>
    public IReadOnlyList<ExternalTitleDto> Titles { get; init; } = [];
}

/// <summary>The tracks of an album that can be heard before the server has it.</summary>
public sealed record ExternalAlbumPreviewsDto
{
    /// <summary>Name of the service the previews come from. Null when there is none.</summary>
    public string? Source { get; init; }

    public IReadOnlyList<ExternalTrackPreviewDto> Tracks { get; init; } = [];
}

public sealed record ExternalTrackPreviewDto
{
    /// <summary>The <see cref="ExternalTrackDto.Position"/> of the track.</summary>
    public required int Position { get; init; }

    /// <summary>Where the preview is played from. It stops working after a few minutes.</summary>
    public required string Url { get; init; }
}

/// <summary>What an artist releases, as a request for a whole artist chooses it.</summary>
public static class MusicReleaseKinds
{
    public const string Album = "Album";
    public const string Ep = "EP";
    public const string Single = "Single";

    /// <summary>Live albums, compilations, soundtracks and the like: asked for one by one, never with a whole artist.</summary>
    public const string Other = "Other";

    /// <summary>The kinds a request for a whole artist may include, in the order they are shown.</summary>
    public static IReadOnlyList<string> Requestable { get; } = [Album, Ep, Single];

    /// <summary>The known kinds among <paramref name="kinds"/>, each once, in order. Albums when none is named.</summary>
    public static List<string> Normalize(IEnumerable<string>? kinds)
    {
        var asked = (kinds ?? []).Where(k => k is not null).Select(k => k.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = Requestable.Where(asked.Contains).ToList();
        return kept.Count == 0 ? [Album] : kept;
    }

    public static string Join(IEnumerable<string>? kinds) => string.Join(',', Normalize(kinds));

    public static List<string> Split(string? kinds) =>
        Normalize((kinds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>
/// What a request for a whole artist or for a series asks. The fields of the other kind are
/// ignored; a movie and an album ask nothing.
/// </summary>
public sealed record MediaRequestOptions
{
    /// <summary>Among <see cref="MusicReleaseKinds.Requestable"/>. Albums when empty.</summary>
    public List<string> ReleaseKinds { get; init; } = [];

    /// <summary>Also ask for what the artist releases from now on.</summary>
    public bool FollowNewReleases { get; init; }

    /// <summary>With <see cref="FollowNewReleases"/>: leave what is already out alone.</summary>
    public bool SkipBackCatalog { get; init; }

    /// <summary>
    /// For a series: every season the server misses, and what Sonarr finds later. Also what a
    /// request for a series that names no season asks.
    /// </summary>
    public bool WholeSeries { get; init; }

    /// <summary>For a series: the numbers of the seasons asked for, when <see cref="WholeSeries"/> is off.</summary>
    public List<int> Seasons { get; init; } = [];

    /// <summary>For a series: ask for each season the provider announces from now on.</summary>
    public bool FollowUpcomingSeasons { get; init; }

    /// <summary>
    /// For a series: ask for the next season when someone nears the end of the last one the server
    /// has. Excludes <see cref="WholeSeries"/> and <see cref="FollowUpcomingSeasons"/>. Without
    /// seasons, the request asks the first season the server lacks (<see cref="MediaRequestOptionsExtensions.StartsWatching"/>).
    /// </summary>
    public bool FollowWhileWatching { get; init; }

    /// <summary>
    /// The library the title goes to, among <see cref="ExternalTitleDetailsDto.Destinations"/>.
    /// Null for the preselected one.
    /// </summary>
    public Guid? LibraryId { get; init; }

    /// <summary>
    /// The quality profile, among the profiles of the service of the library. Needs
    /// <see cref="MediaRequestRights.ProfileChoice"/>. Null for the profile of the library.
    /// </summary>
    public int? QualityProfileId { get; init; }
}

public static class MediaRequestOptionsExtensions
{
    /// <summary>
    /// A request for a series that names no season asks for the whole series, unless it follows
    /// the series as it is watched (<see cref="StartsWatching"/>).
    /// </summary>
    public static bool AsksWholeSeries(this MediaRequestOptions? options) =>
        options is null || options.WholeSeries || (options.Seasons.Count == 0 && !options.FollowWhileWatching);

    /// <summary>
    /// A request for a series that only follows it as it is watched: it names no season and asks
    /// the first one the server lacks (<see cref="SerieRequestPlan.StartSeason"/>), then the follow
    /// asks the next ones.
    /// </summary>
    public static bool StartsWatching(this MediaRequestOptions? options) =>
        options is { FollowWhileWatching: true, WholeSeries: false, Seasons.Count: 0 };
}

/// <summary>The bounds of a request for seasons.</summary>
public static class SerieSeasonRules
{
    /// <summary>Season numbers go from 1: season 0 holds the specials, which are never asked for.</summary>
    public const int MinSeason = 1;

    public const int MaxSeason = 500;

    /// <summary>The seasons one request may name.</summary>
    public const int MaxSeasons = 100;
}

/// <summary>Where a season of a series stands on the server.</summary>
public enum ExternalSeasonState
{
    /// <summary>The server has no episode of it and nobody asked for it.</summary>
    Absent = 0,

    /// <summary>An open request asks for it.</summary>
    Requested = 1,

    /// <summary>The server has some of its episodes, fewer than the provider lists.</summary>
    Partial = 2,

    /// <summary>The server has every episode the provider lists.</summary>
    Present = 3
}

/// <summary>One season of a series as the provider lists it, with where it stands on the server.</summary>
public sealed record ExternalSeasonDto
{
    public required int Number { get; init; }
    public string? Name { get; init; }

    /// <summary>The episodes the provider lists, aired or announced.</summary>
    public int EpisodeCount { get; init; }

    /// <summary>The episodes of the season the server can play.</summary>
    public int AvailableEpisodeCount { get; init; }
    public int? Year { get; init; }
    public string? PosterUrl { get; init; }
    public ExternalSeasonState State { get; init; }

    /// <summary>A request may ask for it: nothing of it is on the server and no open request asks for it.</summary>
    public bool CanRequest => State == ExternalSeasonState.Absent;
}

/// <summary>One follow of a series. A series has at most one of each kind, whoever started it.</summary>
public sealed record SerieFollowDto
{
    public required Guid Id { get; init; }
    public required SerieFollowKind Kind { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public string? PosterUrl { get; init; }

    /// <summary>The account that started it: the requests it makes are in its name.</summary>
    /// <summary>
    /// Who follows. Only an administrator reads the account of another member: anybody else gets
    /// <see cref="Guid.Empty"/> and no name for a follow that is not theirs.
    /// </summary>
    public required Guid UserId { get; init; }
    public string? UserName { get; init; }

    /// <summary>The follow is the one of the account that reads it.</summary>
    public bool IsOwn { get; init; }

    /// <summary>An administrator accepted it, or the server accepts the requests of its author on its own.</summary>
    public bool IsActive { get; init; }
    public DateTimeOffset Created { get; init; }

    /// <summary>The signed-in account may stop it: its author or an administrator.</summary>
    public bool CanStop { get; init; }
}

/// <summary>What the follow of a series starts, when no season needs to be asked for with it.</summary>
public sealed record SerieFollowRequest
{
    public bool FollowUpcomingSeasons { get; init; }
    public bool FollowWhileWatching { get; init; }
}

/// <summary>
/// What the request dialog of a series in the catalog needs: its seasons at the provider, where
/// each stands, the follows, and what the account may ask.
/// </summary>
public sealed record SerieRequestOptionsDto
{
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<ExternalSeasonDto> Seasons { get; init; } = [];
    public IReadOnlyList<SerieFollowDto> Follows { get; init; } = [];

    /// <summary>Among <see cref="MediaRequestRights.Series"/>.</summary>
    public IReadOnlyList<string> RequestRights { get; init; } = [];

    /// <summary>Seasons left in the current quota period. Null when there is no limit.</summary>
    public int? QuotaRemaining { get; init; }

    /// <summary>The account may ask for series at all.</summary>
    public bool CanRequest { get; init; }

    /// <summary>The libraries the requested seasons may go to (see <see cref="ExternalTitleDetailsDto.Destinations"/>).</summary>
    public IReadOnlyList<RequestDestinationDto> Destinations { get; init; } = [];

    /// <summary>The account may choose the quality profile (<see cref="MediaRequestRights.ProfileChoice"/>).</summary>
    public bool CanChooseProfile { get; init; }
}

/// <summary>One carousel of the discovery page: titles that share one reason to be proposed.</summary>
public sealed record DiscoveryRowDto
{
    /// <summary>One of <see cref="DiscoveryRowKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>What the reason is about: a title the account watched, a person, a genre.</summary>
    public string? Subject { get; init; }

    public IReadOnlyList<ExternalTitleDto> Items { get; init; } = [];

    /// <summary>
    /// The genres of a <see cref="DiscoveryRowKinds.GenreShortcuts"/> row, each a way into the
    /// Browse view of the kind of the tab. Empty for the other rows, which hold titles.
    /// </summary>
    public IReadOnlyList<ExternalGenreDto> Genres { get; init; } = [];
}

public static class DiscoveryRowKinds
{
    /// <summary>
    /// A row of genres, no title: each card opens the Browse view filtered on its genre. The
    /// genres the account watched or listened to lately come first. Movies, series and music
    /// all have it.
    /// </summary>
    public const string GenreShortcuts = "GenreShortcuts";

    public const string BecauseYouWatched = "BecauseYouWatched";
    public const string MoreFromPerson = "MoreFromPerson";
    public const string BecauseYouLike = "BecauseYouLike";
    public const string Trending = "Trending";
    public const string Upcoming = "Upcoming";
    public const string Trakt = "Trakt";

    /// <summary>What the artists the account listens to released lately.</summary>
    public const string MusicFromYourArtists = "MusicFromYourArtists";

    /// <summary>Artists close to one the account listens to. The subject is that artist.</summary>
    public const string MusicSimilarArtists = "MusicSimilarArtists";

    /// <summary>Albums the server misses from artists the account listens to and the server has several albums of.</summary>
    public const string MusicGaps = "MusicGaps";

    public const string MusicNewReleases = "MusicNewReleases";
    public const string MusicTrendingAlbums = "MusicTrendingAlbums";
    public const string MusicTrendingArtists = "MusicTrendingArtists";

    /// <summary>
    /// The rows of artists and albums, in the order the page shows them when nothing was chosen:
    /// the genres, the general rows, then the rows about the account.
    /// </summary>
    public static IReadOnlyList<string> Music { get; } =
    [
        GenreShortcuts,
        MusicNewReleases,
        MusicTrendingAlbums,
        MusicTrendingArtists,
        MusicFromYourArtists,
        MusicSimilarArtists,
        MusicGaps
    ];

    /// <summary>A kind of row of the music tab. <see cref="GenreShortcuts"/> is one, and a video kind too.</summary>
    public static bool IsMusic(string? kind) => kind is not null && Music.Contains(kind);

    /// <summary>
    /// A kind whose rows start from what the account watched, likes, follows or listens to. The
    /// other kinds are general: the same lists for everybody (<see cref="GenreShortcuts"/> is
    /// neither, it leads to the Browse view). The personal kinds next to each other in the chosen
    /// order show their rows in turn, so that one reason does not fill the page.
    /// </summary>
    public static bool IsPersonal(string? kind) =>
        kind is BecauseYouWatched or MoreFromPerson or BecauseYouLike
            or MusicFromYourArtists or MusicSimilarArtists or MusicGaps;
}

/// <summary>What the Browse view of Discover asks: one kind of title, narrowed and ordered.</summary>
public sealed record ExternalBrowseRequest
{
    /// <summary>
    /// Movies, series or albums (<see cref="MediaType.MusicAlbum"/>). Each kind has its own list
    /// and its own genres; albums come from the music provider.
    /// </summary>
    public MediaType MediaType { get; init; } = MediaType.Movie;

    /// <summary>Identifier of a genre of the provider, from the genres of the same kind of title.</summary>
    public string? GenreId { get; init; }

    /// <summary>Movies and series only: albums have no upcoming list.</summary>
    public ExternalBrowsePeriod Period { get; init; }

    /// <summary>Year of release of a movie or a series. Null for every year.</summary>
    public int? Year { get; init; }

    /// <summary>Albums only: one of <see cref="MusicReleaseKinds.Requestable"/>. Null for the three.</summary>
    public string? ReleaseKind { get; init; }

    /// <summary>Albums only: the first year of a decade of release, 1990 for the nineties. Null for every decade.</summary>
    public int? Decade { get; init; }

    public ExternalBrowseSort Sort { get; init; }

    /// <summary>Highest first when true, which is what a visitor expects by default.</summary>
    public bool Descending { get; init; } = true;

    /// <summary>From 1.</summary>
    public int Page { get; init; } = 1;
}

public enum ExternalBrowsePeriod
{
    Any = 0,
    Upcoming = 1,
    Released = 2
}

public enum ExternalBrowseSort
{
    Popularity = 0,
    Rating = 1,
    ReleaseDate = 2
}

public static class ExternalBrowseRules
{
    /// <summary>The provider does not serve pages after this one.</summary>
    public const int MaxPage = 500;

    /// <summary>
    /// The last page of albums. The music provider answers five hundred results of a search
    /// at most, whatever it counts: five pages of a hundred, and a refusal beyond.
    /// </summary>
    public const int MaxMusicPage = 5;

    public const int MinYear = 1900;

    /// <summary>The first decade the decade filter of the albums offers.</summary>
    public const int MinDecade = 1920;

    /// <summary>The last year the year filter offers, counted from the current one.</summary>
    public const int YearsAhead = 2;

    /// <summary>Movies, series and albums are the kinds the Browse view lists.</summary>
    public static bool IsBrowsable(MediaType mediaType) =>
        mediaType is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum;

    /// <summary>The last page served for one kind of title.</summary>
    public static int MaxPageOf(MediaType mediaType) => mediaType == MediaType.MusicAlbum ? MaxMusicPage : MaxPage;

    /// <summary>The decade of a year: 1990 for 1994.</summary>
    public static int DecadeOf(int year) => year - (year % 10);
}

/// <summary>One page of the Browse view.</summary>
public sealed record ExternalBrowsePageDto
{
    public IReadOnlyList<ExternalTitleDto> Items { get; init; } = [];
    public int Page { get; init; } = 1;

    /// <summary>The provider has a page after this one.</summary>
    public bool HasMore { get; init; }

    /// <summary>Titles of the provider page left out for this account: restricted, or hidden by its choices.</summary>
    public int Hidden { get; init; }
}

public sealed record ExternalGenreDto
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>
/// Which rows the Discover page shows, in the order they are listed, and which titles its
/// suggestions and its Browse view keep.
/// </summary>
public sealed class DiscoveryPreferencesDto
{
    /// <summary>The rows of the movies tab: the kinds of <see cref="DiscoveryPreferencesRules.VideoKinds"/>.</summary>
    public List<DiscoveryRowPreferenceDto> MovieRows { get; set; } = [];

    /// <summary>The rows of the series tab: the same kinds as the movies, with their own order and switches.</summary>
    public List<DiscoveryRowPreferenceDto> SerieRows { get; set; } = [];

    /// <summary>The rows of the music tab: the kinds of <see cref="DiscoveryRowKinds.Music"/>.</summary>
    public List<DiscoveryRowPreferenceDto> MusicRows { get; set; } = [];

    /// <summary>
    /// Original languages (ISO 639-1) the suggestions and the Browse view keep. Empty for every
    /// language. The search and the rows about a person are not narrowed.
    /// </summary>
    public List<string> Languages { get; set; } = [];

    /// <summary>
    /// Country (ISO 3166-1) whose release dates say whether a movie is out or upcoming. Null for
    /// the first release anywhere.
    /// </summary>
    public string? Region { get; set; }

    /// <summary>Leaves the titles the server has out of the Browse view. The rows never show them.</summary>
    public bool HideAvailable { get; set; }

    /// <summary>Leaves the titles someone already requested out of the rows and of the Browse view.</summary>
    public bool HideRequested { get; set; }

    /// <summary>A "see all" link beside the title of the rows the Browse view can list in full.</summary>
    public bool ShowSeeAll { get; set; }
}

public sealed class DiscoveryRowPreferenceDto
{
    /// <summary>One of <see cref="DiscoveryRowKinds"/>.</summary>
    public string Kind { get; set; } = "";

    public bool Enabled { get; set; } = true;
}

public static class DiscoveryPreferencesRules
{
    public const int MaxLanguages = 30;

    /// <summary>
    /// The rows of movies and of series, in the order a tab shows them when nothing was chosen:
    /// the genres, the general rows, then the rows about the account.
    /// </summary>
    public static IReadOnlyList<string> VideoKinds { get; } =
    [
        DiscoveryRowKinds.GenreShortcuts,
        DiscoveryRowKinds.Trending,
        DiscoveryRowKinds.Upcoming,
        DiscoveryRowKinds.Trakt,
        DiscoveryRowKinds.BecauseYouWatched,
        DiscoveryRowKinds.MoreFromPerson,
        DiscoveryRowKinds.BecauseYouLike
    ];

    /// <summary>Every kind of row once, video then music. <see cref="DiscoveryRowKinds.GenreShortcuts"/> belongs to both.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [.. VideoKinds, .. DiscoveryRowKinds.Music.Except(VideoKinds)];

    /// <summary>
    /// The kinds of row of one kind of media: movies and series have the video kinds, an artist
    /// or an album the music kinds.
    /// </summary>
    public static IReadOnlyList<string> KindsOf(MediaType mediaType) =>
        mediaType is MediaType.MusicAlbum or MediaType.MusicArtist ? DiscoveryRowKinds.Music : VideoKinds;

    /// <summary>The rows chosen for one kind of media (see <see cref="KindsOf"/>).</summary>
    public static List<DiscoveryRowPreferenceDto> RowsOf(DiscoveryPreferencesDto preferences, MediaType mediaType) =>
        mediaType switch
        {
            MediaType.Serie => preferences.SerieRows,
            MediaType.MusicAlbum or MediaType.MusicArtist => preferences.MusicRows,
            _ => preferences.MovieRows
        };

    /// <summary>
    /// The same choices with every kind listed once in each list: an unknown kind is dropped,
    /// and a kind the choices do not name comes last, shown. Nothing chosen gives the built-in
    /// order.
    /// </summary>
    public static DiscoveryPreferencesDto Normalize(DiscoveryPreferencesDto? preferences) =>
        new()
        {
            MovieRows = NormalizeRows(preferences?.MovieRows, VideoKinds),
            SerieRows = NormalizeRows(preferences?.SerieRows, VideoKinds),
            MusicRows = NormalizeRows(preferences?.MusicRows, DiscoveryRowKinds.Music),
            Languages = NormalizeLanguages(preferences?.Languages),
            Region = NormalizeRegion(preferences?.Region),
            HideAvailable = preferences?.HideAvailable ?? false,
            HideRequested = preferences?.HideRequested ?? false,
            ShowSeeAll = preferences?.ShowSeeAll ?? false
        };

    /// <summary>True when the choices show every kind in the built-in order and narrow nothing.</summary>
    public static bool IsBuiltIn(DiscoveryPreferencesDto? preferences)
    {
        var normalized = Normalize(preferences);
        return IsBuiltIn(normalized.MovieRows, VideoKinds)
            && IsBuiltIn(normalized.SerieRows, VideoKinds)
            && IsBuiltIn(normalized.MusicRows, DiscoveryRowKinds.Music)
            && normalized.Languages.Count == 0
            && normalized.Region is null
            && !normalized.HideAvailable
            && !normalized.HideRequested
            && !normalized.ShowSeeAll;
    }

    private static bool IsBuiltIn(List<DiscoveryRowPreferenceDto> rows, IReadOnlyList<string> kinds) =>
        rows.All(r => r.Enabled) && rows.Select(r => r.Kind).SequenceEqual(kinds);

    private static List<DiscoveryRowPreferenceDto> NormalizeRows(
        IEnumerable<DiscoveryRowPreferenceDto?>? source, IReadOnlyList<string> kinds)
    {
        var rows = new List<DiscoveryRowPreferenceDto>(kinds.Count);
        foreach (var row in source ?? [])
        {
            if (row is not null && kinds.Contains(row.Kind) && rows.All(r => r.Kind != row.Kind))
                rows.Add(new DiscoveryRowPreferenceDto { Kind = row.Kind, Enabled = row.Enabled });
        }

        // A kind the choices do not name is shown, last, in the built-in order.
        foreach (var kind in kinds.Where(kind => rows.All(r => r.Kind != kind)))
            rows.Add(new DiscoveryRowPreferenceDto { Kind = kind });

        return rows;
    }

    /// <summary>Two or three letter codes in lower case, each once. Anything else is dropped.</summary>
    public static List<string> NormalizeLanguages(IEnumerable<string>? languages) =>
        (languages ?? [])
            .Where(l => l is not null)
            .Select(l => l.Trim().ToLowerInvariant())
            .Where(l => l.Length is 2 or 3 && l.All(c => c is >= 'a' and <= 'z'))
            .Distinct()
            .Take(MaxLanguages)
            .ToList();

    /// <summary>A two letter code in upper case, or null.</summary>
    public static string? NormalizeRegion(string? region)
    {
        var code = region?.Trim().ToUpperInvariant();
        return code is { Length: 2 } && code.All(c => c is >= 'A' and <= 'Z') ? code : null;
    }
}

public sealed record MediaRequestDto
{
    public required Guid Id { get; init; }
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }

    /// <summary>The artist of an album.</summary>
    public string? Subtitle { get; init; }

    /// <summary>For an album, one of <see cref="MusicReleaseKinds"/>.</summary>
    public string? ReleaseKind { get; init; }

    /// <summary>For a whole artist: the kinds of release asked for.</summary>
    public IReadOnlyList<string> ReleaseKinds { get; init; } = [];

    /// <summary>For a whole artist: what it releases from now on is asked for too.</summary>
    public bool FollowNewReleases { get; init; }

    /// <summary>For a whole artist: what is already out was left alone.</summary>
    public bool SkipBackCatalog { get; init; }

    /// <summary>For a whole artist: the request was accepted and its new releases are asked for.</summary>
    public bool IsFollowing =>
        FollowNewReleases && Status is MediaRequestStatus.Approved or MediaRequestStatus.Available or MediaRequestStatus.Failed;

    /// <summary>For a whole artist: the albums the request asked for.</summary>
    public int AlbumCount { get; init; }

    /// <summary>For a whole artist: the ones among them the server has now.</summary>
    public int AvailableAlbumCount { get; init; }

    /// <summary>For a series: the seasons asked for. Empty for a request made before seasons could be chosen.</summary>
    public IReadOnlyList<int> Seasons { get; init; } = [];

    /// <summary>For a series: the whole series was asked for, or the request predates the choice of seasons.</summary>
    public bool WholeSeries { get; init; }

    /// <summary>A follow asked for it, in the name of the account that started the follow.</summary>
    public bool FromFollow { get; init; }

    public required MediaRequestStatus Status { get; init; }
    /// <summary>
    /// Who asked. Only an administrator reads the account of another member: anybody else gets
    /// <see cref="Guid.Empty"/> and no name for a request that is not theirs.
    /// </summary>
    public required Guid RequestedByUserId { get; init; }
    public string? RequestedByName { get; init; }

    /// <summary>The account that reads it waits for the request: its author, or one that added its voice.</summary>
    public bool IsOwn { get; init; }

    /// <summary>How many accounts wait for the request, its author included.</summary>
    public int RequesterCount { get; init; } = 1;

    /// <summary>The accounts waiting for the request, the earliest first. For the administrators only: empty for anybody else.</summary>
    public IReadOnlyList<MediaRequestRequesterDto> Requesters { get; init; } = [];
    public required DateTimeOffset Created { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>What accepted the request, for the administrators. Null while it waits or when nobody kept it.</summary>
    public MediaRequestApproval? Approval { get; init; }

    /// <summary>For the administrators: the account that decided, or whose voice accepted it.</summary>
    public string? DecidedByName { get; init; }
    public string? DeclineReason { get; init; }
    public string? FailureReason { get; init; }

    /// <summary>Name of the service the request was handed to, when there is one.</summary>
    public string? Fulfiller { get; init; }

    public Guid? CatalogMediaId { get; init; }
    public MediaRequestProgressDto? Progress { get; init; }

    /// <summary>The library the title goes to, chosen when it was asked. Null: handled by hand, or asked before destinations.</summary>
    public Guid? DestinationLibraryId { get; init; }

    /// <summary>The name of <see cref="DestinationLibraryId"/>.</summary>
    public string? DestinationLibraryTitle { get; init; }

    /// <summary>The quality profile kept with the request, and its name at that time.</summary>
    public int? QualityProfileId { get; init; }

    public string? QualityProfileName { get; init; }

    /// <summary>
    /// For the administrators: the library of the request lost its destination since. No service
    /// takes it: approved, it waits until that library has a destination again, or until an
    /// administrator approves it to another library.
    /// </summary>
    public bool DestinationMissing { get; init; }

    /// <summary>
    /// For the administrators: the movie asked for is already on the server, as a special of a
    /// series. <see cref="CatalogSpecialDto.RequesterCanOpen"/> says whether its author may open it.
    /// </summary>
    public CatalogSpecialDto? CatalogSpecial { get; init; }
}

/// <summary>A movie the server has as a special of one of its series.</summary>
public sealed record CatalogSpecialDto
{
    public Guid EpisodeId { get; init; }
    public Guid SerieId { get; init; }
    public string? SerieTitle { get; init; }
    public int SeasonNumber { get; init; }
    public int EpisodeNumber { get; init; }

    /// <summary>
    /// For an administrator reading a request: the author of the request may open the special.
    /// A request is offered when the author may not: the administrator decides whether to open
    /// the series to them or to bring the movie anyway.
    /// </summary>
    public bool? RequesterCanOpen { get; init; }
}

/// <summary>One account waiting for a request, as the administrators read it.</summary>
public sealed record MediaRequestRequesterDto
{
    public required Guid UserId { get; init; }
    public string? Name { get; init; }
    public DateTimeOffset JoinedAt { get; init; }
}

/// <summary>What an administrator may change when approving a request still waiting: its library and its profile.</summary>
public sealed record ApproveMediaRequestRequest
{
    /// <summary>A linked library of the kind of the request. Null keeps the one of the request.</summary>
    public Guid? LibraryId { get; init; }

    /// <summary>A profile of the service of the library. Null keeps the one of the request, or takes the one of a new library.</summary>
    public int? QualityProfileId { get; init; }
}

public sealed record MediaRequestProgressDto
{
    /// <summary>One of <see cref="MediaRequestProgressStates"/>.</summary>
    public required string State { get; init; }

    /// <summary>From 0 to 100. Null when the service gives no figure.</summary>
    public double? Percent { get; init; }

    public DateTimeOffset? EstimatedCompletion { get; init; }

    /// <summary>For a series: the seasons the request asks for (every season the service follows for the whole series), each on its own.</summary>
    public IReadOnlyList<MediaRequestSeasonProgressDto> Seasons { get; init; } = [];
}

/// <summary>Where one season of a requested series stands at the service.</summary>
public sealed record MediaRequestSeasonProgressDto
{
    public required int SeasonNumber { get; init; }

    /// <summary>The episodes the service expects: aired, or already there.</summary>
    public int EpisodeCount { get; init; }

    /// <summary>The episodes it has.</summary>
    public int EpisodeFileCount { get; init; }

    /// <summary>The episodes in its download queue.</summary>
    public int DownloadingCount { get; init; }

    /// <summary>One of <see cref="MediaRequestProgressStates"/>.</summary>
    public required string State { get; init; }

    /// <summary>The share of the season there, from 0 to 100, the episodes being downloaded counted for their part.</summary>
    public double? Percent { get; init; }

    public DateTimeOffset? EstimatedCompletion { get; init; }
}

/// <summary>
/// Where the service that fetches a title stands. A client that meets a state it does not know
/// shows it as <see cref="Searching"/>.
/// </summary>
public static class MediaRequestProgressStates
{
    /// <summary>The service runs a search for the title now.</summary>
    public const string Searching = "Searching";

    /// <summary>
    /// The service watches for the title, but nothing is downloading and no search runs: the
    /// last search found nothing, and the service will pick a release up when one appears.
    /// </summary>
    public const string Waiting = "Waiting";

    /// <summary>A release was sent to the download client, which has not started it yet.</summary>
    public const string Queued = "Queued";

    public const string Downloading = "Downloading";

    /// <summary>The download client holds the download paused.</summary>
    public const string Paused = "Paused";

    /// <summary>The download stalled, failed or cannot be imported: the service needs a hand.</summary>
    public const string Warning = "Warning";

    /// <summary>The download is done and the service moves it into its library.</summary>
    public const string Importing = "Importing";

    /// <summary>The service has the file: K7 adds it to its catalog at its next look at the library.</summary>
    public const string Imported = "Imported";
}

/// <summary>Everything an administrator needs to decide what to add to the server.</summary>
public sealed record AdminMediaRequestsDto
{
    /// <summary>Requests are on on the server. When off, the list still shows what exists and the demand of the wishes.</summary>
    public bool RequestsEnabled { get; init; }

    public IReadOnlyList<MediaRequestDto> Requests { get; init; } = [];

    /// <summary>There are older requests than the ones listed: the list stops at the latest ones.</summary>
    public bool RequestsTruncated { get; init; }

    /// <summary>Titles kept in wish collections that the server does not have, most wanted first.</summary>
    public IReadOnlyList<WishDemandDto> Demand { get; init; } = [];

    /// <summary>Problem reports are on on the server. When off, the problems already sent are still listed.</summary>
    public bool IssuesEnabled { get; init; }

    /// <summary>The follows of series, waiting ones first.</summary>
    public IReadOnlyList<SerieFollowDto> SerieFollows { get; init; } = [];

    /// <summary>The problems users reported, latest first: listed with the requests, apart from them.</summary>
    public IReadOnlyList<MediaIssueDto> Issues { get; init; } = [];
}

/// <summary>A title the server does not have, kept in the wish collections of <see cref="UserCount"/> accounts.</summary>
public sealed record WishDemandDto
{
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }
    public string? PosterUrl { get; init; }
    public string? Subtitle { get; init; }
    public required int UserCount { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }
}

public sealed record DeclineMediaRequestRequest
{
    public string? Reason { get; init; }
}

/// <summary>What a Radarr, Sonarr or Lidarr instance offers, read with the address and key being edited.</summary>
public sealed record ArrConnectionRequest
{
    public string BaseUrl { get; init; } = "";

    /// <summary>The key being typed. Empty when the form has none: <see cref="ServiceId"/> then names whose key to use.</summary>
    public string ApiKey { get; init; } = "";

    /// <summary>One of <see cref="MediaServiceKinds"/>. The kinds do not all speak the same version of the API.</summary>
    public string Kind { get; init; } = "";

    /// <summary>A saved service: the server uses the key it keeps for it, when the address is still the saved one.</summary>
    public string? ServiceId { get; init; }
}

public sealed record ArrConnectionResultDto
{
    public required bool Success { get; init; }
    public string? Error { get; init; }
    public string? Version { get; init; }
    public IReadOnlyList<ArrQualityProfileDto> QualityProfiles { get; init; } = [];
    public IReadOnlyList<string> RootFolders { get; init; } = [];

    /// <summary>Empty for a kind of service without metadata profiles.</summary>
    public IReadOnlyList<ArrQualityProfileDto> MetadataProfiles { get; init; } = [];
}

public sealed record ArrQualityProfileDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>Why the server refused a request. Sent as the detail of the problem it answers with.</summary>
public static class MediaRequestErrorCodes
{
    public const string AlreadyInCatalog = "AlreadyInCatalog";
    public const string AlreadyRequested = "AlreadyRequested";
    public const string QuotaExceeded = "QuotaExceeded";

    /// <summary>
    /// The rights of the account do not cover this kind of title (see <see cref="MediaRequestRights"/>):
    /// a movie, an album, the discography of an artist, seasons of a series.
    /// </summary>
    public const string NotAllowed = "NotAllowed";

    /// <summary>The rights of the account cover seasons of a series, not the whole series.</summary>
    public const string NotAllowedWholeSerie = "NotAllowedWholeSerie";

    /// <summary>The rights of the account do not cover following a series or what an artist releases.</summary>
    public const string NotAllowedFollow = "NotAllowedFollow";

    /// <summary>The account may not choose the quality profile of its requests.</summary>
    public const string NotAllowedProfile = "NotAllowedProfile";

    /// <summary>
    /// The rights of the account do not cover this kind of release (an album, an EP, a single:
    /// <see cref="MediaRequestRights.MusicReleaseKindRights"/>), or none of the kinds an artist was asked with.
    /// </summary>
    public const string NotAllowedReleaseKind = "NotAllowedReleaseKind";

    /// <summary>
    /// Requests are off for this kind of title for the account: on the server, by its
    /// capability, or under a restriction profile. Sent with a 403.
    /// </summary>
    public const string RequestsOff = "RequestsOff";

    /// <summary>
    /// Discover is off for this kind of title for the account (on the server, by its capability
    /// or hidden from it), and a new request starts from Discover. Sent with a 403.
    /// </summary>
    public const string DiscoverOff = "DiscoverOff";

    /// <summary>The age restriction of the account keeps this title out. Sent with a 403.</summary>
    public const string Restricted = "Restricted";

    /// <summary>The code that refuses a request missing <paramref name="right"/> (a value of <see cref="MediaRequestRights"/>).</summary>
    public static string NotAllowedFor(string right) => right switch
    {
        MediaRequestRights.SerieWhole => NotAllowedWholeSerie,
        MediaRequestRights.SerieUpcoming or MediaRequestRights.SerieWatching or MediaRequestRights.MusicFollow => NotAllowedFollow,
        MediaRequestRights.ProfileChoice => NotAllowedProfile,
        MediaRequestRights.MusicKindAlbum or MediaRequestRights.MusicKindEp or MediaRequestRights.MusicKindSingle => NotAllowedReleaseKind,
        _ => NotAllowed
    };

    /// <summary>The library asked is not one this account may send this title to.</summary>
    public const string DestinationNotAvailable = "DestinationNotAvailable";

    /// <summary>The quality profile asked is not one the service of the library lists.</summary>
    public const string ProfileNotAvailable = "ProfileNotAvailable";

    /// <summary>The request no longer waits: a voice can only be added to a pending request.</summary>
    public const string NotPending = "NotPending";
}
