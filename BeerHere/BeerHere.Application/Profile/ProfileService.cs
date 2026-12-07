using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.Safety;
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
    bool PushEnabled,
    long? AvatarVersion = null,
    UserStatus Status = UserStatus.None,
    bool IsSuperAdmin = false,
    int InvitedCount = 0,
    string FreeBeerGiver = "BeerHere")
{
    /// <summary>Invited friends so far towards the next free beer (0 to InvitesPerFreeBeer - 1).</summary>
    public int InviteProgress => InvitedCount % InviteRedemption.InvitesPerFreeBeer;
    public int FreeBeersEarned => InvitedCount / InviteRedemption.InvitesPerFreeBeer;
}

public sealed class ProfileService(
    IUserRepository users,
    IAvatarRepository avatars,
    IPushSubscriptionRepository subscriptions,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IInviteRedemptionRepository redemptions,
    NotificationService notifications,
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
        var invited = await redemptions.CountForInviterAsync(id, ct);
        var giver = (await users.ListSuperAdminsAsync(ct)).FirstOrDefault(a => a.Id != id)?.DisplayName ?? (user.IsSuperAdmin ? user.DisplayName : "BeerHere");
        return new ProfileView(user.DisplayName, user.OpenToRandom, user.RandomRadiusKm, fresh,
            user.PositionUpdatedAt, user.RandomPingsRestricted, push, user.AvatarVersion, user.ActiveStatus(now),
            user.IsSuperAdmin, invited, giver);
    }

    // ---- Profile ----

    public async Task RenameAsync(UserId id, string displayName, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        user.Rename(displayName);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>The user's personal invite code (created the first time it is asked for).</summary>
    public async Task<string> GetInviteCodeAsync(UserId id, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        var hadCode = user.InviteCode is not null;
        var code = user.EnsureInviteCode();
        if (!hadCode) await unitOfWork.SaveChangesAsync(ct);
        return code;
    }

    /// <summary>
    /// Sets "Sugen!" and similar. Choosing "Sugen!" also tells friends once in a while (not more often than every two hours).
    /// </summary>
    public async Task SetStatusAsync(UserId id, UserStatus status, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        var announce = user.SetStatus(status, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        if (!announce) return;

        var blocked = (await safety.ListBlockedEitherWayAsync(id, ct)).ToHashSet();
        var friends = (await friendships.ListFriendIdsAsync(id, ct)).Where(f => !blocked.Contains(f));
        await notifications.NotifyManyAsync(friends, NotificationKind.FriendStatus,
            $"{user.DisplayName} är sugen på en öl 🍺", "Skicka en ping eller svara på en!", "/pings", ct);
    }

    // ---- Profile picture ----

    public async Task SetAvatarAsync(UserId id, byte[] image, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        var now = clock.GetUtcNow();
        UserAvatar.Create(id, image, now); // validates before anything is stored
        await avatars.SaveAsync(id, image, now, ct);
        user.MarkAvatarChanged(now);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveAvatarAsync(UserId id, CancellationToken ct = default)
    {
        var user = await GetUserAsync(id, ct);
        await avatars.RemoveAsync(id, ct);
        user.ClearAvatar();
        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---- Random pings ----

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

    // ---- Notifications ----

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

    /// <summary>How many devices/browsers are registered for push. More than one means a notification arrives on each.</summary>
    public async Task<int> CountPushDevicesAsync(UserId id, CancellationToken ct = default) =>
        (await subscriptions.ListForUserAsync(id, ct)).Count;

    /// <summary>Forgets every registered device except the one in use, e.g. old browsers that now give duplicate notifications.</summary>
    public async Task RemoveOtherPushDevicesAsync(UserId id, string keepEndpoint, CancellationToken ct = default)
    {
        foreach (var sub in (await subscriptions.ListForUserAsync(id, ct)).Where(s => s.Endpoint != keepEndpoint))
            subscriptions.Remove(sub);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Sends a notification to the user themselves, so they can check that notifications reach their phone.</summary>
    public Task SendTestNotificationAsync(UserId id, CancellationToken ct = default) =>
        notifications.NotifyAsync(id, NotificationKind.System, "Testnotis 🔔",
            "Det här är ett test. Ser du den här fungerar notiserna!", "/settings", ct, TimeSpan.Zero);   // a test is meant to be repeated

    private async Task<User> GetUserAsync(UserId id, CancellationToken ct) =>
        await users.GetAsync(id, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
}
