using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Services;

/// <summary>
/// The wish collection the one-click "my wishes" actions use. Every account that may keep
/// collections has one, made the first time it is needed.
/// </summary>
public static class DefaultWishCollection
{
    public static async Task<Collection> GetOrCreateAsync(
        IApplicationDbContext context, Guid userId, CancellationToken cancellationToken = default)
    {
        var existing = await FindAsync(context, userId, cancellationToken);
        if (existing is not null)
            return existing;

        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Title = Collection.DefaultWishesTitle,
            UserId = userId,
            Kind = CollectionKind.Wishes,
            IsDefault = true,
            VisibilityScope = VisibilityScope.Nobody
        };
        context.Collections.Add(collection);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return collection;
        }
        catch (DbUpdateException)
        {
            // Two calls made it at once: the unique index kept the first one.
            context.Entry(collection).State = EntityState.Detached;
            return await FindAsync(context, userId, cancellationToken)
                ?? throw new InvalidOperationException("The default wish collection could not be made.");
        }
    }

    public static Task<Collection?> FindAsync(
        IApplicationDbContext context, Guid userId, CancellationToken cancellationToken = default) =>
        context.Collections.FirstOrDefaultAsync(
            c => c.UserId == userId && c.IsDefault && c.Kind == CollectionKind.Wishes,
            cancellationToken);
}
