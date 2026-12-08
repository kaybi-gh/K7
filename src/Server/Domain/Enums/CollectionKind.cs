namespace K7.Server.Domain.Enums;

/// <summary>What a collection may hold.</summary>
public enum CollectionKind
{
    /// <summary>Media of the catalog only.</summary>
    Standard = 0,

    /// <summary>
    /// Media of the catalog and titles the server does not have yet ("wishes"), identified at
    /// the metadata provider.
    /// </summary>
    Wishes = 1
}
