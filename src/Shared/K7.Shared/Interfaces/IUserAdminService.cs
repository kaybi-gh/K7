using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Restrictions;
using K7.Shared.Dtos.Users;

namespace K7.Shared.Interfaces;

public interface IUserAdminService
{
    Task<List<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Users, plus technical accounts (the public share visitor) when asked. For filters on
    /// recorded activity, never for user management.
    /// </summary>
    Task<List<UserDto>> GetUsersAsync(bool includeSystemUsers, CancellationToken cancellationToken = default);

    /// <summary>One page of the accounts. See <see cref="PaginatedListDto{T}.FilteredByServer"/> for older servers.</summary>
    Task<PaginatedListDto<UserDto>> GetUsersPageAsync(UsersPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);
    Task<UserDto?> GetCurrentUserAsync(CancellationToken cancellationToken = default);
    Task UpdateUserRoleAsync(Guid userId, UpdateUserRoleRequest request, CancellationToken cancellationToken = default);
    /// <summary>The playback settings an account chose for itself. Accounts change them, not administrators.</summary>
    Task<List<SettingOverrideDto>> GetUserSettingOverridesAsync(Guid userId, CancellationToken cancellationToken = default);
    Task UpdateUserCapabilitiesAsync(Guid userId, UpdateUserCapabilitiesRequest request, CancellationToken cancellationToken = default);
    Task ToggleUserActiveAsync(Guid userId, bool isActive, CancellationToken cancellationToken = default);
    Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task UpdateUserLibraryExclusionsAsync(Guid userId, UpdateUserLibraryExclusionsRequest request, CancellationToken cancellationToken = default);
    Task UpdateUserMediaExclusionsAsync(Guid userId, UpdateUserMediaExclusionsRequest request, CancellationToken cancellationToken = default);
    Task<bool> ToggleMediaExclusionAsync(Guid mediaId, CancellationToken cancellationToken = default);
    Task<List<LiteMediaDto>> GetSelfMediaExclusionsAsync(CancellationToken cancellationToken = default);
    Task UpdateUserPinAsync(Guid userId, string? pin, CancellationToken cancellationToken = default);
    Task<List<ContentRestrictionProfileDto>> GetContentRestrictionProfilesAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of the content restriction profiles. See <see cref="PaginatedListDto{T}.FilteredByServer"/> for older servers.</summary>
    Task<PaginatedListDto<ContentRestrictionProfileDto>> GetContentRestrictionProfilesPageAsync(RestrictionProfilesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);
    Task<Guid> CreateContentRestrictionProfileAsync(CreateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default);
    Task UpdateContentRestrictionProfileAsync(Guid id, UpdateContentRestrictionProfileRequest request, CancellationToken cancellationToken = default);
    Task DeleteContentRestrictionProfileAsync(Guid id, CancellationToken cancellationToken = default);
    Task AssignContentRestrictionProfileAsync(Guid userId, Guid? profileId, CancellationToken cancellationToken = default);
    Task UpdateUserAgeRestrictionAsync(Guid userId, UpdateAgeRestrictionRequest request, CancellationToken cancellationToken = default);
    Task<List<RestrictedMediaPreviewDto>> PreviewRestrictedMediasAsync(Guid profileId, CancellationToken cancellationToken = default);
    Task<string?> GetUserLanguageAsync(CancellationToken cancellationToken = default);
    Task UpdateUserLanguageAsync(string language, CancellationToken cancellationToken = default);
    Task DeleteUserLanguageAsync(CancellationToken cancellationToken = default);
    Task<UserDto> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default);
    Task MergeUsersAsync(Guid sourceUserId, Guid targetUserId, MergeStrategy? strategy = null, CancellationToken cancellationToken = default);
    Task ResetUserPasswordAsync(Guid userId, ResetUserPasswordRequest request, CancellationToken cancellationToken = default);
    Task UnlockUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task RevokeUserSessionsAsync(Guid userId, Guid? keepDeviceId = null, CancellationToken cancellationToken = default);

    /// <summary>Replaces the guardians of an account. An empty list makes it unmanaged again.</summary>
    Task UpdateUserGuardiansAsync(Guid userId, UpdateUserGuardiansRequest request, CancellationToken cancellationToken = default);

    /// <summary>Accounts the current user is a guardian of and can open a device session for.</summary>
    Task<List<ManagedAccountDto>> GetManagedAccountsAsync(CancellationToken cancellationToken = default);

    // Profile & Account
    Task UpdateProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default);
    Task UploadAvatarAsync(Stream stream, string fileName, CancellationToken cancellationToken = default);
    Task RemoveAvatarAsync(CancellationToken cancellationToken = default);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);
    Task SetPasswordAsync(SetPasswordRequest request, CancellationToken cancellationToken = default);
    Task RemovePasswordAsync(RemovePasswordRequest request, CancellationToken cancellationToken = default);
    Task UpdateEmailAsync(UpdateEmailRequest request, CancellationToken cancellationToken = default);
    Task DeleteAccountAsync(DeleteAccountRequest request, CancellationToken cancellationToken = default);
    Task RestoreUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> VerifyUserPinAsync(Guid userId, string pin, CancellationToken cancellationToken = default);
    Task<LoginMethodsDto> GetLoginMethodsAsync(CancellationToken cancellationToken = default);
    Task UnlinkExternalLoginAsync(string provider, CancellationToken cancellationToken = default);
    Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(CancellationToken cancellationToken = default);
    Task<TwoFactorSetupDto> BeginTwoFactorSetupAsync(CancellationToken cancellationToken = default);
    Task<RecoveryCodesDto> VerifyTwoFactorSetupAsync(VerifyTwoFactorRequest request, CancellationToken cancellationToken = default);
    Task<RecoveryCodesDto> GenerateTwoFactorRecoveryCodesAsync(CancellationToken cancellationToken = default);
    Task DisableTwoFactorAsync(CancellationToken cancellationToken = default);
}
