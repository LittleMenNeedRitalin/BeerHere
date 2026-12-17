using BeerHere.Domain.Lingo;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class LingoProgressRepository(AppDbContext db) : ILingoProgressRepository
{
    public async Task<IReadOnlyList<LingoProgress>> ListForAsync(UserId user, CancellationToken ct = default) =>
        await db.LingoProgress.AsNoTracking().Where(p => p.UserId == user).OrderBy(p => p.Date).ToListAsync(ct);

    public async Task<IReadOnlyList<LingoProgress>> ListForManyAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default) =>
        await db.LingoProgress.AsNoTracking().Where(p => users.Contains(p.UserId)).OrderBy(p => p.Date).ToListAsync(ct);

    public Task<LingoProgress?> GetAsync(UserId user, DateOnly date, LingoKind kind, int level, CancellationToken ct = default) =>
        db.LingoProgress.FirstOrDefaultAsync(p => p.UserId == user && p.Date == date && p.Kind == kind && p.Level == level, ct);

    public async Task AddAsync(LingoProgress progress, CancellationToken ct = default) => await db.LingoProgress.AddAsync(progress, ct);
}
