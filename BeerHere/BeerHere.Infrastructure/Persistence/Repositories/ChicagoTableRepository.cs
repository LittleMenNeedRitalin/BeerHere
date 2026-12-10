using BeerHere.Domain.Cards;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class ChicagoTableRepository(AppDbContext db) : IChicagoTableRepository
{
    public async Task AddAsync(ChicagoTable table, CancellationToken ct = default) => await db.ChicagoTables.AddAsync(table, ct);
    public Task<ChicagoTable?> GetAsync(Guid id, CancellationToken ct = default) => db.ChicagoTables.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<ChicagoTable>> ListForUserAsync(UserId user, int take, CancellationToken ct = default)
    {
        var id = user.Value.ToString();
        var all = await db.ChicagoTables.Where(t => t.InvitedIds.Contains(id)).ToListAsync(ct);   // the ids are kept as text, so the ones that mention this user are read
        return all.Where(t => t.Involves(user)).OrderByDescending(t => t.UpdatedAt).Take(take).ToList();
    }
}
