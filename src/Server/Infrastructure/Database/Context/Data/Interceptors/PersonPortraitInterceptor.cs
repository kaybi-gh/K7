using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace K7.Server.Infrastructure.Database.Context.Data.Interceptors;

/// <summary>
/// A person has one portrait (unique <c>MetadataPictures.PersonId</c>). Two background tasks
/// that meet the same person (a voice actor of a series and of a movie scanned at once) may
/// each find them without a portrait and each add one: the second save then failed and its
/// whole refresh with it. Before a save, a portrait added for a person who has one in the
/// database since (or a second one added in the same save) is dropped, and the person keeps
/// the one already there. Its creation event goes with it: no second download is queued.
/// Registered before <see cref="DispatchDomainEventsInterceptor"/>, which collects the events.
/// </summary>
public class PersonPortraitInterceptor(ILogger<PersonPortraitInterceptor> logger) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
            ReconcileAsync(context, sync: true, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
            await ReconcileAsync(context, sync: false, cancellationToken);
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private async Task ReconcileAsync(DbContext context, bool sync, CancellationToken cancellationToken)
    {
        // The person of a portrait set through its navigation is known once changes are detected.
        if (context.ChangeTracker.AutoDetectChangesEnabled)
            context.ChangeTracker.DetectChanges();

        var added = context.ChangeTracker.Entries<MetadataPicture>()
            .Where(e => e.State == EntityState.Added && e.Entity.PersonId is not null)
            .ToList();
        if (added.Count == 0)
            return;

        // A person added in this save has nothing in the database yet.
        var existingPersonIds = added
            .Select(e => e.Entity.PersonId!.Value)
            .Distinct()
            .Where(id => context.ChangeTracker.Entries<Person>()
                .FirstOrDefault(p => p.Entity.Id == id)?.State is not EntityState.Added)
            .ToList();

        var stored = new Dictionary<Guid, Guid>();
        if (existingPersonIds.Count > 0)
        {
            var query = context.Set<MetadataPicture>()
                .AsNoTracking()
                .Where(p => p.PersonId != null && existingPersonIds.Contains(p.PersonId.Value))
                .Select(p => new { p.Id, PersonId = p.PersonId!.Value });
            var rows = sync ? query.ToList() : await query.ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                // A portrait this save deletes or moves away leaves the place free.
                var tracked = context.ChangeTracker.Entries<MetadataPicture>()
                    .FirstOrDefault(e => e.Entity.Id == row.Id);
                if (tracked is { State: EntityState.Deleted } || tracked?.Entity.PersonId is { } moved && moved != row.PersonId)
                    continue;

                stored.TryAdd(row.PersonId, row.Id);
            }
        }

        var kept = new Dictionary<Guid, MetadataPicture>();
        foreach (var entry in added)
        {
            var personId = entry.Entity.PersonId!.Value;
            if (stored.TryGetValue(personId, out var storedId))
            {
                await KeepStoredAsync(context, entry, personId, storedId, sync, cancellationToken);
                continue;
            }

            // Two portraits added for one person in the same save: the one the person points
            // to stays, else the first.
            var person = FindPerson(context, personId);
            var first = person?.PortraitPicture is { } current
                && added.Any(e => ReferenceEquals(e.Entity, current)) ? current : entry.Entity;
            if (!kept.TryAdd(personId, first) || !ReferenceEquals(kept[personId], entry.Entity))
                Drop(context, entry, personId, kept[personId]);
        }
    }

    private async Task KeepStoredAsync(
        DbContext context,
        EntityEntry<MetadataPicture> entry,
        Guid personId,
        Guid storedId,
        bool sync,
        CancellationToken cancellationToken)
    {
        var storedPicture = sync
            ? context.Set<MetadataPicture>().Find(storedId)
            : await context.Set<MetadataPicture>().FindAsync([storedId], cancellationToken);
        Drop(context, entry, personId, storedPicture);
    }

    private void Drop(DbContext context, EntityEntry<MetadataPicture> entry, Guid personId, MetadataPicture? keep)
    {
        var dropped = entry.Entity;
        var person = FindPerson(context, personId);
        if (person is not null && ReferenceEquals(person.PortraitPicture, dropped))
            person.PortraitPicture = keep;

        dropped.ClearDomainEvents();
        entry.State = EntityState.Detached;

        logger.LogInformation(
            "Kept the portrait person {PersonId} already has instead of adding another one from {RemoteUri}",
            personId,
            dropped.OriginalRemoteUri);
    }

    private static Person? FindPerson(DbContext context, Guid personId) =>
        context.ChangeTracker.Entries<Person>().FirstOrDefault(p => p.Entity.Id == personId)?.Entity;
}
