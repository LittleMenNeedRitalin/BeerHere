using BeerHere.Domain.Social;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class StampReactionRepository(AppDbContext db) : IStampReactionRepository
{
    public async Task<IReadOnlyList<StampReaction>> ListForStampsAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default) =>
        stampIds.Count == 0 ? [] : await db.StampReactions.AsNoTracking().Where(r => stampIds.Contains(r.StampId)).ToListAsync(ct);

    public Task<StampReaction?> FindAsync(Guid stampId, UserId user, CancellationToken ct = default) =>
        db.StampReactions.FirstOrDefaultAsync(r => r.StampId == stampId && r.UserId == user, ct);

    public async Task AddAsync(StampReaction reaction, CancellationToken ct = default) => await db.StampReactions.AddAsync(reaction, ct);
    public void Remove(StampReaction reaction) => db.StampReactions.Remove(reaction);
}

internal sealed class PingArrivalRepository(AppDbContext db) : IPingArrivalRepository
{
    public async Task<IReadOnlyList<PingArrival>> ListForPingsAsync(IReadOnlyCollection<Guid> pingIds, CancellationToken ct = default) =>
        pingIds.Count == 0 ? [] : await db.PingArrivals.AsNoTracking().Where(a => pingIds.Contains(a.PingId)).ToListAsync(ct);

    public Task<PingArrival?> FindAsync(Guid pingId, UserId user, CancellationToken ct = default) =>
        db.PingArrivals.FirstOrDefaultAsync(a => a.PingId == pingId && a.UserId == user, ct);

    public async Task AddAsync(PingArrival arrival, CancellationToken ct = default) => await db.PingArrivals.AddAsync(arrival, ct);
    public void Remove(PingArrival arrival) => db.PingArrivals.Remove(arrival);
}

internal sealed class FriendGroupRepository(AppDbContext db) : IFriendGroupRepository
{
    public async Task<IReadOnlyList<FriendGroup>> ListForOwnerAsync(UserId owner, CancellationToken ct = default) =>
        await db.FriendGroups.AsNoTracking().Include(g => g.Members).Where(g => g.OwnerId == owner).OrderBy(g => g.Name).ToListAsync(ct);

    public Task<FriendGroup?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.FriendGroups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id, ct);

    public async Task AddAsync(FriendGroup group, CancellationToken ct = default) => await db.FriendGroups.AddAsync(group, ct);
    public void Remove(FriendGroup group) => db.FriendGroups.Remove(group);
}
