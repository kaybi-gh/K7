namespace K7.Server.Application.Common.Interfaces;

public interface ILibraryNotificationAudience
{
    Task<IReadOnlyList<string>> RecipientsForLibraryAsync(Guid libraryId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> RecipientsForMediaAsync(Guid mediaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Splits a batch by who can see each item. Indexes refer to the list passed in.
    /// </summary>
    Task<IReadOnlyList<LibraryNotificationSlice>> PartitionAsync(
        IReadOnlyList<LibraryNotificationTarget> items,
        CancellationToken cancellationToken = default);
}

public readonly record struct LibraryNotificationTarget(Guid MediaId, Guid? LibraryId);

public sealed record LibraryNotificationSlice(
    IReadOnlyList<string> IdentityUserIds,
    IReadOnlyList<int> ItemIndexes);
