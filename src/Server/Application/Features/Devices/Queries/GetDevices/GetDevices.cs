using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.Devices;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Server.Application.Features.Devices.Queries.GetDevices;

public sealed record GetDevicesQuery : IRequest<PaginatedList<Device>>
{
    public Guid[]? Ids { get; init; }
    public Guid[]? UserIds { get; init; }
    public EnumHashSetQueryParam<ClientType>? ClientTypes { get; init; }
    public EnumHashSetQueryParam<DeviceType>? DeviceTypes { get; init; }
    public EnumHashSetQueryParam<OperatingSystem>? OperatingSystems { get; init; }
    public EnumHashSetQueryParam<DeviceInstallSource>? InstallSources { get; init; }
    public string? Search { get; init; }
    public bool? OutdatedOnly { get; init; }
    public bool? ExcludeShareVisitors { get; init; }
    public bool? Compact { get; init; }
    public EnumHashSetQueryParam<DevicesOrderingOption>? OrderBy { get; init; } = [DevicesOrderingOption.CreatedDesc];
    public required int PageNumber { get; init; } = 1;
    public required int PageSize { get; init; } = PagingDefaults.CompactPageSize;
};

public class GetDevicesQueryHandler : IRequestHandler<GetDevicesQuery, PaginatedList<Device>>
{
    private readonly IApplicationDbContext _context;
    private readonly IUser _user;
    private readonly IIdentityService _identityService;

    public GetDevicesQueryHandler(IApplicationDbContext context, IUser user, IIdentityService identityService)
    {
        _context = context;
        _user = user;
        _identityService = identityService;
    }

    public async Task<PaginatedList<Device>> Handle(GetDevicesQuery request, CancellationToken cancellationToken)
    {
        var query = _context.Devices
            .Include(x => x.Users)
            .AsNoTracking()
            .AsQueryable();

        query = ApplyFilters(request, query);

        if (!await DeviceCallerAccess.CallerIsAdministratorAsync(_user, _identityService, cancellationToken))
        {
            var userId = await _user.GetIdAsync(cancellationToken);
            if (userId is null)
                return new PaginatedList<Device>([], 0, request.PageNumber, request.PageSize);

            query = query.Where(d => d.Users.Any(u => u.Id == userId.Value));
        }

        if (request.OutdatedOnly == true)
            query = await ApplyOutdatedAsync(query, cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = await ApplySearchAsync(query, request.Search.Trim(), cancellationToken);

        // The id settles ties: without it a device could show on two pages, or on none.
        var orderedQuery = ApplyOrdering(request.OrderBy, query).ThenByDescending(x => x.Id);
        return await orderedQuery.PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
    }

    /// <summary>Versions do not compare in SQL: the few distinct ones are read and sorted out here.</summary>
    private async Task<IQueryable<Device>> ApplyOutdatedAsync(IQueryable<Device> query, CancellationToken cancellationToken)
    {
        var versions = await _context.Devices
            .Where(d => d.ClientType == ClientType.Native && d.AppVersion != null)
            .Select(d => d.AppVersion)
            .Distinct()
            .ToListAsync(cancellationToken);
        var outdated = versions
            .Where(v => ClientAppVersion.IsOutdated(v, ServerVersion.Current))
            .ToList();

        return query.Where(d => d.ClientType == ClientType.Native
            && (d.AppVersion == null || outdated.Contains(d.AppVersion)));
    }

    private async Task<IQueryable<Device>> ApplySearchAsync(
        IQueryable<Device> query,
        string search,
        CancellationToken cancellationToken)
    {
        // Account names live in the identity store, out of reach of this query.
        var accounts = await _context.Users
            .AsNoTracking()
            .Where(u => u.Devices.Any())
            .Select(u => new { u.Id, u.DisplayName, u.IdentityUserId })
            .ToListAsync(cancellationToken);
        var userNames = await _identityService.GetUserNamesAsync(
            accounts.Where(a => a.IdentityUserId is not null).Select(a => a.IdentityUserId!));
        var userIds = accounts
            .Where(a => Matches(a.DisplayName)
                || (a.IdentityUserId is not null && Matches(userNames.GetValueOrDefault(a.IdentityUserId))))
            .Select(a => a.Id)
            .ToList();

        var term = search.ToLowerInvariant();
        return query.Where(d =>
            (d.DeviceName != null && d.DeviceName.ToLower().Contains(term))
            || (d.OperatingSystemVersion != null && d.OperatingSystemVersion.ToLower().Contains(term))
            || (d.AppVersion != null && d.AppVersion.ToLower().Contains(term))
            || (d.NativeDeviceDetails != null && d.NativeDeviceDetails.RawModel != null
                && d.NativeDeviceDetails.RawModel.ToLower().Contains(term))
            || (d.NativeDeviceDetails != null && d.NativeDeviceDetails.RawManufacturer != null
                && d.NativeDeviceDetails.RawManufacturer.ToLower().Contains(term))
            || (d.WebDeviceDetails != null && d.WebDeviceDetails.RawBrowserName != null
                && d.WebDeviceDetails.RawBrowserName.ToLower().Contains(term))
            || d.Users.Any(u => userIds.Contains(u.Id)));

        bool Matches(string? name) =>
            name is not null && name.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private static IQueryable<Device> ApplyFilters(GetDevicesQuery request, IQueryable<Device> query)
    {
        if (request.Ids?.Length > 0)
        {
            query = query.Where(x => request.Ids.Contains(x.Id));
        }

        if (request.UserIds?.Length > 0)
        {
            // A list, not the array: on an array C# 14 binds Overlaps and Contains to the span
            // extensions, which EF cannot evaluate.
            var userIds = request.UserIds.ToList();
            query = query.Where(x => x.Users.Any(user => userIds.Contains(user.Id)));
        }

        if (request.ClientTypes?.Count > 0)
        {
            query = query.Where(x => request.ClientTypes.Contains(x.ClientType));
        }

        if (request.DeviceTypes?.Count > 0)
        {
            query = query.Where(x => request.DeviceTypes.Contains(x.DeviceType));
        }

        if (request.OperatingSystems?.Count > 0)
        {
            query = query.Where(x => request.OperatingSystems.Contains(x.OperatingSystem));
        }

        if (request.InstallSources?.Count > 0)
        {
            var named = AppInstallSources.Known
                .Where(raw => request.InstallSources.Contains(AppInstallSources.Classify(raw)))
                .ToList();
            var known = AppInstallSources.Known.ToList();
            var other = request.InstallSources.Contains(DeviceInstallSource.Other);
            var unknown = request.InstallSources.Contains(DeviceInstallSource.Unknown);
            query = query.Where(x =>
                (x.InstallSource == null && unknown)
                || (x.InstallSource != null
                    && (named.Contains(x.InstallSource) || (other && !known.Contains(x.InstallSource)))));
        }

        if (request.ExcludeShareVisitors == true)
        {
            query = query.Where(x => x.DeviceName != ShareVisitorDevice.Name || x.Users.Any());
        }

        return query;
    }

    private static IOrderedQueryable<Device> ApplyOrdering(HashSet<DevicesOrderingOption>? orderBy, IQueryable<Device> queryable)
    {
        ArgumentException.ThrowIfNullOrEmpty(nameof(orderBy));
        IOrderedQueryable<Device>? orderedQueryable = null;

        if (orderBy == null || orderBy.Count == 0)
        {
            return queryable.OrderByDescending(x => x.Id);
        }

        foreach (var order in orderBy)
        {
            orderedQueryable = order switch
            {
                DevicesOrderingOption.CreatedAsc => orderedQueryable == null ?
                    queryable.OrderBy(x => x.Id)
                    : orderedQueryable.ThenBy(x => x.Id),
                DevicesOrderingOption.CreatedDesc => orderedQueryable == null ?
                    queryable.OrderByDescending(x => x.Id)
                    : orderedQueryable.ThenByDescending(x => x.Id),
                DevicesOrderingOption.LastSeenAsc => orderedQueryable == null ?
                    queryable.OrderBy(x => x.LastSeen)
                    : orderedQueryable.ThenBy(x => x.LastSeen),
                DevicesOrderingOption.LastSeenDesc => orderedQueryable == null ?
                    queryable.OrderByDescending(x => x.LastSeen)
                    : orderedQueryable.ThenByDescending(x => x.LastSeen),
                _ => throw new InvalidOperationException($"Unsupported media ordering option: {order}")
            };
        }
        return orderedQueryable!;
    }
}
