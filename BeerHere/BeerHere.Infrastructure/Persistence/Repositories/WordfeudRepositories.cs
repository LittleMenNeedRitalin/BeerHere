using BeerHere.Domain.Users;
using BeerHere.Domain.Wordfeud;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class WordfeudMatchRepository(AppDbContext db) : IWordfeudMatchRepository
{
    public async Task AddAsync(WordfeudMatch match, CancellationToken ct = default) => await db.WordfeudMatches.AddAsync(match, ct);
    public Task<WordfeudMatch?> GetAsync(Guid id, CancellationToken ct = default) => db.WordfeudMatches.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<WordfeudMatch>> ListForUserAsync(UserId user, int take, CancellationToken ct = default) =>
        await db.WordfeudMatches.Where(m => m.PlayerA == user || m.PlayerB == user).OrderByDescending(m => m.UpdatedAt).Take(take).ToListAsync(ct);
}
