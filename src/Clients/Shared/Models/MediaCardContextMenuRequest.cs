using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.Models;

public enum MediaCardContextMenuAnchorKind
{
    Card,
    Activator
}

public sealed class MediaCardContextMenuRequest
{
    public required Guid OwnerId { get; init; }
    public required ElementReference Anchor { get; init; }
    public MediaCardContextMenuAnchorKind AnchorKind { get; init; } = MediaCardContextMenuAnchorKind.Card;
    public string? Title { get; init; }

    /// <summary>Second line of the header. The one of the model when not set.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Round buttons of the header, with <see cref="Content"/>. A media card has its own.</summary>
    public RenderFragment? HeaderActions { get; init; }

    /// <summary>
    /// When set, the shared host renders this content instead of MediaCard menu items.
    /// Used by TrackContextMenu.
    /// </summary>
    public RenderFragment? Content { get; init; }

    public MediaCardViewModel? Model { get; init; }
    public string? Href { get; init; }
    public bool ShowPlay { get; init; }
    public bool ShowRating { get; init; }
    public bool ShowReview { get; init; }
    public bool ShowOrganize { get; init; }
    public bool ShowWatchState { get; init; }
    public bool ExcludeMenuEnabled { get; init; }
    public bool ContinueWatchingMenuEnabled { get; init; }
    public bool IsAdmin { get; init; }
    public int? BulkEpisodeCount { get; init; }
    public EventCallback OnExcludeForSelf { get; init; }
    public EventCallback OnDismissFromContinueWatching { get; init; }
    public EventCallback OnWatchStateChanged { get; init; }
}
