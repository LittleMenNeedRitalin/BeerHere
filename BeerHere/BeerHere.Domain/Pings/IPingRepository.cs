using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

public interface IPingRepository
{
    Task<Ping?> GetAsync(PingId id, CancellationToken ct = default);

    /// <summary>Active (open, not yet started) pings created by any of the given users, soonest first.</summary>
    Task<IReadOnlyList<Ping>> ListActiveByCreatorsAsync(IReadOnlyCollection<UserId> creators, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Active pings meant for strangers (audience Random or FriendsAndRandom), soonest first.</summary>
    Task<IReadOnlyList<Ping>> ListActiveRandomAsync(DateTimeOffset now, CancellationToken ct = default);

    /// <summary>How many pings to strangers the user created since the given time (for rate limiting).</summary>
    Task<int> CountRandomByCreatorSinceAsync(UserId creator, DateTimeOffset since, CancellationToken ct = default);

    /// <summary>Open pings at a known bar (with an external id) whose start time lies in the given period.</summary>
    Task<IReadOnlyList<Ping>> ListStartedAtBarsBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    Task AddAsync(Ping ping, CancellationToken ct = default);
}
