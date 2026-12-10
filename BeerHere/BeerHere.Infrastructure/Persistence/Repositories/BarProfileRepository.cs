using BeerHere.Domain.Bars;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class BarProfileRepository(AppDbContext db) : IBarProfileRepository
{
    public Task<BarProfile?> GetAsync(string barId, CancellationToken ct = default) => db.BarProfiles.FirstOrDefaultAsync(p => p.BarId == barId, ct);
    public async Task<IReadOnlyList<BarProfile>> ListAsync(CancellationToken ct = default) => await db.BarProfiles.AsNoTracking().OrderBy(p => p.Name).ToListAsync(ct);
    public async Task AddAsync(BarProfile profile, CancellationToken ct = default) => await db.BarProfiles.AddAsync(profile, ct);
}
