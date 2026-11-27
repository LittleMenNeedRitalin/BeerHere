using BeerHere.Domain.Friendships;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class FriendshipRepository(AppDbContext db) : IFriendshipRepository
{
    public Task<Friendship?> GetAsync(FriendshipId id, CancellationToken ct = default) =>
        db.Friendships.FirstOrDefaultAsync(f => f.Id == id, ct);

    public Task<Friendship?> FindActiveBetweenAsync(UserId a, UserId b, CancellationToken ct = default) =>
        db.Friendships.FirstOrDefaultAsync(f =>
            f.Status != FriendshipStatus.Declined &&
            ((f.RequesterId == a && f.AddresseeId == b) || (f.RequesterId == b && f.AddresseeId == a)), ct);

    public async Task<IReadOnlyList<Friendship>> ListForUserAsync(UserId user, CancellationToken ct = default) =>
        await db.Friendships
            .Where(f => f.RequesterId == user || f.AddresseeId == user)
            .OrderByDescending(f => f.CreatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<UserId>> ListFriendIdsAsync(UserId user, CancellationToken ct = default)
    {
        var rows = await db.Friendships
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == user || f.AddresseeId == user))
            .Select(f => new { f.RequesterId, f.AddresseeId })
            .ToListAsync(ct);
        return rows.Select(r => r.RequesterId == user ? r.AddresseeId : r.RequesterId).ToList();
    }

    public async Task AddAsync(Friendship friendship, CancellationToken ct = default) =>
        await db.Friendships.AddAsync(friendship, ct);
}
