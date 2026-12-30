using BeerHere.Domain.Badges;
using BeerHere.Domain.Chat;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetAsync(UserId id, CancellationToken ct = default) =>
        db.DomainUsers.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> ListAllAsync(CancellationToken ct = default) =>
        await db.DomainUsers.Where(u => u.Id != User.BotId).ToListAsync(ct);   // the computer opponent is not a person

    public async Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await db.DomainUsers.Where(u => ids.Contains(u.Id)).ToListAsync(ct);

    public Task<User?> GetByInviteCodeAsync(string code, CancellationToken ct = default) =>
        db.DomainUsers.FirstOrDefaultAsync(u => u.InviteCode == code, ct);

    public async Task<IReadOnlyList<User>> SearchByNameAsync(string term, int take, CancellationToken ct = default)
    {
        var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        return await db.DomainUsers
            .Where(u => u.Id != User.BotId && EF.Functions.Like(u.DisplayName, pattern, "\\"))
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

    public async Task<IReadOnlyList<User>> ListDachshundAsync(CancellationToken ct = default) =>
        await db.DomainUsers.Where(u => u.DachshundTheme).ToListAsync(ct);

    public async Task<IReadOnlyList<User>> ListLingoAccessAsync(CancellationToken ct = default) =>
        await db.DomainUsers.Where(u => u.LingoAccess).ToListAsync(ct);

    public async Task<IReadOnlyList<User>> ListInnerCircleAsync(CancellationToken ct = default) =>
        await db.DomainUsers.Where(u => u.InnerCircle).ToListAsync(ct);

    public async Task AddAsync(User user, CancellationToken ct = default) =>
        await db.DomainUsers.AddAsync(user, ct);
}

internal sealed class InviteRedemptionRepository(AppDbContext db) : IInviteRedemptionRepository
{
    public Task<bool> ExistsForInviteeAsync(UserId invitee, CancellationToken ct = default) =>
        db.InviteRedemptions.AnyAsync(r => r.InviteeId == invitee, ct);

    public Task<int> CountForInviterAsync(UserId inviter, CancellationToken ct = default) =>
        db.InviteRedemptions.CountAsync(r => r.InviterId == inviter, ct);

    public async Task<IReadOnlyDictionary<UserId, int>> CountsForInvitersAsync(IReadOnlyCollection<UserId> inviters, CancellationToken ct = default) =>
        inviters.Count == 0 ? new Dictionary<UserId, int>() :
        (await db.InviteRedemptions.Where(r => inviters.Contains(r.InviterId))
            .GroupBy(r => r.InviterId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct))
        .ToDictionary(x => x.Id, x => x.Count);

    public async Task AddAsync(InviteRedemption redemption, CancellationToken ct = default) =>
        await db.InviteRedemptions.AddAsync(redemption, ct);
}

internal sealed class BarStampRepository(AppDbContext db) : IBarStampRepository
{
    public async Task<IReadOnlyList<BarStamp>> ListForUserAsync(UserId user, CancellationToken ct = default) =>
        await db.BarStamps.AsNoTracking().Where(s => s.UserId == user).OrderBy(s => s.StampedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<BarStamp>> ListForUsersAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default) =>
        users.Count == 0 ? [] : await db.BarStamps.AsNoTracking().Where(s => users.Contains(s.UserId)).ToListAsync(ct);

    public Task<bool> ExistsAsync(UserId user, string barId, DateOnly day, CancellationToken ct = default) =>
        db.BarStamps.AnyAsync(s => s.UserId == user && s.BarId == barId && s.Day == day, ct);

    public async Task<IReadOnlyList<BarStamp>> ListForPingAsync(Guid pingId, CancellationToken ct = default) =>
        await db.BarStamps.AsNoTracking().Where(s => s.PingId == pingId).ToListAsync(ct);

    public async Task<IReadOnlyList<BarStamp>> ListForPingsAsync(IReadOnlyCollection<Guid> pingIds, CancellationToken ct = default) =>
        pingIds.Count == 0 ? [] : await db.BarStamps.AsNoTracking().Where(s => s.PingId != null && pingIds.Contains(s.PingId.Value)).ToListAsync(ct);

    public async Task AddAsync(BarStamp stamp, CancellationToken ct = default) =>
        await db.BarStamps.AddAsync(stamp, ct);
}

internal sealed class ChatRepository(AppDbContext db) : IChatRepository
{
    public async Task<IReadOnlyList<ChatMessage>> ListConversationAsync(UserId a, UserId b, int take, CancellationToken ct = default)
    {
        var latest = await db.ChatMessages
            .Where(m => (m.SenderId == a && m.RecipientId == b) || (m.SenderId == b && m.RecipientId == a))
            .OrderByDescending(m => m.SentAt).Take(take).ToListAsync(ct);
        latest.Reverse();
        return latest;
    }

    public async Task<IReadOnlyList<ChatMessage>> ListRecentAsync(UserId user, int take, CancellationToken ct = default) =>
        await db.ChatMessages.AsNoTracking()
            .Where(m => m.SenderId == user || m.RecipientId == user)
            .OrderByDescending(m => m.SentAt).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<UserId, int>> UnreadBySenderAsync(UserId user, CancellationToken ct = default) =>
        (await db.ChatMessages.Where(m => m.RecipientId == user && m.ReadAt == null)
            .GroupBy(m => m.SenderId).Select(g => new { Sender = g.Key, Count = g.Count() }).ToListAsync(ct))
        .ToDictionary(x => x.Sender, x => x.Count);

    public Task<int> CountSentSinceAsync(UserId sender, DateTimeOffset since, CancellationToken ct = default) =>
        db.ChatMessages.CountAsync(m => m.SenderId == sender && m.SentAt >= since, ct);

    public async Task MarkReadAsync(UserId reader, UserId partner, DateTimeOffset now, CancellationToken ct = default)
    {
        var unread = await db.ChatMessages.Where(m => m.RecipientId == reader && m.SenderId == partner && m.ReadAt == null).ToListAsync(ct);
        foreach (var m in unread) m.MarkRead(now);
    }

    public async Task AddAsync(ChatMessage message, CancellationToken ct = default) =>
        await db.ChatMessages.AddAsync(message, ct);
}

internal sealed class StampPhotoRepository(AppDbContext db) : IStampPhotoRepository
{
    public Task<StampPhoto?> GetAsync(Guid stampId, CancellationToken ct = default) =>
        db.StampPhotos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == stampId, ct);

    public Task<StampPhotoInfo?> GetInfoAsync(Guid stampId, CancellationToken ct = default) =>
        db.StampPhotos.AsNoTracking().Where(p => p.Id == stampId).Select(p => new StampPhotoInfo(p.UserId, p.PingId, p.ContentType)).FirstOrDefaultAsync(ct);

    public Task<byte[]?> GetThumbAsync(Guid stampId, CancellationToken ct = default) =>
        db.StampPhotos.AsNoTracking().Where(p => p.Id == stampId).Select(p => p.Thumb).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlySet<Guid>> WithThumbnailAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default) =>
        stampIds.Count == 0 ? new HashSet<Guid>()
        : (await db.StampPhotos.AsNoTracking().Where(p => stampIds.Contains(p.Id) && p.Thumb != null).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

    public Task<StampPhoto?> GetForUpdateAsync(Guid stampId, CancellationToken ct = default) =>
        db.StampPhotos.FirstOrDefaultAsync(p => p.Id == stampId, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> ContentTypesAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default) =>
        stampIds.Count == 0 ? new Dictionary<Guid, string>()
        : await db.StampPhotos.AsNoTracking().Where(p => stampIds.Contains(p.Id)).Select(p => new { p.Id, p.ContentType }).ToDictionaryAsync(x => x.Id, x => x.ContentType, ct);

    public async Task AddAsync(StampPhoto photo, CancellationToken ct = default) =>
        await db.StampPhotos.AddAsync(photo, ct);
}
