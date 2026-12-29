using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Shared.Interfaces;

/// <summary>
/// Titles the server does not have: the Discover page and the requests of the
/// signed-in account, and what an administrator does with them.
/// </summary>
public interface IDiscoveryService
{
    /// <summary>What the signed-in account may use. Everything is off when the call fails.</summary>
    Task<DiscoveryAvailabilityDto> GetDiscoveryAvailabilityAsync(CancellationToken cancellationToken = default);

    /// <summary>How the card of Explore that opens Discover looks.</summary>
    Task<DiscoveryCardDto> GetDiscoveryCardAsync(CancellationToken cancellationToken = default);

    /// <summary>For an administrator. Null puts the picture, the color or the text back to the automatic one.</summary>
    Task UpdateDiscoveryCardAsync(UpdateDiscoveryCardRequest card, CancellationToken cancellationToken = default);

    /// <summary>Imports a picture for the card, and gives the id to save it with.</summary>
    Task<Guid> UploadDiscoveryCardPictureAsync(Stream stream, string fileName, CancellationToken cancellationToken = default);

    /// <summary>The rows of one tab of the Discover page: movies or series, each row of that kind only.</summary>
    Task<IReadOnlyList<DiscoveryRowDto>> GetDiscoveryRowsAsync(MediaType mediaType, CancellationToken cancellationToken = default);

    /// <summary>The rows of artists and albums. Slower than the others: asked apart, after them.</summary>
    Task<IReadOnlyList<DiscoveryRowDto>> GetMusicDiscoveryRowsAsync(CancellationToken cancellationToken = default);

    /// <summary>The rows the signed-in account sees: its own choice, or the default of the server.</summary>
    Task<DiscoveryPreferencesDto> GetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default);

    Task UpdateDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default);

    /// <summary>Forgets the choice of the account, which follows the default of the server again.</summary>
    Task ResetDiscoveryPreferencesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps what the account chose to see of Discover. It is read with the availability
    /// (<see cref="DiscoveryAvailabilityDto.Visibility"/>).
    /// </summary>
    Task UpdateDiscoveryVisibilityAsync(DiscoveryVisibilityDto visibility, CancellationToken cancellationToken = default);

    /// <summary>Forgets what the account chose to see of Discover: it sees what it is given again.</summary>
    Task ResetDiscoveryVisibilityAsync(CancellationToken cancellationToken = default);

    /// <summary>The rows an account sees when it chose nothing.</summary>
    Task<DiscoveryPreferencesDto> GetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default);

    Task UpdateDefaultDiscoveryPreferencesAsync(DiscoveryPreferencesDto preferences, CancellationToken cancellationToken = default);

    Task ResetDefaultDiscoveryPreferencesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalTitleDto>> SearchExternalTitlesAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>Artists and albums of the music provider, the ones the server has included.</summary>
    Task<IReadOnlyList<ExternalTitleDto>> SearchExternalMusicAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>One page of the movies or of the series of the provider, the ones the server has included.</summary>
    Task<ExternalBrowsePageDto> BrowseExternalTitlesAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default);

    /// <summary>The genres of the movies or of the series at the provider.</summary>
    Task<IReadOnlyList<ExternalGenreDto>> GetExternalGenresAsync(MediaType mediaType, CancellationToken cancellationToken = default);

    /// <summary>Null when the provider does not know the title or the account may not see it.</summary>
    Task<ExternalTitleDetailsDto?> GetExternalTitleAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The movies of a series of the catalog, as TheTVDB lists them among its specials, each with
    /// where it stands for the account. Empty when the series has none or the account may not see them.
    /// </summary>
    Task<IReadOnlyList<ExternalTitleDto>> GetSerieLinkedMoviesAsync(Guid serieId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A person at the provider of the movies and the series, with the titles they are known
    /// for. Null when the provider does not know them or the account may not see them.
    /// </summary>
    Task<ExternalPersonDto?> GetExternalPersonAsync(string externalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The tracks of an album that can be heard before the server has it. Empty when there is
    /// none. The addresses stop working after a few minutes: ask again before playing an old one.
    /// </summary>
    Task<ExternalAlbumPreviewsDto> GetAlbumPreviewsAsync(string externalId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MediaRequestDto>> GetMyMediaRequestsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of the requests and the problems of the account. A server that has no such page answers with
    /// the whole list, <see cref="MediaRequestsPageDto.FilteredByServer"/> being false: see <see cref="MediaRequestList"/>.
    /// </summary>
    Task<MediaRequestsPageDto> GetMyMediaRequestsPageAsync(
        MediaRequestsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// How many requests of the account were refused, failed or arrived since it last opened
    /// "My requests": the number on its avatar.
    /// </summary>
    Task<MediaRequestNewsDto> GetMyMediaRequestNewsAsync(CancellationToken cancellationToken = default);

    /// <summary>The account opened "My requests": the number clears, on every device.</summary>
    Task MarkMyMediaRequestsSeenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// How far the download of one request is, read again while the request is shown. Null when
    /// the request is not handed over or its service cannot tell.
    /// </summary>
    Task<MediaRequestProgressDto?> GetMediaRequestProgressAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Asks for a title. On a refusal the result carries the code the server gave and no request.</summary>
    Task<MediaRequestResult> CreateMediaRequestAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The quality profiles the account may choose for a library (advanced right). Null when
    /// the account may not choose or the library is not offered to it.
    /// </summary>
    Task<DestinationProfilesDto?> GetDestinationProfilesAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Asks for a movie or an album with options: the library it goes to.</summary>
    Task<MediaRequestResult> CreateMediaRequestAsync(
        MediaType mediaType, string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the voice of the account to a pending request of another account ("I want it too").
    /// On a refusal the result carries the code the server gave and no request.
    /// </summary>
    Task<MediaRequestResult> JoinMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Asks for a whole artist: which kinds of release, and whether to follow what it releases.</summary>
    Task<MediaRequestResult> CreateArtistRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default);

    /// <summary>Asks for seasons of a series, or the whole of it, and starts the follows chosen with them.</summary>
    Task<MediaRequestResult> CreateSerieRequestAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the page of a series of the catalog needs to ask for the seasons the server misses.
    /// Null when the account may not ask for series or the provider does not know the series.
    /// </summary>
    Task<SerieRequestOptionsDto?> GetSerieRequestOptionsAsync(Guid serieId, CancellationToken cancellationToken = default);

    /// <summary>Starts follows of a series without asking for a season. On a refusal the result carries the code the server gave.</summary>
    Task<SerieFollowResult> FollowSerieAsync(string externalId, SerieFollowRequest follow, CancellationToken cancellationToken = default);

    /// <summary>Stops a follow of a series: its author or an administrator.</summary>
    Task StopSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default);

    /// <summary>Accepts a follow of a series that waits (administrators).</summary>
    Task ApproveSerieFollowAsync(Guid followId, CancellationToken cancellationToken = default);

    Task DeleteMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Stops asking for what the artist of a request releases.</summary>
    Task UnfollowArtistAsync(Guid requestId, CancellationToken cancellationToken = default);

    Task<AdminMediaRequestsDto> GetAdminMediaRequestsAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of what every account wants, for the administrators. Same rule as <see cref="GetMyMediaRequestsPageAsync"/>.</summary>
    Task<MediaRequestsPageDto> GetAdminMediaRequestsPageAsync(
        MediaRequestsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);

    Task ApproveMediaRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Approves a waiting request, sent to another library or with another profile.</summary>
    Task ApproveMediaRequestAsync(Guid requestId, ApproveMediaRequestRequest changes, CancellationToken cancellationToken = default);

    Task DeclineMediaRequestAsync(Guid requestId, string? reason, CancellationToken cancellationToken = default);

    /// <summary>Whether requests are on, how many one account made, and the quotas and rights set for it.</summary>
    Task<AdminUserMediaRequestsDto> GetUserMediaRequestPolicyAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Sets the quotas and the rights of one account apart from the server.</summary>
    Task UpdateUserMediaRequestPolicyAsync(Guid userId, UserMediaRequestPolicyDto policy, CancellationToken cancellationToken = default);

    /// <summary>The problems the signed-in account reported, latest first.</summary>
    Task<IReadOnlyList<MediaIssueDto>> GetMyMediaIssuesAsync(CancellationToken cancellationToken = default);

    /// <summary>Reports a problem on a media of the catalog. On a refusal the result carries the code the server gave.</summary>
    Task<MediaIssueResult> CreateMediaIssueAsync(CreateMediaIssueRequest request, CancellationToken cancellationToken = default);

    /// <summary>Takes back a problem the account reported, while it is open.</summary>
    Task CancelMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default);

    /// <summary>Every problem reported on the server, latest first (administrators).</summary>
    Task<IReadOnlyList<MediaIssueDto>> GetAdminMediaIssuesAsync(CancellationToken cancellationToken = default);

    Task ResolveMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default);

    Task DismissMediaIssueAsync(Guid issueId, string? note, CancellationToken cancellationToken = default);

    Task ReopenMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default);

    Task DeleteMediaIssueAsync(Guid issueId, CancellationToken cancellationToken = default);

    Task<DiscoverySettingsDto> GetDiscoverySettingsAsync(CancellationToken cancellationToken = default);

    Task UpdateDiscoverySettingsAsync(DiscoverySettingsDto settings, CancellationToken cancellationToken = default);

    /// <summary>Tests an address and a key, and lists the profiles and folders to choose from.</summary>
    Task<ArrConnectionResultDto> GetArrConnectionOptionsAsync(ArrConnectionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Every library with where its requests go, and the services without their keys (administrators).</summary>
    Task<AdminRequestDestinationsDto> GetRequestDestinationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Replaces the destinations of one type of library (administrators).</summary>
    Task UpdateLibraryDestinationsAsync(
        LibraryMediaType mediaType, IReadOnlyList<LibraryDestinationDto> destinations, CancellationToken cancellationToken = default);
}

/// <summary>
/// The answer to a request or a voice: the request, or the code of the refusal. When the server
/// refused and no code could be read, <paramref name="Diagnostic"/> says what came back.
/// </summary>
public sealed record MediaRequestResult(MediaRequestDto? Request, string? ErrorCode, string? Diagnostic = null)
{
    public bool Succeeded => Request is not null;
}

/// <summary>The answer to a follow, read like <see cref="MediaRequestResult"/>.</summary>
public sealed record SerieFollowResult(IReadOnlyList<SerieFollowDto>? Follows, string? ErrorCode, string? Diagnostic = null)
{
    public bool Succeeded => Follows is not null;
}
