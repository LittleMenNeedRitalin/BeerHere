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

    /// <summary>Open pings at a known bar whose start time has come and that nobody has been reminded about yet.</summary>
    Task<IReadOnlyList<Ping>> ListDueForCheckInPromptAsync(DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Pings at a known bar the user takes part in (created, or said "Going") whose start lies in the period.</summary>
    Task<IReadOnlyList<Ping>> ListForParticipantStartingBetweenAsync(UserId user, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    /// <summary>Active pings the user was added to by someone on them, soonest first.</summary>
    Task<IReadOnlyList<Ping>> ListActiveForGuestAsync(UserId user, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The ids of every ping the user is involved in (see <see cref="Ping.IsInvolved"/>), for sharing memories.</summary>
    Task<IReadOnlyList<Guid>> ListIdsInvolvingAsync(UserId user, CancellationToken ct = default);

    Task AddAsync(Ping ping, CancellationToken ct = default);
}
