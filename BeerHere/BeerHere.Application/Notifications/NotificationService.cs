using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.Logging;

namespace BeerHere.Application.Notifications;

public sealed class NotificationService(
    INotificationRepository notifications,
    INotificationPreferenceRepository preferences,
    BeerHere.Application.Common.IReadCache cache,
    IPushSubscriptionRepository subscriptions,
    IUnitOfWork unitOfWork,
    IRealtimeHub hub,
    IPushSender pushSender,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    /// <summary>The most push messages one person gets in an hour. More than that still reach the inbox, just quietly.</summary>
    public const int MaxPushesPerHour = 6;

    /// <summary>The same message to the same person within this time is not sent twice.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(2);

    public Task NotifyAsync(UserId recipient, NotificationKind kind, string title, string body, string link, CancellationToken ct = default, TimeSpan? dedupeFor = null) =>
        NotifyManyAsync([recipient], kind, title, body, link, ct, dedupeFor);

    /// <summary>
    /// Sends a notification to each recipient, as they want it. A category they have turned off is not sent at all. A message they just got
    /// is not repeated (for <paramref name="dedupeFor"/>, or two minutes if not said). It goes to the inbox and to open tabs; web push is left
    /// out during their quiet hours, while they are looking at the app, and when they have already had too many pushes this hour.
    /// </summary>
    public async Task NotifyManyAsync(IEnumerable<UserId> recipients, NotificationKind kind, string title, string body, string link, CancellationToken ct = default, TimeSpan? dedupeFor = null)
    {
        var now = clock.GetUtcNow();
        var category = NotificationCategories.For(kind, link);
        var wanted = recipients.Distinct().ToList();
        var prefs = await PreferencesOfAsync(wanted, ct);

        var created = new List<(Notification Note, bool Push)>();
        foreach (var recipient in wanted)
        {
            var pref = prefs.GetValueOrDefault(recipient);
            if (pref is not null && pref.IsMuted(category)) continue;

            var recent = (await notifications.ListForUserAsync(recipient, 40, ct)).Where(x => now - x.CreatedAt < TimeSpan.FromHours(1)).ToList();
            var window = dedupeFor ?? DuplicateWindow;
            if (recent.Any(x => x.Title == title && x.Body == body && x.Link == link && now - x.CreatedAt < window)) continue;

            var push = !(pref?.IsQuiet(now) ?? false) && !hub.IsViewing(recipient) && recent.Count < MaxPushesPerHour;
            var n = Notification.Create(recipient, kind, title, body, link, now);
            await notifications.AddAsync(n, ct);
            created.Add((n, push));
        }
        if (created.Count == 0) return;

        await unitOfWork.SaveChangesAsync(ct);

        foreach (var (n, push) in created)
        {
            hub.Publish(n.RecipientId, ToDto(n));
            if (push) await SendPushAsync(n, ct);
        }
    }

    private const string PrefGroup = "notification-prefs";
    private sealed record PrefBox(NotificationPreference? Pref);

    /// <summary>The saved choices of these people, from memory when they were read in the last few minutes (people with none saved are remembered too).</summary>
    private async Task<IReadOnlyDictionary<UserId, NotificationPreference>> PreferencesOfAsync(IReadOnlyCollection<UserId> users, CancellationToken ct)
    {
        var found = new Dictionary<UserId, NotificationPreference>();
        var missing = new List<UserId>();
        foreach (var user in users)
            if (cache.TryGet(PrefGroup, user.Value.ToString(), out PrefBox? box) && box is not null) { if (box.Pref is not null) found[user] = box.Pref; }
            else missing.Add(user);

        if (missing.Count > 0)
        {
            var read = await preferences.GetManyAsync(missing, ct);   // read without tracking, so they are safe to keep
            foreach (var user in missing)
            {
                var pref = read.GetValueOrDefault(user);
                cache.Set(PrefGroup, user.Value.ToString(), new PrefBox(pref), TimeSpan.FromMinutes(5));
                if (pref is not null) found[user] = pref;
            }
        }
        return found;
    }

    // ---- What a person wants to hear about ----

    public async Task<NotificationPrefsView> GetPreferencesAsync(UserId user, CancellationToken ct = default)
    {
        var pref = await preferences.GetAsync(user, ct) ?? NotificationPreference.Default(user);
        return new NotificationPrefsView(pref.Muted, pref.QuietFromHour, pref.QuietToHour, pref.ShareCheckIns);
    }

    public async Task SetPreferencesAsync(UserId user, NotificationCategory muted, int? quietFrom, int? quietTo, bool shareCheckIns, CancellationToken ct = default)
    {
        var pref = await preferences.GetAsync(user, ct);
        if (pref is null) { pref = NotificationPreference.Default(user); await preferences.AddAsync(pref, ct); }
        pref.Set(muted, quietFrom, quietTo, shareCheckIns);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate(PrefGroup);
    }

    /// <summary>Which of these people have said that friends may be told when they check in.</summary>
    public async Task<IReadOnlySet<UserId>> SharingCheckInsAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default) =>
        (await PreferencesOfAsync(users, ct)).Where(x => x.Value.ShareCheckIns).Select(x => x.Key).ToHashSet();

    public async Task<IReadOnlyList<NotificationDto>> GetInboxAsync(UserId user, int take = 50, CancellationToken ct = default) =>
        (await notifications.ListForUserAsync(user, take, ct)).Select(ToDto).ToList();

    public Task<int> CountUnreadAsync(UserId user, CancellationToken ct = default) =>
        notifications.CountUnreadAsync(user, ct);

    public Task MarkReadForLinkAsync(UserId user, string link, CancellationToken ct = default) =>
        notifications.MarkReadForLinkAsync(user, link, clock.GetUtcNow(), ct);

    public Task MarkAllReadAsync(UserId user, CancellationToken ct = default) =>
        notifications.MarkAllReadAsync(user, clock.GetUtcNow(), ct);

    private async Task SendPushAsync(Notification n, CancellationToken ct)
    {
        if (pushSender.PublicKey is null) return;
        try
        {
            var gone = false;
            foreach (var sub in await subscriptions.ListForUserAsync(n.RecipientId, ct))
            {
                var result = await pushSender.SendAsync(
                    new PushTarget(sub.Endpoint, sub.P256dh, sub.Auth),
                    new PushPayload(n.Title, n.Body, n.Link), ct);
                if (result == PushResult.Gone)
                {
                    subscriptions.Remove(sub);
                    gone = true;
                }
            }
            if (gone) await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A push problem must never break the action that caused the notification.
            logger.LogWarning(ex, "Could not send web push to {User}", n.RecipientId);
        }
    }

    private static NotificationDto ToDto(Notification n) =>
        new(n.Id, n.Kind, n.Title, n.Body, n.Link, n.CreatedAt, n.IsRead);
}
