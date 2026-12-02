using BeerHere.Application.Chess;

namespace BeerHere.Infrastructure.Chess;

/// <summary>Lets open game pages hear that their game changed (a move, a result). Everything runs inside this server.</summary>
internal sealed class InProcessGameEvents : IGameEvents
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, List<Subscription>> _subscribers = [];

    public void Publish(Guid gameId)
    {
        Subscription[] targets;
        lock (_gate)
            targets = _subscribers.TryGetValue(gameId, out var list) ? [.. list] : [];
        foreach (var s in targets)
            _ = DeliverAsync(s);
    }

    public IDisposable Subscribe(Guid gameId, Func<Task> onChanged)
    {
        var subscription = new Subscription(this, gameId, onChanged);
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(gameId, out var list)) _subscribers[gameId] = list = [];
            list.Add(subscription);
        }
        return subscription;
    }

    private static async Task DeliverAsync(Subscription s)
    {
        try { await s.Callback(); }
        catch { /* the page was closed; nothing to do */ }
    }

    private void Remove(Subscription s)
    {
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(s.GameId, out var list)) return;
            list.Remove(s);
            if (list.Count == 0) _subscribers.Remove(s.GameId);
        }
    }

    private sealed class Subscription(InProcessGameEvents owner, Guid gameId, Func<Task> callback) : IDisposable
    {
        public Guid GameId { get; } = gameId;
        public Func<Task> Callback { get; } = callback;
        public void Dispose() => owner.Remove(this);
    }
}
