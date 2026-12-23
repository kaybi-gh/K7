using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Icon of the card of a library group: its own, else the one of its kind of media.</summary>
public static class LibraryGroupIcons
{
    public static string For(LibraryGroupDto group) => !string.IsNullOrEmpty(group.Icon)
        ? group.Icon
        : group.MediaType switch
        {
            LibraryMediaType.Movie => "film-strip",
            LibraryMediaType.Serie => "television",
            LibraryMediaType.Music => "music-notes",
            _ => "folder"
        };
}
