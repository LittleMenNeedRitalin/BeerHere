namespace BeerHere.Domain.SharedKernel;

/// <summary>Implemented by aggregate roots so the unit of work can publish their events after a successful save.</summary>
public interface IHasDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
}
