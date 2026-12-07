using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public async Task AddAsync(Notification notification, CancellationToken ct = default) =>
        await db.Notifications.AddAsync(notification, ct);

    public async Task<IReadOnlyList<Notification>> ListForUserAsync(UserId user, int take, CancellationToken ct = default) =>
        await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == user)
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public Task<int> CountUnreadAsync(UserId user, CancellationToken ct = default) =>
        db.Notifications.CountAsync(n => n.RecipientId == user && n.ReadAt == null, ct);

    public async Task MarkReadForLinkAsync(UserId user, string link, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Notifications
            .Where(n => n.RecipientId == user && n.Link == link && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);

    public async Task MarkAllReadAsync(UserId user, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Notifications
            .Where(n => n.RecipientId == user && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
}

internal sealed class NotificationPreferenceRepository(AppDbContext db) : INotificationPreferenceRepository
{
    public Task<NotificationPreference?> GetAsync(UserId user, CancellationToken ct = default) =>
        db.NotificationPreferences.FirstOrDefaultAsync(p => p.UserId == user, ct);

    public async Task AddAsync(NotificationPreference preference, CancellationToken ct = default) =>
        await db.NotificationPreferences.AddAsync(preference, ct);

    public async Task<IReadOnlyDictionary<UserId, NotificationPreference>> GetManyAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default) =>
        (await db.NotificationPreferences.AsNoTracking().Where(p => users.Contains(p.UserId)).ToListAsync(ct)).ToDictionary(p => p.UserId);
}

internal sealed class SafetyRepository(AppDbContext db) : ISafetyRepository
{
    public Task<bool> IsBlockedEitherWayAsync(UserId a, UserId b, CancellationToken ct = default) =>
        db.Blocks.AnyAsync(x => (x.BlockerId == a && x.BlockedId == b) || (x.BlockerId == b && x.BlockedId == a), ct);

    public async Task<IReadOnlyList<UserId>> ListBlockedEitherWayAsync(UserId user, CancellationToken ct = default)
    {
        var rows = await db.Blocks.AsNoTracking()
            .Where(x => x.BlockerId == user || x.BlockedId == user)
            .Select(x => new { x.BlockerId, x.BlockedId })
            .ToListAsync(ct);
        return rows.Select(r => r.BlockerId == user ? r.BlockedId : r.BlockerId).Distinct().ToList();
    }

    public async Task<IReadOnlyList<Block>> ListBlocksByAsync(UserId blocker, CancellationToken ct = default) =>
        await db.Blocks.AsNoTracking().Where(x => x.BlockerId == blocker).OrderBy(x => x.CreatedAt).ToListAsync(ct);

    public Task<Block?> FindBlockAsync(UserId blocker, UserId blocked, CancellationToken ct = default) =>
        db.Blocks.FirstOrDefaultAsync(x => x.BlockerId == blocker && x.BlockedId == blocked, ct);

    public async Task AddBlockAsync(Block block, CancellationToken ct = default) =>
        await db.Blocks.AddAsync(block, ct);

    public void RemoveBlock(Block block) => db.Blocks.Remove(block);

    public async Task AddReportAsync(Report report, CancellationToken ct = default) =>
        await db.Reports.AddAsync(report, ct);

    public Task<int> CountDistinctReportersAsync(UserId reported, DateTimeOffset since, CancellationToken ct = default) =>
        db.Reports.Where(r => r.ReportedId == reported && r.CreatedAt >= since)
            .Select(r => r.ReporterId).Distinct().CountAsync(ct);
}

internal sealed class PushSubscriptionRepository(AppDbContext db) : IPushSubscriptionRepository
{
    public async Task<IReadOnlyList<PushSubscription>> ListForUserAsync(UserId user, CancellationToken ct = default) =>
        await db.PushSubscriptions.Where(s => s.UserId == user).ToListAsync(ct);

    public Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken ct = default) =>
        db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);

    public async Task AddAsync(PushSubscription subscription, CancellationToken ct = default) =>
        await db.PushSubscriptions.AddAsync(subscription, ct);

    public void Remove(PushSubscription subscription) => db.PushSubscriptions.Remove(subscription);
}
