using BeerHere.Domain.Items;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class InventoryRepository(AppDbContext db) : IInventoryRepository
{
    public Task<InventoryItem?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<IReadOnlyList<InventoryItem>> ListForUserAsync(UserId owner, CancellationToken ct = default) =>
        await db.InventoryItems.Where(i => i.OwnerId == owner).ToListAsync(ct);

    public async Task AddAsync(InventoryItem item, CancellationToken ct = default) => await db.InventoryItems.AddAsync(item, ct);

    public void Remove(InventoryItem item) => db.InventoryItems.Remove(item);
}
