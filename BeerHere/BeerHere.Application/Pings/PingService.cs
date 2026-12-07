using BeerHere.Application.Friends;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Social;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Pings;

public sealed class PingService(
    IPingRepository pings,
    IFriendshipRepository friendships,
    IUserRepository users,
    ISafetyRepository safety,
    IPingArrivalRepository arrivals,
    BeerHere.Application.Notifications.NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Limit on pings to strangers per user and hour, so nobody can spam people nearby.</summary>
    public const int MaxRandomPingsPerHour = 3;

    public async Task<PingId> CreateAsync(UserId creator, CreatePingCommand command, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();

        if (command.Audience is PingAudience.Random or PingAudience.FriendsAndRandom)
            await EnsureMayPingStrangersAsync(creator, now, ct);

        var recipients = await ResolveRecipientsAsync(creator, command.RecipientIds, ct);

        var ping = Ping.Create(
            creator,
            new Venue(command.VenueName, command.VenueAddress,
                command is { VenueLatitude: { } lat, VenueLongitude: { } lon } ? new GeoPosition(lat, lon) : null,
                command.VenueExternalId),
            command.StartsAt,
            command.Message,
            command.Audience,
            now,
            recipients);

        await pings.AddAsync(ping, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ping.Id;
    }

    public async Task RespondAsync(UserId responder, PingId id, ResponseKind kind, string? comment = null, CancellationToken ct = default)
    {
        var ping = await GetOrThrowAsync(id, ct);
        await EnsureCanSeeAsync(ping, responder, ct);
        ping.Respond(responder, kind, clock.GetUtcNow(), comment);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Someone on the ping adds friends of theirs to it. Only the inviter's own friends can be picked, and not people who are blocked.
    /// Friends of the creator already see the ping, so they are left out. Returns the ones who were added, who each get a notification.
    /// </summary>
    public async Task<IReadOnlyList<UserId>> InviteMoreAsync(UserId inviter, PingId id, IReadOnlyList<Guid> friendIds, CancellationToken ct = default)
    {
        var ping = await GetOrThrowAsync(id, ct);
        var now = clock.GetUtcNow();
        if (friendIds.Count == 0) throw new DomainException("Välj vilka du vill ta med.");

        var wanted = friendIds.Select(i => new UserId(i)).Distinct().ToList();
        var myFriends = (await friendships.ListFriendIdsAsync(inviter, ct)).ToHashSet();
        var blockedByMe = (await safety.ListBlockedEitherWayAsync(inviter, ct)).ToHashSet();
        if (wanted.Any(w => !myFriends.Contains(w) || blockedByMe.Contains(w))) throw new DomainException("Välj bland dina vänner.");

        // someone who has blocked the creator (or the other way round) is left out without saying why
        var blockedWithCreator = (await safety.ListBlockedEitherWayAsync(ping.CreatorId, ct)).ToHashSet();
        var creatorsFriends = (await friendships.ListFriendIdsAsync(ping.CreatorId, ct)).ToHashSet();
        var allowed = wanted.Where(w => !blockedWithCreator.Contains(w)).ToList();

        var added = ping.Invite(inviter, allowed, now, user => ping.IsSentToFriend(user) && creatorsFriends.Contains(user));
        if (added.Count == 0) return added;
        await unitOfWork.SaveChangesAsync(ct);

        var name = (await users.GetAsync(inviter, ct))?.DisplayName ?? "En vän";
        await notifications.NotifyManyAsync(added, BeerHere.Domain.Notifications.NotificationKind.PingFromFriend,
            $"{name} tog med dig på {ping.Venue.Name} 🍻", ping.Message ?? "Svara om du kommer.", "/pings", ct, TimeSpan.FromHours(1));
        return added;
    }

    public async Task CancelAsync(UserId actor, PingId id, CancellationToken ct = default)
    {
        var ping = await GetOrThrowAsync(id, ct);
        ping.Cancel(actor, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// What the user sees: their own active pings, pings from friends, and (if they opted in and shared a recent
    /// position) pings from strangers at bars within their chosen distance. Blocked people never show up.
    /// </summary>
    public async Task<IReadOnlyList<PingView>> GetFeedAsync(UserId user, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var blocked = (await safety.ListBlockedEitherWayAsync(user, ct)).ToHashSet();
        var friendIds = (await friendships.ListFriendIdsAsync(user, ct)).ToHashSet();

        var creators = friendIds.Where(f => !blocked.Contains(f)).Append(user).ToList();
        var visible = (await pings.ListActiveByCreatorsAsync(creators, now, ct))
            .Where(p => p.CreatorId == user || p.IsSentToFriend(user))
            .Select(p => (Ping: p, Origin: p.CreatorId == user ? PingOrigin.Mine : PingOrigin.Friend))
            .ToList();

        // pings a friend of yours brought you along to, even when you do not know the one who made them
        var seenAlready = visible.Select(v => v.Ping.Id).ToHashSet();
        foreach (var guestPing in await pings.ListActiveForGuestAsync(user, now, ct))
            if (!seenAlready.Contains(guestPing.Id) && !blocked.Contains(guestPing.CreatorId))
                visible.Add((guestPing, PingOrigin.Friend));

        var viewer = await users.GetAsync(user, ct);
        if (viewer is { OpenToRandom: true })
        {
            var seen = visible.Select(v => v.Ping.Id).ToHashSet();
            var strangers = (await pings.ListActiveRandomAsync(now, ct))
                .Where(p => !seen.Contains(p.Id)
                            && p.CreatorId != user
                            && !blocked.Contains(p.CreatorId)
                            && !friendIds.Contains(p.CreatorId)
                            && p.Venue.Position is { } venue && viewer.IsReachableForRandom(venue, now));
            visible.AddRange(strangers.Select(p => (p, PingOrigin.Nearby)));
        }

        // "On my way" / "here" is only shown to the people taking part.
        var taking = visible.Where(v => v.Ping.IsParticipant(user)).Select(v => v.Ping.Id.Value).ToHashSet();
        var arrivalRows = (await arrivals.ListForPingsAsync(taking, ct)).Where(a => !blocked.Contains(a.UserId)).ToList();

        var ids = visible.Select(v => v.Ping.CreatorId)
            .Concat(arrivalRows.Select(a => a.UserId))
            .Concat(visible.SelectMany(v => v.Ping.Responses.Select(r => r.UserId)))
            .Concat(visible.Where(v => v.Origin == PingOrigin.Mine).SelectMany(v => v.Ping.Recipients.Select(r => r.UserId)))
            .Concat(visible.Where(v => v.Ping.IsParticipant(user)).SelectMany(v => v.Ping.Guests.Select(g => g.UserId)))
            .Distinct().ToList();
        var people = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);
        string Name(UserId id) => people.TryGetValue(id, out var u) ? u.DisplayName : "Okänd";
        UserSummary Summary(UserId id) => people.TryGetValue(id, out var u) ? UserSummary.From(u, now) : UserSummary.Unknown(id);

        return visible.OrderBy(v => v.Ping.StartsAt).Select(v =>
        {
            var p = v.Ping;
            return new PingView(
                p.Id, Summary(p.CreatorId), v.Origin == PingOrigin.Mine, v.Origin,
                p.Venue.Name, p.Venue.Address, p.Venue.Position?.Latitude, p.Venue.Position?.Longitude,
                p.StartsAt, p.Message, p.Audience,
                p.Responses.Where(r => r.Kind == ResponseKind.Going && !blocked.Contains(r.UserId)).Select(r => Name(r.UserId)).Order().ToList(),
                p.Responses.Count(r => r.Kind == ResponseKind.Maybe && !blocked.Contains(r.UserId)),
                p.ResponseOf(user),
                v.Origin == PingOrigin.Nearby && viewer?.LastKnownPosition is { } here && p.Venue.Position is { } there
                    ? Math.Round(here.DistanceKmTo(there), 1)
                    : null,
                v.Origin == PingOrigin.Mine ? p.Recipients.Select(r => Name(r.UserId)).Order().ToList() : [],
                p.CommentOf(user),
                p.Responses
                    .Where(r => !blocked.Contains(r.UserId) && (r.Kind != ResponseKind.No || v.Origin == PingOrigin.Mine || r.UserId == user))
                    .OrderBy(r => r.Kind).ThenBy(r => r.RespondedAt)
                    .Select(r => new PingReply(r.UserId == user ? "Du" : Name(r.UserId), r.Kind, r.Comment,
                        friendIds.Contains(r.UserId) ? r.UserId.Value : null))
                    .ToList(),
                taking.Contains(p.Id.Value)
                    ? arrivalRows.Where(a => a.PingId == p.Id.Value).OrderBy(a => a.At).Select(a => new ArrivalView(a.UserId.Value, a.UserId == user ? "Du" : Name(a.UserId), a.Kind)).ToList()
                    : null,
                arrivalRows.FirstOrDefault(a => a.PingId == p.Id.Value && a.UserId == user)?.Kind,
                taking.Contains(p.Id.Value) && StampService.IsArrivalOpen(p, now),
                p.CanInvite(user, now),
                taking.Contains(p.Id.Value) ? p.Guests.Where(g => !blocked.Contains(g.UserId)).Select(g => Name(g.UserId)).Order().ToList() : []);
        }).ToList();
    }

    /// <summary>What a calendar file needs for a ping: the creator and the people going (and anyone who was sent it as a friend) may fetch it.</summary>
    public async Task<CalendarEntry> GetCalendarEntryAsync(UserId user, PingId id, CancellationToken ct = default)
    {
        var ping = await GetOrThrowAsync(id, ct);
        if (!ping.IsParticipant(user)) await EnsureCanSeeAsync(ping, user, ct);
        var who = (await users.GetAsync(ping.CreatorId, ct))?.DisplayName ?? "en vän";
        var description = ping.Message is { } m ? $"{who} pingar: {m}" : $"{who} pingar.";
        return new CalendarEntry(ping.Id.Value, $"🍻 {ping.Venue.Name}", string.Join(", ", new[] { ping.Venue.Name, ping.Venue.Address }.Where(x => !string.IsNullOrWhiteSpace(x))),
            description, ping.StartsAt, ping.StartsAt.AddHours(2));
    }

    /// <summary>Only your own, unblocked friends can be picked. Anything else is refused rather than silently dropped.</summary>
    private async Task<IReadOnlyCollection<UserId>> ResolveRecipientsAsync(UserId creator, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        if (ids is not { Count: > 0 }) return [];
        var wanted = ids.Select(i => new UserId(i)).Distinct().ToList();
        var friendIds = (await friendships.ListFriendIdsAsync(creator, ct)).ToHashSet();
        var blocked = (await safety.ListBlockedEitherWayAsync(creator, ct)).ToHashSet();
        if (wanted.Any(w => !friendIds.Contains(w) || blocked.Contains(w)))
            throw new DomainException("Välj bland dina vänner.");
        return wanted;
    }

    private async Task EnsureMayPingStrangersAsync(UserId creator, DateTimeOffset now, CancellationToken ct)
    {
        var user = await users.GetAsync(creator, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");

        // Reciprocity: you can only ping strangers if strangers may ping you.
        if (!user.OpenToRandom)
            throw new DomainException("Slå på \"Öppen för slumpade pingar\" i inställningarna för att kunna pinga andra i närheten.");
        if (user.RandomPingsRestricted)
            throw new DomainException("Du kan inte pinga okända just nu.");
        if (await pings.CountRandomByCreatorSinceAsync(creator, now.AddHours(-1), ct) >= MaxRandomPingsPerHour)
            throw new DomainException($"Du har pingat {MaxRandomPingsPerHour} okända den senaste timmen. Vänta lite.");
    }

    private async Task EnsureCanSeeAsync(Ping ping, UserId user, CancellationToken ct)
    {
        const string denied = "Du har inte tillgång till den här pingen.";
        if (await safety.IsBlockedEitherWayAsync(user, ping.CreatorId, ct)) throw new DomainException(denied);

        if (ping.IsSentToFriend(user) && (await friendships.ListFriendIdsAsync(user, ct)).Contains(ping.CreatorId)) return;
        if (ping.IsGuest(user)) return;   // brought along by someone on it (blocking the creator was checked above)

        if (ping.SentToRandom && ping.Venue.Position is { } venue
            && await users.GetAsync(user, ct) is { } viewer
            && viewer.IsReachableForRandom(venue, clock.GetUtcNow()))
            return;

        throw new DomainException(denied);
    }

    private async Task<Ping> GetOrThrowAsync(PingId id, CancellationToken ct) =>
        await pings.GetAsync(id, ct) ?? throw new DomainException("Vi hittar inte pingen.");
}
