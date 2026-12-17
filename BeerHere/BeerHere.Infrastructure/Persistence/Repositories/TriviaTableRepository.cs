using BeerHere.Domain.Trivia;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class TriviaTableRepository(AppDbContext db) : ITriviaTableRepository
{
    public async Task AddAsync(TriviaTable table, CancellationToken ct = default) => await db.TriviaTables.AddAsync(table, ct);
    public Task<TriviaTable?> GetAsync(Guid id, CancellationToken ct = default) => db.TriviaTables.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<TriviaTable>> ListForUserAsync(UserId user, int take, CancellationToken ct = default)
    {
        var id = user.Value.ToString();
        var all = await db.TriviaTables.Where(t => t.InvitedIds.Contains(id)).ToListAsync(ct);   // the ids are kept as text, so the ones that mention this user are read
        return all.Where(t => t.Involves(user)).OrderByDescending(t => t.UpdatedAt).Take(take).ToList();
    }
}
