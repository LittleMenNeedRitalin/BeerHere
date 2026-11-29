using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.Logging;

namespace BeerHere.Application.Notifications;

public sealed class NotificationService(
    INotificationRepository notifications,
    IPushSubscriptionRepository subscriptions,
    IUnitOfWork unitOfWork,
    IRealtimeHub hub,
    IPushSender pushSender,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    public Task NotifyAsync(UserId recipient, NotificationKind kind, string title, string body, string link, CancellationToken ct = default) =>
        NotifyManyAsync([recipient], kind, title, body, link, ct);

    /// <summary>Like <see cref="NotifyAsync"/> but also sends web push when the user is online (used for test notifications).</summary>
    public Task NotifyWithPushAlwaysAsync(UserId recipient, NotificationKind kind, string title, string body, string link, CancellationToken ct = default) =>
        NotifyManyAsync([recipient], kind, title, body, link, ct, pushWhenOnline: true);

    /// <summary>
    /// Stores one notification per recipient, then delivers them in real time to open tabs (bell and toast)
    /// and as web push unless the user has the app in the foreground, unless <paramref name="pushWhenOnline"/> is set.
    /// </summary>
    public async Task NotifyManyAsync(IEnumerable<UserId> recipients, NotificationKind kind, string title, string body, string link, CancellationToken ct = default, bool pushWhenOnline = false)
    {
        var created = new List<Notification>();
        foreach (var recipient in recipients.Distinct())
        {
            var n = Notification.Create(recipient, kind, title, body, link, clock.GetUtcNow());
            await notifications.AddAsync(n, ct);
            created.Add(n);
        }
        if (created.Count == 0) return;

        await unitOfWork.SaveChangesAsync(ct);

        foreach (var n in created)
        {
            var isViewing = hub.IsViewing(n.RecipientId);
            hub.Publish(n.RecipientId, ToDto(n));
            if (!isViewing || pushWhenOnline)
                await SendPushAsync(n, ct);
        }
    }

    public async Task<IReadOnlyList<NotificationDto>> GetInboxAsync(UserId user, int take = 50, CancellationToken ct = default) =>
        (await notifications.ListForUserAsync(user, take, ct)).Select(ToDto).ToList();

    public Task<int> CountUnreadAsync(UserId user, CancellationToken ct = default) =>
        notifications.CountUnreadAsync(user, ct);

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
