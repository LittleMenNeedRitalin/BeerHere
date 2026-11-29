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

public sealed record CollectionBar(string BarId, string Name, BarKind Kind, int Visits)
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
    IReadOnlyList<CollectionBar> OtherStamps);

/// <summary>Level and earned badge emojis, shown next to a person in lists.</summary>
public sealed record CollectorSummary(Level Level, IReadOnlyList<string> BadgeEmojis);

public sealed class StampService(
    IUserRepository users,
    IPingRepository pings,
    IBarStampRepository stamps,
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

    /// <summary>How far back unprocessed pings are looked at.</summary>
    private static readonly TimeSpan Lookback = TimeSpan.FromDays(2);

    /// <summary>
    /// Stamps for pings that have started at a known bar: the creator and everyone who said "Going" get one, but only
    /// if at least two people are in (nobody stamps a bar alone). One stamp per person, bar and day.
    /// </summary>
    public async Task AwardForStartedPingsAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var started = await pings.ListStartedAtBarsBetweenAsync(now - Lookback, now, ct);
        foreach (var ping in started)
        {
            var participants = ping.Responses.Where(r => r.Kind == ResponseKind.Going).Select(r => r.UserId)
                .Append(ping.CreatorId).Distinct().ToList();
            if (participants.Count < 2) continue;

            var barId = ping.Venue.ExternalId!;
            var day = DateOnly.FromDateTime(ping.StartsAt.UtcDateTime);
            foreach (var user in participants)
                await StampAsync(user, barId, ping.Venue.Name, day, now, ct);
        }
    }

    private async Task StampAsync(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, CancellationToken ct)
    {
        if (await stamps.ExistsAsync(user, barId, day, ct)) return;
        var account = await users.GetAsync(user, ct);
        if (account is null) return;

        var before = await StatsAsync(user, ct);
        await stamps.AddAsync(BarStamp.Create(user, barId, barName, day, now), ct);
        await unitOfWork.SaveChangesAsync(ct);
        var after = await StatsAsync(user, ct);

        await AnnounceAsync(user, barName, day, before, after, ct);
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
                visits.TryGetValue(b.ExternalId, out var v) ? v.Count : 0))
            .OrderByDescending(b => b.Collected).ThenBy(b => b.Name).ToList();
        var inCollection = area.Select(b => b.ExternalId).ToHashSet();
        var others = visits.Where(kv => !inCollection.Contains(kv.Key))
            .Select(kv => new CollectionBar(kv.Key, kv.Value.Name, BarKind.Bar, kv.Value.Count))
            .OrderByDescending(b => b.Visits).ThenBy(b => b.Name).ToList();

        return new CollectorProfile(UserSummary.From(user, clock.GetUtcNow()), viewer == target && user.IsSuperAdmin,
            BadgeCatalog.LevelFor(stats.Points), BadgeCatalog.NextLevel(stats.Points), stats.Points,
            BadgeCatalog.Evaluate(stats), CollectionName, collection, others);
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
