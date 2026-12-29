using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Clients.Shared.Helpers;

public static class LibraryGroupCardColors
{
    /// <summary>The color of the card: the chosen one, else the one of its picture, else the one of its kind of media.</summary>
    public static string GetCoverHex(LibraryGroupDto group) =>
        !string.IsNullOrEmpty(group.CardColor)
            ? group.CardColor
            : DominantColorCss.ToHexColor(group.CoverPictureId is null ? group.DefaultCoverDominantColor : group.CoverDominantColor) ?? GetDefaultHex(group.MediaType);

    /// <summary>
    /// The chosen picture at its own size: the medium size of a cover is 400 pixels wide, blurred on
    /// a large card. The automatic one is always a backdrop, whose medium size is wide enough.
    /// </summary>
    public static string? GetCoverUrl(Guid? chosenId, Guid? automaticId) =>
        chosenId is { } chosen ? $"/api/metadata-pictures/{chosen}"
        : automaticId is { } automatic ? $"/api/metadata-pictures/{automatic}?size=Medium"
        : null;

    public static string GetDefaultHex(LibraryMediaType mediaType) => mediaType switch
    {
        LibraryMediaType.Movie => "#781e1e",
        LibraryMediaType.Serie => "#143c78",
        LibraryMediaType.Music => "#501464",
        _ => "#1e3c28"
    };
}
