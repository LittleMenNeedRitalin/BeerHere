using BeerHere.Domain.Pool;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class PoolRepository(AppDbContext db) : IPoolRepository
{
    public Task<PoolGame?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.PoolGames.FirstOrDefaultAsync(g => g.Id == id, ct);

    public async Task<IReadOnlyList<PoolGame>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default)
    {
        var mine = db.PoolGames.Where(g => g.PlayerOneId == user || g.PlayerTwoId == user);
        var open = await mine.Where(g => g.Status == PoolStatus.Invited || g.Status == PoolStatus.Active).ToListAsync(ct);
        var done = await mine.Where(g => g.Status == PoolStatus.Finished).OrderByDescending(g => g.UpdatedAt).Take(finishedTake).ToListAsync(ct);
        return [.. open, .. done];
    }

    public async Task<IReadOnlyList<PoolGame>> ListOpenAsync(CancellationToken ct = default) =>
        await db.PoolGames.Where(g => g.Status == PoolStatus.Invited || g.Status == PoolStatus.Active).ToListAsync(ct);

    public Task<int> CountOpenForUserAsync(UserId user, CancellationToken ct = default) =>
        db.PoolGames.CountAsync(g => (g.PlayerOneId == user || g.PlayerTwoId == user)
            && (g.Status == PoolStatus.Invited || g.Status == PoolStatus.Active), ct);

    public Task<PoolGame?> FindOpenBetweenAsync(UserId a, UserId b, CancellationToken ct = default) =>
        db.PoolGames.FirstOrDefaultAsync(g => ((g.PlayerOneId == a && g.PlayerTwoId == b) || (g.PlayerOneId == b && g.PlayerTwoId == a))
            && (g.Status == PoolStatus.Invited || g.Status == PoolStatus.Active), ct);

    public async Task AddAsync(PoolGame game, CancellationToken ct = default) => await db.PoolGames.AddAsync(game, ct);
}
