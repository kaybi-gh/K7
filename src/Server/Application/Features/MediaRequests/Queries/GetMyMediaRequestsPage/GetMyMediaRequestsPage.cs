using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequestsPage;

/// <summary>
/// One page of the requests the account made or joined and of the problems it reported, in one list
/// without a limit. Requests are left out while they are switched off, the problems always show.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyMediaRequestsPageQuery : IRequest<MediaRequestsPageDto>
{
    public MediaRequestsPageRequest Filter { get; init; } = new();
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetMyMediaRequestsPageQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoverySettingsService settingsService,
    ExternalTitleStateResolver stateResolver,
    MediaRequestReader requestReader,
    MediaIssueReader issueReader,
    TimeProvider timeProvider)
    : IRequestHandler<GetMyMediaRequestsPageQuery, MediaRequestsPageDto>
{
    public async Task<MediaRequestsPageDto> Handle(GetMyMediaRequestsPageQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new MediaRequestsPageDto();

        var settings = await settingsService.GetAsync(cancellationToken);
        var rows = new List<MediaRequestListRow>();
        if (settings.RequestsEnabled)
            await AddRequestsAsync(rows, userId, cancellationToken);
        await AddIssuesAsync(rows, userId, cancellationToken);

        var listed = MediaRequestList.Apply(rows, request.Filter, timeProvider.GetUtcNow(), searchRequesters: false);
        var pageSize = PagingDefaults.ClampPageSize(request.PageSize);
        var page = listed
            .Skip((PagingDefaults.ClampPageNumber(request.PageNumber) - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new MediaRequestsPageDto
        {
            Items = await ToEntriesAsync(page, userId, cancellationToken),
            TotalCount = listed.Count,
            RequestsEnabled = settings.RequestsEnabled,
            IssuesEnabled = settings.IssuesEnabled
        };
    }

    private async Task AddRequestsAsync(List<MediaRequestListRow> rows, Guid userId, CancellationToken cancellationToken)
    {
        var requests = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.ParentRequestId == null && (r.UserId == userId || r.Participants.Any(p => p.UserId == userId)))
            .Select(r => new { r.Id, r.ProviderName, r.MediaType, r.ExternalId, r.Title, r.ReleaseYear, r.Subtitle, r.Status, r.Seasons, r.RequestedAt })
            .ToListAsync(cancellationToken);

        foreach (var provider in requests.GroupBy(r => r.ProviderName))
        {
            var keys = provider.Select(r => new ExternalTitleKey(r.MediaType, r.ExternalId)).Distinct().ToList();
            var states = await stateResolver.ResolveAsync(provider.Key, keys, userId, currentUser.SharedProfileId, cancellationToken);
            rows.AddRange(provider.Select(r =>
            {
                var key = new ExternalTitleKey(r.MediaType, r.ExternalId);

                // The rule of DiscoveryMappings.ToDto, then the one of the page.
                var status = r.Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed
                    && states.IsInCatalog(key) && r.MediaType != MediaType.MusicArtist && r.Seasons is null
                        ? MediaRequestStatus.Available
                        : r.Status;
                return new MediaRequestListRow
                {
                    Id = r.Id,
                    Key = MediaRequestList.OwnRequestKey(r.Id),
                    Kind = RequestEntryKind.Request,
                    MediaType = r.MediaType,
                    ExternalId = r.ExternalId,
                    Title = r.Title,
                    ReleaseYear = r.ReleaseYear,
                    Subtitle = r.Subtitle,
                    Status = MediaRequestList.ShownStatus(r.MediaType, states.GetAccessibleMediaId(key), status),
                    Created = r.RequestedAt
                };
            }));
        }
    }

    private async Task AddIssuesAsync(List<MediaRequestListRow> rows, Guid userId, CancellationToken cancellationToken)
    {
        var issues = await context.MediaIssues
            .AsNoTracking()
            .Where(i => i.UserId == userId)
            .Select(i => new { i.Id, i.MediaType, i.Title, i.Subtitle, i.Status, i.ReportedAt })
            .ToListAsync(cancellationToken);
        rows.AddRange(issues.Select(i => new MediaRequestListRow
        {
            Id = i.Id,
            Key = MediaRequestList.IssueKey(i.Id),
            Kind = RequestEntryKind.Problem,
            MediaType = i.MediaType,
            Title = i.Title,
            Subtitle = i.Subtitle,
            IssueStatus = i.Status,
            Created = i.ReportedAt
        }));
    }

    private async Task<List<MediaRequestListEntryDto>> ToEntriesAsync(
        List<MediaRequestListRow> page, Guid userId, CancellationToken cancellationToken)
    {
        var entries = new Dictionary<string, MediaRequestListEntryDto>();
        var requestIds = page.Where(r => r.Kind == RequestEntryKind.Request).Select(r => r.Id).ToList();
        if (requestIds.Count > 0)
        {
            var requests = await requestReader.Listed().Where(r => requestIds.Contains(r.Id)).ToListAsync(cancellationToken);
            foreach (var dto in await requestReader.ToOwnDtosAsync(requests, userId, currentUser.SharedProfileId, cancellationToken))
                entries[MediaRequestList.OwnRequestKey(dto.Id)] = MediaRequestList.ToOwnEntry(dto);
        }

        var issueIds = page.Where(r => r.Kind == RequestEntryKind.Problem).Select(r => r.Id).ToList();
        if (issueIds.Count > 0)
        {
            var issues = await context.MediaIssues.AsNoTracking().Where(i => issueIds.Contains(i.Id)).ToListAsync(cancellationToken);
            foreach (var dto in await issueReader.ToDtosAsync(issues, cancellationToken))
                entries[MediaRequestList.IssueKey(dto.Id)] = MediaRequestList.ToEntry(dto);
        }

        // A line deleted since the rows were read is gone from the page.
        return page.Where(r => entries.ContainsKey(r.Key)).Select(r => entries[r.Key]).ToList();
    }
}
