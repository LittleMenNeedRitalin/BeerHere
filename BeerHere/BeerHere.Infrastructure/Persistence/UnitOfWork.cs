using BeerHere.Application.Events;
using BeerHere.Domain.SharedKernel;

namespace BeerHere.Infrastructure.Persistence;

/// <summary>
/// Saves changes, and only after a successful save publishes the domain events the aggregates raised.
/// Handler failures are logged by the dispatcher and never undo the saved change.
/// </summary>
internal sealed class UnitOfWork(AppDbContext db, IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var changes = await db.SaveChangesAsync(ct);

        var aggregates = db.ChangeTracker.Entries<IHasDomainEvents>().Select(e => e.Entity).Where(a => a.DomainEvents.Count > 0).ToList();
        var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
        foreach (var a in aggregates) a.ClearDomainEvents(); // before dispatching: handlers may save again

        if (events.Count > 0) await dispatcher.DispatchAsync(events, ct);
        return changes;
    }
}
