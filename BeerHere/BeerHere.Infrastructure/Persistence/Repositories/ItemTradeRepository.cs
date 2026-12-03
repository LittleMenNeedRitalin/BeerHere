using BeerHere.Domain.Items;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class ItemTradeRepository(AppDbContext db) : IItemTradeRepository
{
    public Task<ItemTrade?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.ItemTrades.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<ItemTrade>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default)
    {
        var mine = db.ItemTrades.Where(t => t.FromId == user || t.ToId == user);
        var waiting = await mine.Where(t => t.Status == TradeStatus.Pending).ToListAsync(ct);
        var done = await mine.Where(t => t.Status != TradeStatus.Pending).OrderByDescending(t => t.UpdatedAt).Take(finishedTake).ToListAsync(ct);
        return [.. waiting, .. done];
    }

    public Task<int> CountPendingFromAsync(UserId user, CancellationToken ct = default) =>
        db.ItemTrades.CountAsync(t => t.FromId == user && t.Status == TradeStatus.Pending, ct);

    public async Task AddAsync(ItemTrade trade, CancellationToken ct = default) => await db.ItemTrades.AddAsync(trade, ct);
}
