using BeerHere.Domain.Users;

namespace BeerHere.Domain.Safety;

public interface ISafetyRepository
{
    Task<bool> IsBlockedEitherWayAsync(UserId a, UserId b, CancellationToken ct = default);

    /// <summary>Everyone the user has blocked or been blocked by.</summary>
    Task<IReadOnlyList<UserId>> ListBlockedEitherWayAsync(UserId user, CancellationToken ct = default);

    Task<IReadOnlyList<Block>> ListBlocksByAsync(UserId blocker, CancellationToken ct = default);
    Task<Block?> FindBlockAsync(UserId blocker, UserId blocked, CancellationToken ct = default);
    Task AddBlockAsync(Block block, CancellationToken ct = default);
    void RemoveBlock(Block block);

    Task AddReportAsync(Report report, CancellationToken ct = default);
    Task<int> CountDistinctReportersAsync(UserId reported, DateTimeOffset since, CancellationToken ct = default);
}
