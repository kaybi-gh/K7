using K7.Clients.Shared.Enums;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Requests;

namespace K7.Clients.Shared.Models;

public sealed record BackgroundTasksFilterState(
    BackgroundTaskStatus? Status,
    string? TaskType,
    BackgroundTaskOrderingOption Sort = BackgroundTaskOrderingOption.None,
    string? SortBy = null,
    bool SortDescending = true,
    BackgroundTaskTriggeredBy? TriggeredBy = null);

public sealed record DiagnosticsFilterState(
    string? Severity,
    Guid? LibraryId,
    DiagnosticEntityType? EntityType,
    DiagnosticIssue? Issue,
    DiagnosticWorkClass? WorkClass = null);

public sealed record AdminPlaybackHistoryFilterState(
    Guid? UserId,
    string MediaType,
    string Period = "all",
    string? From = null,
    string? To = null,
    string? Search = null);

public sealed record UserPlaybackHistoryFilterState(string MediaType, string Period, string? From = null, string? To = null, string? Search = null);

public sealed record UserWatchStatsFilterState(string MediaType, string Period, string? From = null, string? To = null);

public sealed record AdminWatchStatsFilterState(
    Guid? UserId,
    string MediaType,
    string Period,
    string? From = null,
    string? To = null);

public sealed record AdminDevicesFilterState(
    Guid? UserId = null,
    DeviceType? DeviceType = null,
    ClientType? ClientType = null,
    K7.Server.Domain.Enums.OperatingSystem? OperatingSystem = null,
    DeviceInstallSource? InstallSource = null,
    bool OutdatedOnly = false,
    bool ShowShareVisitors = false,
    DevicesOrderingOption Sort = DevicesOrderingOption.LastSeenDesc,
    string? Search = null);

public sealed record AdminReportsFilterState(
    Guid? UserId = null,
    Guid? DeviceId = null,
    string? Platform = null,
    ClientDiagnosticReportsOrderingOption Sort = ClientDiagnosticReportsOrderingOption.CreatedDesc,
    string? Search = null);

public sealed record MediaSharesFilterState(
    Guid? CreatorId = null,
    MediaShareStatus? Status = null,
    MediaType? MediaType = null,
    MediaSharesOrderingOption Sort = MediaSharesOrderingOption.CreatedDesc,
    string? Search = null);

public sealed record AdminRetrospectivesFilterState(
    Guid? UserId = null,
    RetrospectiveLinkStatus? Status = null,
    RetrospectiveLinksOrderingOption Sort = RetrospectiveLinksOrderingOption.CreatedDesc,
    string? Search = null);

public sealed record AdminUsersFilterState(
    string? Role = null,
    bool? IsActive = null,
    int? InactiveDays = null,
    UsersOrderingOption Sort = UsersOrderingOption.CreatedAsc,
    string? Search = null);

public sealed record AdminLibrariesFilterState(LibraryMediaType? MediaType = null, bool? IsRemote = null, string? Search = null);

public sealed record AdminLibraryGroupsFilterState(LibraryMediaType? MediaType = null, string? Search = null);

public sealed record AdminNotificationsFilterState(bool? IsEnabled = null, string? Search = null);

public sealed record AdminRestrictionsFilterState(bool? InUse = null, string? Search = null);

public sealed record ScrobblingFilterState(bool? IsEnabled = null, string? Search = null);

public sealed record AdminRequestsFilterState(
    RequestEntryKind? Kind = null,
    MediaRequestStatus? Status = null,
    MediaIssueStatus? IssueStatus = null,
    MediaType? MediaType = null,
    Guid? RequesterId = null,
    int? PeriodDays = null,
    MediaRequestsOrderingOption Sort = MediaRequestsOrderingOption.CreatedDesc,
    string? Search = null);

public sealed record MyRequestsFilterState(
    RequestEntryKind? Kind = null,
    MediaRequestStatus? Status = null,
    MediaIssueStatus? IssueStatus = null,
    string? Search = null);

public sealed record LibraryGroupFilterState(
    int MediaType,
    int Sort,
    string? FilterJson,
    string? IntelligentSearchJson,
    int? View = null,
    string? ContentSource = null);
