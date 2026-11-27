using BeerHere.Domain.Users;

namespace BeerHere.Domain.Push;

public interface IPushSubscriptionRepository
{
    Task<IReadOnlyList<PushSubscription>> ListForUserAsync(UserId user, CancellationToken ct = default);
    Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken ct = default);
    Task AddAsync(PushSubscription subscription, CancellationToken ct = default);
    void Remove(PushSubscription subscription);
}
