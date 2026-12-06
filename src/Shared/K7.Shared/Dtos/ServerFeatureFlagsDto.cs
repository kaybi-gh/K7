namespace K7.Shared.Dtos;

public sealed record ServerFeatureFlagsDto
{
    public bool FederationEnabled { get; init; }
    public bool FederationInvitationsEnabled { get; init; } = true;

    /// <summary>
    /// Off on servers that turned link previews off before <see cref="LinkPreviewShowsArtwork"/>,
    /// <see cref="LinkPreviewShowsTitle"/> and <see cref="LinkPreviewShowsDescription"/> existed:
    /// no page is described at all then. The settings page no longer has this switch; it turns
    /// it back on, with the three others off, the first time one of them is changed.
    /// </summary>
    public bool MediaLinkPreviewsEnabled { get; init; } = true;

    /// <summary>
    /// Public share links (anonymous access to one media). Off by default: turning it on
    /// exposes the shared media to anyone holding a link.
    /// </summary>
    public bool PublicSharesEnabled { get; init; }

    /// <summary>
    /// Retrospectives: the yearly story of what a user played. Off by default. While off,
    /// nobody opens one, shared ones included.
    /// </summary>
    public bool RetrospectivesEnabled { get; init; }

    /// <summary>
    /// Public retrospective links (anonymous access to the retrospective of one user). Off by
    /// default, and without effect while <see cref="RetrospectivesEnabled"/> is off: turning it
    /// off closes every link at once.
    /// </summary>
    public bool RetrospectivePublicLinksEnabled { get; init; }

    /// <summary>Preview image of a pasted link: the artwork of the media, or the server card when off.</summary>
    public bool LinkPreviewShowsArtwork { get; init; } = true;

    /// <summary>Preview title of a pasted link: the title of the media, or only its type when off.</summary>
    public bool LinkPreviewShowsTitle { get; init; } = true;

    /// <summary>Preview text of a pasted link: the overview of the media, or the server description when off.</summary>
    public bool LinkPreviewShowsDescription { get; init; } = true;

    /// <summary>
    /// Whether public share links are previewed too, with the same content as the media pages.
    /// On its own switch: a share link is pasted in conversations outside the server, where
    /// the messaging service keeps what it fetched.
    /// </summary>
    public bool ShareLinkPreviewsEnabled { get; init; } = true;

    /// <summary>
    /// The flags as the settings page shows and saves them: a server that had link previews
    /// off shows nothing of the media, with <see cref="MediaLinkPreviewsEnabled"/> back on.
    /// </summary>
    public ServerFeatureFlagsDto WithLinkPreviewContentSettings() =>
        MediaLinkPreviewsEnabled
            ? this
            : this with
            {
                MediaLinkPreviewsEnabled = true,
                LinkPreviewShowsArtwork = false,
                LinkPreviewShowsTitle = false,
                LinkPreviewShowsDescription = false
            };
}
