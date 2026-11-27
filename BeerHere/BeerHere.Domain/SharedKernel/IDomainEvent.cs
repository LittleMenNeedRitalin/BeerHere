namespace BeerHere.Domain.SharedKernel;

public interface IDomainEvent
{
    DateTimeOffset OccurredOn { get; }
}
