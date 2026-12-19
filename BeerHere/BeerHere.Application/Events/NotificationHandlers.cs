using BeerHere.Application.Common;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Events;

/// <summary>Someone sent you a friend request.</summary>
public sealed class FriendRequestSentHandler(IUserRepository users, ISafetyRepository safety, NotificationService notifications)
    : IDomainEventHandler<FriendRequestSent>
{
    public async Task HandleAsync(FriendRequestSent e, CancellationToken ct)
    {
        if (await safety.IsBlockedEitherWayAsync(e.Requester, e.Addressee, ct)) return;
        var requester = await users.GetAsync(e.Requester, ct);
        if (requester is null) return;

        await notifications.NotifyAsync(e.Addressee, NotificationKind.FriendRequest,
            $"{requester.DisplayName} vill bli din vän", "Öppna för att svara på förfrågan.", "/friends", ct);
    }
}

/// <summary>Your friend request was accepted.</summary>
public sealed class FriendRequestAcceptedHandler(IUserRepository users, NotificationService notifications)
    : IDomainEventHandler<FriendRequestAccepted>
{
    public async Task HandleAsync(FriendRequestAccepted e, CancellationToken ct)
    {
        var addressee = await users.GetAsync(e.Addressee, ct);
        if (addressee is null) return;
        
        await notifications.NotifyAsync(e.Requester, NotificationKind.FriendAccepted,
            $"{addressee.DisplayName} är nu din vän", "Skicka en ping och ta en öl!", "/friends", ct);
    }
}

/// <summary>A new ping: tell the creator's friends, and nearby users who opted in to random pings.</summary>
public sealed class PingCreatedHandler(
    IPingRepository pings,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    NotificationService notifications,
    TimeProvider clock) : IDomainEventHandler<PingCreated>
{
    /// <summary>Upper limit on strangers notified per ping, nearest first.</summary>
    public const int MaxRandomRecipients = 30;

    public async Task HandleAsync(PingCreated e, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ping = await pings.GetAsync(e.PingId, ct);
        if (ping is null || !ping.IsActive(now)) return;
        var creator = await users.GetAsync(ping.CreatorId, ct);
        if (creator is null) return;

        var blocked = (await safety.ListBlockedEitherWayAsync(creator.Id, ct)).ToHashSet();
        var friendIds = (await friendships.ListFriendIdsAsync(creator.Id, ct)).ToHashSet();
        var when = SwedishTime.Format(ping.StartsAt);
        var body = $"{ping.Venue.Name} · {when}";

        if (ping.SentToFriends)
        {
            await notifications.NotifyManyAsync(friendIds.Where(f => !blocked.Contains(f) && ping.IsSentToFriend(f)),
                NotificationKind.PingFromFriend, $"{creator.DisplayName} vill ta en öl 🍺", body, "/pings", ct);
        }

        if (ping.SentToRandom && ping.Venue.Position is { } venue)
        {
            var nearby = await users.ListOpenToRandomNearAsync(venue, User.MaxRandomRadiusKm, now - User.PositionMaxAge, ct);
            var recipients = nearby
                .Where(u => u.Id != creator.Id && !friendIds.Contains(u.Id) && !blocked.Contains(u.Id))
                .Where(u => u.IsReachableForRandom(venue, now))
                .OrderBy(u => u.LastKnownPosition!.DistanceKmTo(venue))
                .Take(MaxRandomRecipients)
                .Select(u => u.Id)
                .ToList();

            await notifications.NotifyManyAsync(recipients, NotificationKind.PingNearby,
                $"{creator.DisplayName} vill ta en öl nära dig 🍺", body, "/pings", ct);
        }
    }
}

/// <summary>Someone answered your ping.</summary>
public sealed class PingRespondedHandler(IPingRepository pings, IUserRepository users, NotificationService notifications)
    : IDomainEventHandler<PingResponded>
{
    public async Task HandleAsync(PingResponded e, CancellationToken ct)
    {
        if (e.Kind == ResponseKind.No) return;
        var ping = await pings.GetAsync(e.PingId, ct);
        var responder = await users.GetAsync(e.Responder, ct);
        if (ping is null || responder is null) return;

        var verb = e.Kind == ResponseKind.Going ? "kommer" : "kanske kommer";
        var body = string.IsNullOrWhiteSpace(e.Comment) ? ping.Venue.Name : $"{ping.Venue.Name} · “{e.Comment}”";
        await notifications.NotifyAsync(ping.CreatorId, NotificationKind.PingResponse,
            $"{responder.DisplayName} {verb}", body, "/pings", ct);
    }
}
