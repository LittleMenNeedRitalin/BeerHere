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
                taking.Contains(p.Id.Value) && StampService.IsArrivalOpen(p, now));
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
            throw new DomainException("Du kan bara välja dina egna vänner.");
        return wanted;
    }

    private async Task EnsureMayPingStrangersAsync(UserId creator, DateTimeOffset now, CancellationToken ct)
    {
        var user = await users.GetAsync(creator, ct) ?? throw new DomainException("Användaren finns inte.");

        // Reciprocity: you can only ping strangers if strangers may ping you.
        if (!user.OpenToRandom)
            throw new DomainException("Slå på \"Öppen för slumpade pingar\" i inställningarna för att kunna pinga andra i närheten.");
        if (user.RandomPingsRestricted)
            throw new DomainException("Du kan inte skicka pingar till okända just nu, eftersom flera användare har rapporterat dig.");
        if (await pings.CountRandomByCreatorSinceAsync(creator, now.AddHours(-1), ct) >= MaxRandomPingsPerHour)
            throw new DomainException($"Du har redan skickat {MaxRandomPingsPerHour} pingar till okända den senaste timmen. Vänta en stund.");
    }

    private async Task EnsureCanSeeAsync(Ping ping, UserId user, CancellationToken ct)
    {
        const string denied = "Du har inte tillgång till den här pingen.";
        if (await safety.IsBlockedEitherWayAsync(user, ping.CreatorId, ct)) throw new DomainException(denied);

        if (ping.IsSentToFriend(user) && (await friendships.ListFriendIdsAsync(user, ct)).Contains(ping.CreatorId)) return;

        if (ping.SentToRandom && ping.Venue.Position is { } venue
            && await users.GetAsync(user, ct) is { } viewer
            && viewer.IsReachableForRandom(venue, clock.GetUtcNow()))
            return;

        throw new DomainException(denied);
    }

    private async Task<Ping> GetOrThrowAsync(PingId id, CancellationToken ct) =>
        await pings.GetAsync(id, ct) ?? throw new DomainException("Pingen finns inte.");
}
