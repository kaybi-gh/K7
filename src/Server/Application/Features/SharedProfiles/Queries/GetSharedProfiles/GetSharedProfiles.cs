using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.SharedProfiles;

namespace K7.Server.Application.Features.SharedProfiles.Queries.GetSharedProfiles;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetSharedProfilesQuery : IRequest<IReadOnlyList<SharedProfileDto>>
{
    public bool AllProfiles { get; init; }
}

public class GetSharedProfilesQueryHandler(IApplicationDbContext context, IUser currentUser)
    : IRequestHandler<GetSharedProfilesQuery, IReadOnlyList<SharedProfileDto>>
{
    public async Task<IReadOnlyList<SharedProfileDto>> Handle(GetSharedProfilesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return [];

        var groupsQuery = context.SharedProfiles
            .AsNoTracking()
            .Include(g => g.Members)
            .AsQueryable();

        if (!request.AllProfiles)
        {
            groupsQuery = groupsQuery.Where(g => g.HostUserId == userId || g.Members.Any(m => m.UserId == userId));
        }

        var groups = await groupsQuery
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);

        if (groups.Count == 0)
            return [];

        var memberUserIds = groups.SelectMany(g => g.Members).Select(m => m.UserId).Distinct().ToList();
        var userInfo = await SharedProfileUserInfoLoader.LoadAsync(context, memberUserIds, cancellationToken);

        var groupIds = groups.Select(g => g.Id).ToList();
        var profileAvatarMap = await context.MetadataPictures
            .AsNoTracking()
            .Where(p => p.SharedProfileId != null
                        && groupIds.Contains(p.SharedProfileId.Value)
                        && p.Type == MetadataPictureType.SharedProfileAvatar)
            .Select(p => new { p.SharedProfileId, p.Id, p.DominantColor })
            .ToDictionaryAsync(
                p => p.SharedProfileId!.Value,
                p => (Url: $"/api/metadata-pictures/{p.Id}", p.DominantColor),
                cancellationToken);

        return groups
            .Select(g => g.ToSharedProfileDto(
                userInfo.DisplayNames,
                userInfo.IdentityUserIds,
                userInfo.AvatarUrls,
                profileAvatarMap.GetValueOrDefault(g.Id).Url,
                avatarColors: userInfo.AvatarColors,
                avatarDominantColor: profileAvatarMap.GetValueOrDefault(g.Id).DominantColor))
            .ToList();
    }
}

internal static class SharedProfileUserInfoLoader
{
    internal sealed record UserInfo(
        IReadOnlyDictionary<Guid, string?> DisplayNames,
        IReadOnlyDictionary<Guid, string?> IdentityUserIds,
        IReadOnlyDictionary<Guid, string?> AvatarUrls,
        IReadOnlyDictionary<Guid, string?> AvatarColors);

    internal static async Task<UserInfo> LoadAsync(
        IApplicationDbContext context,
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return new UserInfo(new Dictionary<Guid, string?>(), new Dictionary<Guid, string?>(), new Dictionary<Guid, string?>(), new Dictionary<Guid, string?>());

        var users = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.IdentityUserId })
            .ToListAsync(cancellationToken);

        var avatars = await context.MetadataPictures
            .AsNoTracking()
            .Where(p => p.UserId != null && userIds.Contains(p.UserId.Value) && p.Type == MetadataPictureType.UserAvatar)
            .Select(p => new { p.UserId, p.Id, p.DominantColor })
            .ToListAsync(cancellationToken);

        var avatarUrls = avatars.ToDictionary(p => p.UserId!.Value, p => (string?)$"/api/metadata-pictures/{p.Id}");
        var avatarColors = avatars.ToDictionary(p => p.UserId!.Value, p => p.DominantColor);

        var displayNames = users.ToDictionary(u => u.Id, u => u.DisplayName);
        var identityUserIds = users.ToDictionary(u => u.Id, u => u.IdentityUserId);

        return new UserInfo(displayNames, identityUserIds, avatarUrls, avatarColors);
    }
}
