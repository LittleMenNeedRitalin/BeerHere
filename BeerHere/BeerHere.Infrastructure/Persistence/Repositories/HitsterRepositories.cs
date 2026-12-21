using BeerHere.Domain.Hitster;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class HitsterTableRepository(AppDbContext db) : IHitsterTableRepository
{
    public async Task AddAsync(HitsterTable table, CancellationToken ct = default) => await db.HitsterTables.AddAsync(table, ct);
    public Task<HitsterTable?> GetAsync(Guid id, CancellationToken ct = default) => db.HitsterTables.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<HitsterTable>> ListForUserAsync(UserId user, int take, CancellationToken ct = default)
    {
        var id = user.Value.ToString();
        var all = await db.HitsterTables.Where(t => t.InvitedIds.Contains(id)).ToListAsync(ct);   // the ids are kept as text, so the ones that mention this user are read
        return all.Where(t => t.Involves(user)).OrderByDescending(t => t.UpdatedAt).Take(take).ToList();
    }
}

internal sealed class HitsterTrackRepository(AppDbContext db) : IHitsterTrackRepository
{
    public async Task<IReadOnlyList<HitsterTrack>> ListAsync(CancellationToken ct = default) => await db.HitsterTracks.ToListAsync(ct);
    public Task<HitsterTrack?> GetAsync(string key, CancellationToken ct = default) => db.HitsterTracks.FirstOrDefaultAsync(t => t.Key == key, ct);
    public async Task AddAsync(HitsterTrack track, CancellationToken ct = default) => await db.HitsterTracks.AddAsync(track, ct);
    public void Remove(HitsterTrack track) => db.HitsterTracks.Remove(track);
}
