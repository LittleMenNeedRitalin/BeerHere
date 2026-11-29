using BeerHere.Domain.Badges;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetAsync(UserId id, CancellationToken ct = default) =>
        db.DomainUsers.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await db.DomainUsers.Where(u => ids.Contains(u.Id)).ToListAsync(ct);

    public Task<User?> GetByInviteCodeAsync(string code, CancellationToken ct = default) =>
        db.DomainUsers.FirstOrDefaultAsync(u => u.InviteCode == code, ct);

    public async Task<IReadOnlyList<User>> SearchByNameAsync(string term, int take, CancellationToken ct = default)
    {
        var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        return await db.DomainUsers
            .Where(u => EF.Functions.Like(u.DisplayName, pattern, "\\"))
            .OrderBy(u => u.DisplayName)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<User>> ListOpenToRandomNearAsync(
        GeoPosition center, double maxKm, DateTimeOffset freshSince, CancellationToken ct = default)
    {
        // Cheap bounding box in the database; exact distance is checked by the caller.
        var dLat = maxKm / 111.0;
        var dLon = maxKm / (111.0 * Math.Max(0.01, Math.Cos(center.Latitude * Math.PI / 180)));
        double south = center.Latitude - dLat, north = center.Latitude + dLat;
        double west = center.Longitude - dLon, east = center.Longitude + dLon;

        return await db.DomainUsers.AsNoTracking()
            .Where(u => u.OpenToRandom && !u.RandomPingsRestricted
                        && u.PositionUpdatedAt != null && u.PositionUpdatedAt >= freshSince
                        && u.LastKnownPosition != null
                        && u.LastKnownPosition!.Latitude >= south && u.LastKnownPosition!.Latitude <= north
                        && u.LastKnownPosition!.Longitude >= west && u.LastKnownPosition!.Longitude <= east)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<User>> ListSuperAdminsAsync(CancellationToken ct = default) =>
        await db.DomainUsers.Where(u => u.IsSuperAdmin).ToListAsync(ct);

    public async Task AddAsync(User user, CancellationToken ct = default) =>
        await db.DomainUsers.AddAsync(user, ct);
}

internal sealed class InviteRedemptionRepository(AppDbContext db) : IInviteRedemptionRepository
{
    public Task<bool> ExistsForInviteeAsync(UserId invitee, CancellationToken ct = default) =>
        db.InviteRedemptions.AnyAsync(r => r.InviteeId == invitee, ct);

    public Task<int> CountForInviterAsync(UserId inviter, CancellationToken ct = default) =>
        db.InviteRedemptions.CountAsync(r => r.InviterId == inviter, ct);

    public async Task AddAsync(InviteRedemption redemption, CancellationToken ct = default) =>
        await db.InviteRedemptions.AddAsync(redemption, ct);
}

internal sealed class BarStampRepository(AppDbContext db) : IBarStampRepository
{
    public async Task<IReadOnlyList<BarStamp>> ListForUserAsync(UserId user, CancellationToken ct = default) =>
        await db.BarStamps.AsNoTracking().Where(s => s.UserId == user).OrderBy(s => s.StampedAt).ToListAsync(ct);

    public Task<bool> ExistsAsync(UserId user, string barId, DateOnly day, CancellationToken ct = default) =>
        db.BarStamps.AnyAsync(s => s.UserId == user && s.BarId == barId && s.Day == day, ct);

    public async Task AddAsync(BarStamp stamp, CancellationToken ct = default) =>
        await db.BarStamps.AddAsync(stamp, ct);
}
