using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Users;

public interface IUserRepository
{
    Task<User?> GetAsync(UserId id, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default);
    Task<User?> GetByInviteCodeAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<User>> SearchByNameAsync(string term, int take, CancellationToken ct = default);

    /// <summary>
    /// Users who opted in to random pings, are not restricted and have a recent position within
    /// <paramref name="maxKm"/> of the point. Each user's own radius is checked by the caller.
    /// </summary>
    Task<IReadOnlyList<User>> ListOpenToRandomNearAsync(GeoPosition center, double maxKm, DateTimeOffset freshSince, CancellationToken ct = default);

    Task<IReadOnlyList<User>> ListSuperAdminsAsync(CancellationToken ct = default);

    /// <summary>Everyone who has the dachshund look (tracked).</summary>
    Task<IReadOnlyList<User>> ListDachshundAsync(CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListLingoAccessAsync(CancellationToken ct = default);

    /// <summary>The owner's inner circle (tracked).</summary>
    Task<IReadOnlyList<User>> ListInnerCircleAsync(CancellationToken ct = default);

    /// <summary>Everyone (tracked, so changes can be saved). Used by the rank announcer.</summary>
    Task<IReadOnlyList<User>> ListAllAsync(CancellationToken ct = default);

    Task AddAsync(User user, CancellationToken ct = default);
}
