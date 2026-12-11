using BeerHere.Domain.Clips;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class ClipRepository(AppDbContext db) : IClipRepository
{
    public async Task AddAsync(Clip clip, CancellationToken ct = default) => await db.Clips.AddAsync(clip, ct);
    public Task<Clip?> GetAsync(Guid id, CancellationToken ct = default) => db.Clips.FirstOrDefaultAsync(c => c.Id == id, ct);
    public Task<Clip?> FindAsync(string provider, string externalId, CancellationToken ct = default) => db.Clips.FirstOrDefaultAsync(c => c.Provider == provider && c.ExternalId == externalId, ct);
    public void Remove(Clip clip) => db.Clips.Remove(clip);
    public async Task<IReadOnlyList<Clip>> ListAsync(ClipStatus status, CancellationToken ct = default) => await db.Clips.AsNoTracking().Where(c => c.Status == status).ToListAsync(ct);

    public Task<ClipCheer?> FindCheerAsync(Guid clipId, UserId user, CancellationToken ct = default) => db.ClipCheers.FirstOrDefaultAsync(c => c.ClipId == clipId && c.UserId == user, ct);
    public async Task AddCheerAsync(ClipCheer cheer, CancellationToken ct = default) => await db.ClipCheers.AddAsync(cheer, ct);
    public void RemoveCheer(ClipCheer cheer) => db.ClipCheers.Remove(cheer);

    public async Task<IReadOnlyDictionary<Guid, int>> CountCheersAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        (await db.ClipCheers.AsNoTracking().Where(c => ids.Contains(c.ClipId)).Select(c => c.ClipId).ToListAsync(ct)).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());

    public async Task<IReadOnlySet<Guid>> CheeredByAsync(UserId user, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        (await db.ClipCheers.AsNoTracking().Where(c => c.UserId == user && ids.Contains(c.ClipId)).Select(c => c.ClipId).ToListAsync(ct)).ToHashSet();

    public Task<bool> HasReportedAsync(Guid clipId, UserId user, CancellationToken ct = default) => db.ClipReports.AnyAsync(r => r.ClipId == clipId && r.UserId == user, ct);
    public async Task AddReportAsync(ClipReport report, CancellationToken ct = default) => await db.ClipReports.AddAsync(report, ct);
    public Task<int> CountReportsAsync(Guid clipId, CancellationToken ct = default) => db.ClipReports.CountAsync(r => r.ClipId == clipId, ct);

    public async Task RemoveAllOfAsync(Guid clipId, CancellationToken ct = default)
    {
        db.ClipReports.RemoveRange(await db.ClipReports.Where(r => r.ClipId == clipId).ToListAsync(ct));
    }
}
