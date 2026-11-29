using BeerHere.Application.Notifications;
using BeerHere.Domain.Users;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Notifications;

/// <summary>
/// Real-time delivery to everyone connected to this server. Blazor Server pages subscribe over their
/// own SignalR circuit. Replace with a SignalR hub when separate clients (e.g. a mobile app) are added.
/// </summary>
internal sealed class InProcessRealtimeHub(ILogger<InProcessRealtimeHub> logger) : IRealtimeHub
{
    private readonly object _gate = new();
    private readonly Dictionary<UserId, List<Subscription>> _subscribers = [];
    private readonly Dictionary<UserId, HashSet<object>> _viewers = [];

    public void Publish(UserId user, NotificationDto notification)
    {
        Subscription[] targets;
        lock (_gate)
            targets = _subscribers.TryGetValue(user, out var list) ? [.. list] : [];

        foreach (var s in targets)
            _ = DeliverAsync(s, notification);
    }

    public bool IsOnline(UserId user)
    {
        lock (_gate)
            return _subscribers.ContainsKey(user);
    }

    public void SetVisible(UserId user, object viewer, bool visible)
    {
        lock (_gate)
        {
            if (visible)
            {
                if (!_viewers.TryGetValue(user, out var set)) _viewers[user] = set = new HashSet<object>(ReferenceEqualityComparer.Instance);
                set.Add(viewer);
            }
            else if (_viewers.TryGetValue(user, out var set))
            {
                set.Remove(viewer);
                if (set.Count == 0) _viewers.Remove(user);
            }
        }
    }

    public bool IsViewing(UserId user)
    {
        lock (_gate)
            return _viewers.ContainsKey(user);
    }

    public IDisposable Subscribe(UserId user, Func<NotificationDto, Task> onNotification)
    {
        var subscription = new Subscription(this, user, onNotification);
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(user, out var list)) _subscribers[user] = list = [];
            list.Add(subscription);
        }
        return subscription;
    }

    private async Task DeliverAsync(Subscription s, NotificationDto n)
    {
        try { await s.Callback(n); }
        catch (Exception ex) { logger.LogDebug(ex, "Realtime delivery failed (circuit probably closed)"); }
    }

    private void Remove(Subscription s)
    {
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(s.User, out var list)) return;
            list.Remove(s);
            if (list.Count == 0) _subscribers.Remove(s.User);
        }
    }

    private sealed class Subscription(InProcessRealtimeHub owner, UserId user, Func<NotificationDto, Task> callback) : IDisposable
    {
        public UserId User { get; } = user;
        public Func<NotificationDto, Task> Callback { get; } = callback;
        public void Dispose() => owner.Remove(this);
    }
}
