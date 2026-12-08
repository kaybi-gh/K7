using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Collections;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>How a collection reads in lists: its title, in the language of the client for the untouched default wish collection, and its icon.</summary>
public static class CollectionDisplay
{
    public static string Title(string title, CollectionKind kind, string localizedDefaultTitle) =>
        kind == CollectionKind.Wishes && title == WishesDto.DefaultTitle ? localizedDefaultTitle : title;

    public static string Title(LiteCollectionDto collection, string localizedDefaultTitle) =>
        Title(collection.Title, collection.Kind, localizedDefaultTitle);

    public static string Title(CollectionDto collection, string localizedDefaultTitle) =>
        Title(collection.Title, collection.Kind, localizedDefaultTitle);

    public static string Icon(CollectionKind kind, bool isDynamic = false) =>
        kind == CollectionKind.Wishes ? Phosphor.ShootingStar
        : isDynamic ? Phosphor.Sparkle
        : Phosphor.BookmarkSimple;
}
