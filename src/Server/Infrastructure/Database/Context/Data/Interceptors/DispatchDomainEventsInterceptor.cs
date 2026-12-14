using System.Runtime.CompilerServices;
using K7.Server.Domain.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace K7.Server.Infrastructure.Database.Context.Data.Interceptors;

public class DispatchDomainEventsInterceptor : SaveChangesInterceptor
{
    private readonly IMediator _mediator;

    // Options may resolve this interceptor once (captive). Pending events must be per DbContext.
    // Each event keeps its entity: a failed save hands the events back, so a retry still sends them.
    private static readonly ConditionalWeakTable<DbContext, List<PendingEvent>> PendingByContext = new();

    public DispatchDomainEventsInterceptor(IMediator mediator)
    {
        _mediator = mediator;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        CollectDomainEvents(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        CollectDomainEvents(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        DispatchPending(eventData.Context).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await DispatchPending(eventData.Context);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        RestorePending(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        RestorePending(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private static void CollectDomainEvents(DbContext? context)
    {
        if (context is null)
            return;

        // Must run before save: Deleted entities leave the tracker after SaveChanges,
        // which previously dropped UserDeleted / revoke / review-delete events.
        var pending = PendingByContext.GetOrCreateValue(context);

        foreach (var entry in context.ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.Entity.DomainEvents.Count == 0)
                continue;

            pending.AddRange(entry.Entity.DomainEvents.Select(e => new PendingEvent(entry.Entity, e)));
            entry.Entity.ClearDomainEvents();
        }
    }

    private async Task DispatchPending(DbContext? context)
    {
        if (context is null || !PendingByContext.TryGetValue(context, out var pending) || pending.Count == 0)
            return;

        var events = pending.ToList();
        pending.Clear();

        foreach (var pendingEvent in events)
            await _mediator.Publish(pendingEvent.Event);
    }

    /// <summary>
    /// Nothing was saved: the events go back to their entities, so the next save of the same
    /// changes (a retry after a conflict) still publishes them.
    /// </summary>
    private static void RestorePending(DbContext? context)
    {
        if (context is null || !PendingByContext.TryGetValue(context, out var pending))
            return;

        foreach (var pendingEvent in pending)
            pendingEvent.Entity.AddDomainEvent(pendingEvent.Event);

        pending.Clear();
    }

    private sealed record PendingEvent(BaseEntity Entity, BaseEvent Event);
}
