using BeerHere.Domain.SharedKernel;

namespace BeerHere.Application.Events;

/// <summary>Reacts to a domain event after the change that raised it has been saved.</summary>
public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken ct);
}

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IEnumerable<IDomainEvent> events, CancellationToken ct = default);
}
