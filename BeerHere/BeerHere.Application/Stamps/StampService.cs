using BeerHere.Application.Bars;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Badges;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Stamps;

/// <summary>A ping the user can check in at right now.</summary>
/// <summary>One check-in photo of the evening: whose it is and the stamp id used in the image address.</summary>
public sealed record CheckInPhoto(Guid StampId, string Name, bool Mine, bool IsVideo = false);

/// <summary>One of the user's own check-in photos or clips, kept as a memory.</summary>
public sealed record Memory(Guid StampId, string BarId, string BarName, DateOnly Day, bool IsVideo);

public sealed record CheckInOption(PingId PingId, string VenueName, string? Address, DateTimeOffset StartsAt, bool CheckedIn,
    IReadOnlyList<Guid>? ParticipantIds = null, IReadOnlyList<CheckInPhoto>? Photos = null);

public sealed record CollectionBar(string BarId, string Name, BarKind Kind, int Visits, string? ImageUrl = null, string? ImageSourceUrl = null)
{
    public bool Collected => Visits > 0;
}

/// <summary>A collector's page: who, level, badges and the bars they have stamped.</summary>
public sealed record CollectorProfile(
    UserSummary User,
    /// <summary>True only when the viewer is the super admin themselves; nobody else gets to see who it is.</summary>
    bool IsSuperAdmin,
    Level Level,
    Level? NextLevel,
    int Points,
    IReadOnlyList<Badge> Badges,
    string CollectionName,
    IReadOnlyList<CollectionBar> Collection,
    IReadOnlyList<CollectionBar> OtherStamps,
    int Stamps = 0,
    int Bars = 0,
    int Friends = 0,
    int Invited = 0);

/// <summary>Level and earned badge emojis, shown next to a person in lists.</summary>
public sealed record CollectorSummary(Level Level, IReadOnlyList<string> BadgeEmojis);

public sealed class StampService(
    IUserRepository users,
    IPingRepository pings,
    IBarStampRepository stamps,
    IStampPhotoRepository photos,
    IInviteRedemptionRepository redemptions,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IBarFinder barFinder,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>The first collection: bars and restaurants on Södermalm in Stockholm.</summary>
    public const string CollectionName = "Södermalm";
    private static readonly GeoBounds CollectionArea = new(59.298, 18.025, 59.325, 18.115);

    /// <summary>
    /// When a ping with a known bar starts, everyone going gets a "check in" reminder (once). Called every minute by a
    /// background service. Nobody checks in alone, so a ping needs at least two people (the creator plus one "Going").
    /// </summary>
    public async Task SendCheckInPromptsAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var ping in await pings.ListDueForCheckInPromptAsync(now, ct))
        {
            var participants = ping.Participants();
            if (participants.Count < 2) continue;   // asked again next minute, in case someone says "Going" in time

            await notifications.NotifyManyAsync(participants, NotificationKind.System, "Dags att checka in 🍻",
                $"Är du på {ping.Venue.Name}? Tryck för att checka in.", $"/checkin?ping={ping.Id.Value}", ct);
            ping.MarkCheckInPrompted(now);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>The pings the user can check in at right now (and whether they already have), with the evening's photos.</summary>
    public async Task<IReadOnlyList<CheckInOption>> GetCheckInsAsync(UserId user, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var options = new List<CheckInOption>();
        foreach (var ping in await pings.ListForParticipantStartingBetweenAsync(user, now - Ping.CheckInAfter, now + Ping.CheckInBefore, ct))
        {
            if (!ping.IsCheckInOpen(now) || ping.Participants().Count < 2) continue;
            var done = await stamps.ExistsAsync(user, ping.Venue.ExternalId!, DayOf(ping), ct);

            // the photos taken at this ping, by the people who were there (only participants can see this list)
            var stampsHere = await stamps.ListForPingAsync(ping.Id.Value, ct);
            var names = (await users.GetManyAsync(stampsHere.Select(s => s.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.DisplayName);
            var kinds = await photos.ContentTypesAsync(stampsHere.Select(s => s.Id).ToList(), ct);
            var shots = stampsHere.Where(s => kinds.ContainsKey(s.Id))
                .Select(s => new CheckInPhoto(s.Id, names.GetValueOrDefault(s.UserId, "Okänd"), s.UserId == user, kinds[s.Id].StartsWith("video/"))).ToList();

            options.Add(new CheckInOption(ping.Id, ping.Venue.Name, ping.Venue.Address, ping.StartsAt, done,
                ping.Participants().Select(p => p.Value).ToList(), shots));
        }
        return options;
    }

    /// <summary>
    /// Checks the user in at the ping's bar with a photo taken there: gives the stamp. The user must be going (or have
    /// created the ping), the check-in window must be open, and a photo from the camera is required.
    /// </summary>
    public async Task CheckInAsync(UserId user, PingId pingId, byte[] photo, CancellationToken ct = default)   // photo = a picture or a short film
    {
        var now = clock.GetUtcNow();
        var ping = await pings.GetAsync(pingId, ct) ?? throw new DomainException("Pingen finns inte.");
        if (!ping.IsParticipant(user)) throw new DomainException("Bara de som ska vara med kan checka in.");
        if (!ping.IsCheckInOpen(now)) throw new DomainException("Det går inte att checka in på den här pingen just nu.");
        if (ping.Participants().Count < 2) throw new DomainException("Ni måste vara minst två för att checka in.");

        var stamp = await StampAsync(user, ping.Venue.ExternalId!, ping.Venue.Name, DayOf(ping), now, ping.Id.Value, photo, ct);
        if (stamp is null) throw new DomainException("Du har redan checkat in här idag.");
    }

    /// <summary>
    /// The photo behind a stamp, for the person who took it and for the others who were at the same ping. Null if there is none
    /// or the viewer may not see it.
    /// </summary>
    public async Task<StampPhoto?> GetPhotoAsync(UserId viewer, Guid stampId, CancellationToken ct = default)
    {
        var photo = await photos.GetAsync(stampId, ct);
        if (photo is null) return null;
        if (photo.UserId == viewer) return photo;

        var ping = await pings.GetAsync(new PingId(photo.PingId), ct);
        return ping is not null && ping.IsParticipant(viewer) && !await safety.IsBlockedEitherWayAsync(viewer, photo.UserId, ct) ? photo : null;
    }

    /// <summary>The user's own check-in photos and clips, newest first. Only the owner sees these.</summary>
    public async Task<IReadOnlyList<Memory>> GetMemoriesAsync(UserId user, CancellationToken ct = default)
    {
        var mine = await stamps.ListForUserAsync(user, ct);
        var kinds = await photos.ContentTypesAsync(mine.Select(s => s.Id).ToList(), ct);
        return mine.Where(s => kinds.ContainsKey(s.Id))
            .OrderByDescending(s => s.Day).ThenByDescending(s => s.StampedAt)
            .Select(s => new Memory(s.Id, s.BarId, s.BarName, s.Day, kinds[s.Id].StartsWith("video/", StringComparison.Ordinal)))
            .ToList();
    }
    private static DateOnly DayOf(Ping ping) => DateOnly.FromDateTime(ping.StartsAt.UtcDateTime);

    private async Task<BarStamp?> StampAsync(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, Guid pingId, byte[] photo, CancellationToken ct)
    {
        if (await stamps.ExistsAsync(user, barId, day, ct)) return null;
        var account = await users.GetAsync(user, ct);
        if (account is null) return null;

        var stamp = BarStamp.Create(user, barId, barName, day, now, pingId);
        var picture = StampPhoto.Create(stamp.Id, user, pingId, photo, now);   // checks the photo before anything is saved

        var before = await StatsAsync(user, ct);
        await stamps.AddAsync(stamp, ct);
        await photos.AddAsync(picture, ct);
        await unitOfWork.SaveChangesAsync(ct);
        var after = await StatsAsync(user, ct);

        await AnnounceAsync(user, barName, day, before, after, ct);
        return stamp;
    }

    private async Task AnnounceAsync(UserId user, string barName, DateOnly day, CollectorStats before, CollectorStats after, CancellationToken ct)
    {
        var earned = BadgeCatalog.Evaluate(after).Where(b => b.Earned).Select(b => b.Key)
            .Except(BadgeCatalog.Evaluate(before).Where(b => b.Earned).Select(b => b.Key)).ToHashSet();
        var newBadges = BadgeCatalog.Evaluate(after).Where(b => earned.Contains(b.Key)).ToList();
        var levelUp = BadgeCatalog.LevelFor(after.Points).Number > BadgeCatalog.LevelFor(before.Points).Number
            ? BadgeCatalog.LevelFor(after.Points) : null;

        if (levelUp is not null)
            await notifications.NotifyAsync(user, NotificationKind.System, $"Ny nivå: {levelUp.Name} 🎉",
                $"Du har klättrat en nivå på BeerHere! Stämpel: {barName}, {day:yyyy-MM-dd}.", "/profile", ct);
        foreach (var badge in newBadges)
            await notifications.NotifyAsync(user, NotificationKind.System, $"Nytt märke: {badge.Emoji} {badge.Name}",
                $"{badge.Description} Stämpel: {barName}, {day:yyyy-MM-dd}.", "/profile", ct);
        if (levelUp is null && newBadges.Count == 0)
            await notifications.NotifyAsync(user, NotificationKind.System, $"Ny stämpel: {barName} 🍺",
                $"Den ligger nu i din samling ({day:yyyy-MM-dd}).", "/profile", ct);
    }

    private async Task<CollectorStats> StatsAsync(UserId user, CancellationToken ct) =>
        BadgeCatalog.StatsFrom(await stamps.ListForUserAsync(user, ct), await redemptions.CountForInviterAsync(user, ct));

    /// <summary>
    /// A collector's profile. Visible to the person themselves and to their friends, not to anyone else.
    /// </summary>
    public async Task<CollectorProfile> GetProfileAsync(UserId viewer, UserId target, CancellationToken ct = default)
    {
        if (viewer != target)
        {
            var friendship = await friendships.FindActiveBetweenAsync(viewer, target, ct);
            if (friendship?.Status != FriendshipStatus.Accepted || await safety.IsBlockedEitherWayAsync(viewer, target, ct))
                throw new DomainException("Du kan bara se profilen för dina vänner.");
        }

        var user = await users.GetAsync(target, ct) ?? throw new DomainException("Användaren finns inte.");
        var mine = await stamps.ListForUserAsync(target, ct);
        var stats = BadgeCatalog.StatsFrom(mine, await redemptions.CountForInviterAsync(target, ct));

        var visits = mine.GroupBy(s => s.BarId).ToDictionary(g => g.Key, g => (Name: g.First().BarName, Count: g.Count()));
        var area = await SafeAreaBarsAsync(ct);

        var collection = area.Select(b => new CollectionBar(b.ExternalId, b.Name, b.Kind,
                visits.TryGetValue(b.ExternalId, out var v) ? v.Count : 0, b.ImageUrl, b.ImageSourceUrl))
            .OrderByDescending(b => b.Collected).ThenBy(b => b.Name).ToList();
        var inCollection = area.Select(b => b.ExternalId).ToHashSet();
        var others = visits.Where(kv => !inCollection.Contains(kv.Key))
            .Select(kv => new CollectionBar(kv.Key, kv.Value.Name, BarKind.Bar, kv.Value.Count))
            .OrderByDescending(b => b.Visits).ThenBy(b => b.Name).ToList();

        return new CollectorProfile(UserSummary.From(user, clock.GetUtcNow()), viewer == target && user.IsSuperAdmin,
            BadgeCatalog.LevelFor(stats.Points), BadgeCatalog.NextLevel(stats.Points), stats.Points,
            BadgeCatalog.Evaluate(stats), CollectionName, collection, others,
            stats.Stamps, stats.DistinctBars, (await friendships.ListFriendIdsAsync(target, ct)).Count, stats.InvitedFriends);
    }

    /// <summary>A short badge summary per friend (level and earned badges), for lists. Strangers get none.</summary>
    public async Task<IReadOnlyDictionary<UserId, CollectorSummary>> GetSummariesAsync(
        UserId viewer, IReadOnlyCollection<UserId> people, CancellationToken ct = default)
    {
        var friendIds = (await friendships.ListFriendIdsAsync(viewer, ct)).ToHashSet();
        var ids = people.Where(p => p == viewer || friendIds.Contains(p)).Distinct().ToList();
        var allStamps = (await stamps.ListForUsersAsync(ids, ct)).ToLookup(s => s.UserId);
        var invited = await redemptions.CountsForInvitersAsync(ids, ct);

        return ids.ToDictionary(id => id, id =>
        {
            var stats = BadgeCatalog.StatsFrom(allStamps[id], invited.GetValueOrDefault(id));
            return new CollectorSummary(BadgeCatalog.LevelFor(stats.Points),
                BadgeCatalog.Evaluate(stats).Where(b => b.Earned).Select(b => b.Emoji).ToList());
        });
    }

    private async Task<IReadOnlyList<BarInfo>> SafeAreaBarsAsync(CancellationToken ct)
    {
        try
        {
            return (await barFinder.SearchInBoundsAsync(CollectionArea, new BarSearchOptions(Limit: 400), ct))
                .DistinctBy(b => b.ExternalId).ToList();
        }
        catch (BarSearchUnavailableException) { return []; }   // the map service is down: show the stamps we have
    }
}
