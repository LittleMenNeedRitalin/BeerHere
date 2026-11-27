using BeerHere.Application.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Profile;

public sealed record ProfileView(
    string DisplayName,
    bool OpenToRandom,
    int RandomRadiusKm,
    bool HasFreshPosition,
    DateTimeOffset? PositionUpdatedAt,
    bool RandomPingsRestricted,
    bool PushEnabled);

public sealed class ProfileService(
    IUserRepository users,
    IPushSubscriptionRepository subscriptions,
    IPushSender pushSender,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>VAPID public key that browsers need to subscribe to push. Null if push is not configured on the server.</summary>
    public string? PushPublicKey => pushSender.PublicKey;

    public async Task<ProfileView> GetAsync(UserId id, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        var now = clock.GetUtcNow();
        var fresh = user.PositionUpdatedAt is { } at && now - at <= User.PositionMaxAge;
        var push = (await subscriptions.ListForUserAsync(id, ct)).Count > 0;
        return new ProfileView(user.DisplayName, user.OpenToRandom, user.RandomRadiusKm, fresh,
            user.PositionUpdatedAt, user.RandomPingsRestricted, push);
    }

    public async Task SetOpenToRandomAsync(UserId id, bool open, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        user.SetOpenToRandom(open);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetRandomRadiusAsync(UserId id, int km, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        user.SetRandomRadius(km);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Stores a coarse position (about 500 m) used to find out whether random pings are nearby.</summary>
    public async Task UpdatePositionAsync(UserId id, double latitude, double longitude, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        user.UpdatePosition(new GeoPosition(latitude, longitude), clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SavePushSubscriptionAsync(UserId id, string endpoint, string p256dh, string auth, CancellationToken ct = default)
    {
        if (await subscriptions.FindByEndpointAsync(endpoint, ct) is { } existing)
            existing.ReassignTo(id, p256dh, auth);
        else
            await subscriptions.AddAsync(PushSubscription.Create(id, endpoint, p256dh, auth, clock.GetUtcNow()), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemovePushSubscriptionAsync(UserId id, string endpoint, CancellationToken ct = default)
    {
        if (await subscriptions.FindByEndpointAsync(endpoint, ct) is { } sub && sub.UserId == id)
        {
            subscriptions.Remove(sub);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    private async Task<User> GetUserAsync(UserId id, CancellationToken ct) =>
        await users.GetAsync(id, ct) ?? throw new DomainException("Användaren finns inte.");
}
