using BeerHere.Domain.Shorts;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class ShortRepository(AppDbContext db) : IShortRepository
{
    public async Task AddAsync(Short film, CancellationToken ct = default) => await db.Shorts.AddAsync(film, ct);
    public Task<Short?> GetAsync(Guid id, CancellationToken ct = default) => db.Shorts.FirstOrDefaultAsync(s => s.Id == id, ct);
    public void Remove(Short film) => db.Shorts.Remove(film);

    public async Task<IReadOnlyList<Short>> ListByAsync(IReadOnlyCollection<UserId> authors, DateTimeOffset? before, int take, CancellationToken ct = default)
    {
        // SQLite keeps the times as numbers in order, so they are sorted and cut in memory after the authors are picked in the database
        var rows = await db.Shorts.AsNoTracking().Where(s => authors.Contains(s.AuthorId)).ToListAsync(ct);
        return rows.Where(s => before is null || s.CreatedAt < before).OrderByDescending(s => s.CreatedAt).Take(take).ToList();
    }

    public async Task<int> CountByAuthorSinceAsync(UserId author, DateTimeOffset since, CancellationToken ct = default) =>
        (await db.Shorts.AsNoTracking().Where(s => s.AuthorId == author).ToListAsync(ct)).Count(s => s.CreatedAt >= since);

    public Task<ShortLike?> FindLikeAsync(Guid shortId, UserId user, CancellationToken ct = default) =>
        db.ShortLikes.FirstOrDefaultAsync(l => l.ShortId == shortId && l.UserId == user, ct);

    public async Task AddLikeAsync(ShortLike like, CancellationToken ct = default) => await db.ShortLikes.AddAsync(like, ct);
    public void RemoveLike(ShortLike like) => db.ShortLikes.Remove(like);

    public async Task<IReadOnlyDictionary<Guid, int>> CountLikesAsync(IReadOnlyCollection<Guid> shortIds, CancellationToken ct = default) =>
        (await db.ShortLikes.AsNoTracking().Where(l => shortIds.Contains(l.ShortId)).Select(l => l.ShortId).ToListAsync(ct)).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());

    public async Task<IReadOnlySet<Guid>> LikedByAsync(UserId user, IReadOnlyCollection<Guid> shortIds, CancellationToken ct = default) =>
        (await db.ShortLikes.AsNoTracking().Where(l => l.UserId == user && shortIds.Contains(l.ShortId)).Select(l => l.ShortId).ToListAsync(ct)).ToHashSet();

    public async Task RemoveLikesOfAsync(Guid shortId, CancellationToken ct = default) =>
        db.ShortLikes.RemoveRange(await db.ShortLikes.Where(l => l.ShortId == shortId).ToListAsync(ct));
}
