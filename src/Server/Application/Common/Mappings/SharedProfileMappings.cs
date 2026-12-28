using K7.Server.Domain.Entities.Users;
using K7.Shared.Dtos.SharedProfiles;

namespace K7.Server.Application.Common.Mappings;

public static class SharedProfileMappings
{
    extension(SharedProfile group)
    {
        public SharedProfileDto ToSharedProfileDto(
            IReadOnlyDictionary<Guid, string?> displayNames,
            IReadOnlyDictionary<Guid, string?> identityUserIds,
            IReadOnlyDictionary<Guid, string?> avatarUrls,
            string? avatarUrl = null,
            bool includePinHash = false,
            IReadOnlyDictionary<Guid, string?>? avatarColors = null,
            string? avatarDominantColor = null) => new()
            {
                Id = group.Id,
                Name = group.Name,
                HostUserId = group.HostUserId,
                HostIdentityUserId = identityUserIds.GetValueOrDefault(group.HostUserId),
                HasPin = group.PinHash is not null,
                PinHash = includePinHash ? group.PinHash : null,
                ContentRestrictionProfileId = group.ContentRestrictionProfileId,
                ViewerDateOfBirth = group.ViewerDateOfBirth,
                AgeRestrictionEnabled = group.AgeRestrictionEnabled,
                HideUnratedTitles = group.HideUnratedTitles,
                AvatarUrl = avatarUrl,
                AvatarDominantColor = avatarDominantColor,
                Members = group.Members
                .OrderBy(m => m.UserId == group.HostUserId ? 0 : 1)
                .Select(m => new SharedProfileMemberDto
                {
                    UserId = m.UserId,
                    IdentityUserId = identityUserIds.GetValueOrDefault(m.UserId),
                    DisplayName = displayNames.GetValueOrDefault(m.UserId),
                    AvatarUrl = avatarUrls.GetValueOrDefault(m.UserId),
                    AvatarDominantColor = avatarColors?.GetValueOrDefault(m.UserId)
                })
                .ToList()
            };
    }
}
