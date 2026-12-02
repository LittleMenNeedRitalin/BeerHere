using BeerHere.Domain.Badges;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Friendships;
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

internal sealed class ActivityRepository(AppDbContext db) : IActivityRepository
{
    public async Task<IReadOnlyDictionary<UserId, ActivityCounts>> CountsAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default)
    {
        if (users.Count == 0) return new Dictionary<UserId, ActivityCounts>();

        var pings = await Grouped(db.Pings.Where(p => users.Contains(p.CreatorId)).Select(p => new Row { Id = p.CreatorId, At = p.CreatedAt }), ct);
        var messages = await Grouped(db.ChatMessages.Where(m => users.Contains(m.SenderId)).Select(m => new Row { Id = m.SenderId, At = m.SentAt }), ct);
        var reactions = await Grouped(db.StampReactions.Where(r => users.Contains(r.UserId)).Select(r => new Row { Id = r.UserId, At = r.CreatedAt }), ct);
        var arrivals = await Grouped(db.PingArrivals.Where(a => users.Contains(a.UserId)).Select(a => new Row { Id = a.UserId, At = a.At }), ct);

        var accepted = db.Friendships.Where(f => f.Status == FriendshipStatus.Accepted);
        var friends = await Grouped(
            accepted.Where(f => users.Contains(f.RequesterId)).Select(f => new Row { Id = f.RequesterId, At = f.CreatedAt })
                .Concat(accepted.Where(f => users.Contains(f.AddresseeId)).Select(f => new Row { Id = f.AddresseeId, At = f.CreatedAt })), ct);

        var finished = db.ChessGames.Where(g => g.Status == ChessGameStatus.Finished);
        var played = await Grouped(
            finished.Where(g => users.Contains(g.WhiteId)).Select(g => new Row { Id = g.WhiteId, At = g.UpdatedAt })
                .Concat(finished.Where(g => users.Contains(g.BlackId)).Select(g => new Row { Id = g.BlackId, At = g.UpdatedAt })), ct);
        var won = await Grouped(
            finished.Where(g => g.Result == ChessResult.WhiteWins && users.Contains(g.WhiteId)).Select(g => new Row { Id = g.WhiteId, At = g.UpdatedAt })
                .Concat(finished.Where(g => g.Result == ChessResult.BlackWins && users.Contains(g.BlackId)).Select(g => new Row { Id = g.BlackId, At = g.UpdatedAt })), ct);
        var moves = await Grouped(
            db.ChessGames.Where(g => g.Status != ChessGameStatus.Invited && users.Contains(g.WhiteId)).Select(g => new Row { Id = g.WhiteId, At = g.UpdatedAt })
                .Concat(db.ChessGames.Where(g => g.Status != ChessGameStatus.Invited && users.Contains(g.BlackId)).Select(g => new Row { Id = g.BlackId, At = g.UpdatedAt })), ct);

        return users.Distinct().ToDictionary(u => u, u =>
        {
            // being befriended is not something you did yourself, so friendships do not count as "last active"
            var last = new[] { pings, messages, reactions, arrivals, moves }
                .Select(g => g.TryGetValue(u, out var x) ? x.Last : (DateTimeOffset?)null)
                .Where(t => t is not null).DefaultIfEmpty(null).Max();
            return new ActivityCounts(
                pings.GetValueOrDefault(u).Count, messages.GetValueOrDefault(u).Count, reactions.GetValueOrDefault(u).Count,
                arrivals.GetValueOrDefault(u).Count, friends.GetValueOrDefault(u).Count,
                played.GetValueOrDefault(u).Count, won.GetValueOrDefault(u).Count, last);
        });
    }

    private sealed class Row { public UserId Id { get; init; } public DateTimeOffset At { get; init; } }

    private static async Task<Dictionary<UserId, (int Count, DateTimeOffset Last)>> Grouped(IQueryable<Row> rows, CancellationToken ct) =>
        (await rows.GroupBy(r => r.Id).Select(g => new { Id = g.Key, Count = g.Count(), Last = g.Max(r => r.At) }).ToListAsync(ct))
        .ToDictionary(x => x.Id, x => (x.Count, x.Last));
}
