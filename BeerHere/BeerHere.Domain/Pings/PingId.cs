namespace BeerHere.Domain.Pings;

public readonly record struct PingId(Guid Value)
{
    public static PingId New() => new(Guid.NewGuid());
}
