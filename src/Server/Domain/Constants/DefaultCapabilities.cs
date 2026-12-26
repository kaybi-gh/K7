using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Constants;

public static class DefaultCapabilities
{
    private static readonly HashSet<Capability> UserCapabilities =
    [
        Capability.CanRate,
        Capability.CanCreatePlaylist,
        Capability.CanViewStats,
        Capability.CanResumePlayback,
        Capability.CanViewHistory,
        Capability.CanManageDevices,
        Capability.CanModifySettings,
        Capability.CanReportPlaybackProgress,
        Capability.CanTranscode,
        Capability.CanScrobble,
        Capability.CanDiscover,
        Capability.CanRequestMedia,
        Capability.CanReportIssues
    ];

    private static readonly HashSet<Capability> AdminCapabilities =
    [
        ..UserCapabilities,
        Capability.CanAccessAdmin,
        Capability.CanManageLibraries,
        Capability.CanManageUsers,
        Capability.CanDeleteHistory,
        Capability.CanReassignHistory,
        Capability.CanShareMedia
    ];

    // Share visitors only reach the share and stream endpoints. Transcoding is on: many videos do not
    // play in a browser without it.
    private static readonly HashSet<Capability> ShareVisitorCapabilities =
    [
        Capability.CanTranscode
    ];

    // Guest sessions are recorded for admin playback history / active streams only.
    // Personal features (resume, history, stats) stay off. Transcoding is on, as for share visitors.
    private static readonly HashSet<Capability> GuestCapabilities =
    [
        Capability.CanReportPlaybackProgress,
        Capability.CanTranscode
    ];

    public static IReadOnlySet<Capability> ForRole(string role) => role switch
    {
        Roles.Administrator => AdminCapabilities,
        Roles.User => UserCapabilities,
        Roles.Guest => GuestCapabilities,
        Roles.ShareVisitor => ShareVisitorCapabilities,
        _ => GuestCapabilities
    };
}
