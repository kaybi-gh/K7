using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.BrowseExternalTitles;

/// <summary>
/// One page of the movies or of the series of the provider, for the Browse view of Discover.
/// Titles the server has are listed too, with the media to open.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record BrowseExternalTitlesQuery(ExternalBrowseRequest Request) : IRequest<ExternalBrowsePageDto>;

public class BrowseExternalTitlesQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    DiscoveryPreferencesService preferencesService,
    TimeProvider timeProvider)
    : IRequestHandler<BrowseExternalTitlesQuery, ExternalBrowsePageDto>
{
    public async Task<ExternalBrowsePageDto> Handle(BrowseExternalTitlesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Discover)
            throw new ForbiddenAccessException();

        var asked = Normalize(request.Request, timeProvider.GetUtcNow().Year);
        if (asked is null)
            return new ExternalBrowsePageDto { Page = Math.Max(1, request.Request.Page) };

        if (!access.CanDiscover(asked.MediaType))
            throw new ForbiddenAccessException();

        var preferences = await preferencesService.GetEffectiveAsync(userId, cancellationToken);
        var page = await catalog.BrowseAsync(asked, preferences, cancellationToken);

        // Under an age restriction, or when the account hides what is available or requested, a
        // page can come back shorter, or empty: the next one is still offered, and the page
        // says how many titles it left out so the view reads further to make up for them.
        var allowed = await catalog.FilterAsync(page.Titles, access.AgeGate, page.Titles.Count, cancellationToken);
        var keys = allowed.Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId)).ToList();
        var states = await stateResolver.ResolveAsync(
            catalog.ProviderName, keys, userId, currentUser.SharedProfileId, cancellationToken);
        var items = allowed
            .Where(t => !preferences.HideAvailable || !states.IsInCatalog(new ExternalTitleKey(t.MediaType, t.ExternalId)))
            .Where(t => !preferences.HideRequested || states.GetRequestStatus(new ExternalTitleKey(t.MediaType, t.ExternalId)) is null)
            .Select(t => ExternalTitleStateResolver.ToDto(t, states))
            .ToList();

        return new ExternalBrowsePageDto
        {
            Items = items,
            Hidden = page.Titles.Count - items.Count,
            Page = asked.Page,
            HasMore = page.HasMore && asked.Page < ExternalBrowseRules.MaxPage
        };
    }

    /// <summary>
    /// The request with every value in the range the provider serves. Null when it can match
    /// nothing: a kind of media that is not a movie or a series, or a page out of range.
    /// </summary>
    public static ExternalBrowseRequest? Normalize(ExternalBrowseRequest request, int currentYear)
    {
        if (request.MediaType is not (MediaType.Movie or MediaType.Serie))
            return null;

        if (request.Page is < 1 or > ExternalBrowseRules.MaxPage)
            return null;

        var year = request.Year is { } asked
            ? Math.Clamp(asked, ExternalBrowseRules.MinYear, currentYear + ExternalBrowseRules.YearsAhead)
            : (int?)null;

        return request with
        {
            GenreId = string.IsNullOrWhiteSpace(request.GenreId) ? null : request.GenreId.Trim(),
            Period = Enum.IsDefined(request.Period) ? request.Period : ExternalBrowsePeriod.Any,
            Sort = Enum.IsDefined(request.Sort) ? request.Sort : ExternalBrowseSort.Popularity,
            Year = year
        };
    }
}
