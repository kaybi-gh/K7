using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>What the badge of a title outside the catalog tells.</summary>
public static class ExternalTitleBadges
{
    /// <summary>
    /// Whether the badge tells the state of the request rather than the server having the title.
    /// A series the server has is on the server even while someone asks for the seasons it
    /// lacks: the request says nothing about the seasons it already has.
    /// </summary>
    public static bool ShowsRequest(MediaType mediaType, MediaRequestStatus? requestStatus, Guid? catalogMediaId) =>
        requestStatus is not null && !(mediaType == MediaType.Serie && catalogMediaId is not null);
}
