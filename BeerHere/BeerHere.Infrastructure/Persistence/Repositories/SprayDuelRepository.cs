using BeerHere.Domain.Fun;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class SprayDuelRepository(AppDbContext db) : ISprayDuelRepository
{
    public async Task AddAsync(SprayDuel duel, CancellationToken ct = default) => await db.SprayDuels.AddAsync(duel, ct);
    public Task<SprayDuel?> GetAsync(Guid id, CancellationToken ct = default) => db.SprayDuels.FirstOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<SprayDuel>> ListForUserAsync(UserId user, int take, CancellationToken ct = default)
    {
        var all = await db.SprayDuels.Where(d => d.ChallengerId == user || d.OpponentId == user).ToListAsync(ct);   // tracked, so an expiry can be saved
        return all.OrderByDescending(d => d.CreatedAt).Take(take).ToList();
    }
}
