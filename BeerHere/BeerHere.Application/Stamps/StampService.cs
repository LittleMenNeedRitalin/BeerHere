using BeerHere.Application.Bars;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Badges;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Social;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Stamps;

/// <summary>A ping the user can check in at right now.</summary>
/// <summary>One check-in photo of the evening: whose it is and the stamp id used in the image address.</summary>
public sealed record CheckInPhoto(Guid StampId, string Name, bool Mine, bool IsVideo = false, bool HasThumb = false);

/// <summary>One of the user's own check-in photos or clips, kept as a memory.</summary>
public sealed record Memory(Guid StampId, string BarId, string BarName, DateOnly Day, bool IsVideo, bool HasThumb = false, string? By = null);

/// <summary>Someone's "on my way" / "here" for a ping.</summary>
public sealed record ArrivalView(Guid UserId, string Name, ArrivalKind Kind);

/// <summary>One emoji on a photo: how many gave it, whether the viewer did, and who.</summary>
public sealed record ReactionView(string Emoji, int Count, bool Mine, IReadOnlyList<string> Names);

/// <summary>Reactions on a photo. Mine is the viewer's own emoji, if any.</summary>
public sealed record StampReactions(IReadOnlyList<ReactionView> Items, string? Mine);


/// <summary>A bar the phone is at, and how far from it (in metres).</summary>
public sealed record NearbyBar(string BarId, string Name, int Meters);

/// <summary>Bars found around a place someone typed (when the phone gives no position), and the point they were searched around.</summary>
public sealed record PickedBars(GeoPosition? Center, IReadOnlyList<NearbyBar> Bars);

public sealed record CheckInOption(PingId PingId, string VenueName, string? Address, DateTimeOffset StartsAt, bool CheckedIn,
    IReadOnlyList<Guid>? ParticipantIds = null, IReadOnlyList<CheckInPhoto>? Photos = null,
    IReadOnlyList<ArrivalView>? Arrivals = null, ArrivalKind? MyArrival = null);

public sealed record CollectionBar(string BarId, string Name, BarKind Kind, int Visits, string? ImageUrl = null, string? ImageSourceUrl = null)
{
    public bool Collected => Visits > 0;
}

/// <summary>A collector's page: who, chess-style rating and rank, and the bars they have stamped.</summary>
public sealed record CollectorProfile(
    UserSummary User,
    /// <summary>True only when the viewer is the super admin themselves; nobody else gets to see who it is.</summary>
    bool IsSuperAdmin,
    Rank Rank,
    Rank? NextRank,
    int Rating,
    IReadOnlyList<EloPart> EloParts,
    string CollectionName,
    IReadOnlyList<CollectionBar> Collection,
    IReadOnlyList<CollectionBar> OtherStamps,
    int Stamps = 0,
    int Bars = 0,
    int Friends = 0,
    int Invited = 0,
    StreakInfo? Streak = null);

/// <summary>Rank and rating, shown next to a person in lists.</summary>
public sealed record CollectorSummary(Rank Rank, int Rating);

public sealed class StampService(
    IUserRepository users,
    IPingRepository pings,
    IBarStampRepository stamps,
    IActivityRepository activity,
    IStampPhotoRepository photos,
    IStampReactionRepository reactions,
    IPingArrivalRepository arrivals,
    IInviteRedemptionRepository redemptions,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IBarFinder barFinder,
    NotificationService notifications,
    Items.InventoryService inventory,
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

    /// <summary>
    /// Tells people when everyday use (chatting, pinging, reacting, friends) has taken them up a rank. Check-ins announce
    /// themselves. Called every few minutes by the background service. The first run for a person is silent.
    /// </summary>
    public async Task AnnounceRankChangesAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var all = await users.ListAllAsync(ct);
        if (all.Count == 0) return;
        var ids = all.Select(u => u.Id).ToList();
        var allStamps = (await stamps.ListForUsersAsync(ids, ct)).ToLookup(s => s.UserId);
        var invited = await redemptions.CountsForInvitersAsync(ids, ct);
        var active = await activity.CountsAsync(ids, ct);

        var changed = false;
        foreach (var u in all)
        {
            var rating = Ranking.StatsFrom(allStamps[u.Id], invited.GetValueOrDefault(u.Id), active.GetValueOrDefault(u.Id)).RatingAt(now);
            var rank = Ranking.RankFor(rating);
            if (u.AnnouncedRank == rank.Number) continue;
            if (u.AnnouncedRank is { } told && rank.Number > told)
                await notifications.NotifyAsync(u.Id, NotificationKind.System, $"Ny rank: {rank.Emoji} {rank.Name} 🎉",
                    $"Du är nu {rank.Name} med {rating} elo.", "/rank", ct);
            u.SetAnnouncedRank(rank.Number);   // also when it goes down, so climbing back is announced again
            changed = true;
        }
        if (changed) await unitOfWork.SaveChangesAsync(ct);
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
            var thumbs = await photos.WithThumbnailAsync(stampsHere.Select(s => s.Id).ToList(), ct);
            var shots = stampsHere.Where(s => kinds.ContainsKey(s.Id))
                .Select(s => new CheckInPhoto(s.Id, names.GetValueOrDefault(s.UserId, "Okänd"), s.UserId == user, kinds[s.Id].StartsWith("video/"), thumbs.Contains(s.Id))).ToList();
            var here = await ArrivalViewsAsync(ping.Id.Value, ct);

            options.Add(new CheckInOption(ping.Id, ping.Venue.Name, ping.Venue.Address, ping.StartsAt, done,
                ping.Participants().Select(p => p.Value).ToList(), shots, here, here.FirstOrDefault(a => a.UserId == user.Value)?.Kind));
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
        var ping = await pings.GetAsync(pingId, ct) ?? throw new DomainException("Vi hittar inte pingen.");
        if (!ping.IsParticipant(user)) throw new DomainException("Det är de som är med på pingen som kan checka in.");
        if (!ping.IsCheckInOpen(now)) throw new DomainException("Det går inte att checka in på pingen just nu.");
        if (ping.Participants().Count < 2) throw new DomainException("Ni behöver vara minst två för att checka in.");

        var stamp = await StampAsync(user, ping.Venue.ExternalId!, ping.Venue.Name, DayOf(ping), now, ping.Id.Value, photo, ping.Participants().Count, ct);
        if (stamp is null) throw new DomainException("Du har redan checkat in här idag, snyggt!");

        await AnnounceToFriendsAsync(user, ping, ct);
    }

    /// <summary>How close to a bar the phone must be to check in there (GPS in a city is not exact).</summary>
    public const double HereMeters = 200;

    /// <summary>The bars the phone is at right now, the closest first.</summary>
    public async Task<IReadOnlyList<NearbyBar>> NearbyBarsAsync(GeoPosition here, CancellationToken ct = default) =>
        (await barFinder.SearchNearbyAsync(here, (int)HereMeters, new BarSearchOptions(false, 50), ct))
            .Select(b => new NearbyBar(b.ExternalId, b.Name, (int)Math.Round(b.Position.DistanceKmTo(here) * 1000)))
            .Where(b => b.Meters <= HereMeters).OrderBy(b => b.Meters).DistinctBy(b => b.BarId).ToList();

    /// <summary>
    /// Checks the user in at the bar they are at, with a photo or a short film taken there: no ping is needed, the phone's position is the proof. One stamp
    /// per bar and night (a night that runs past midnight, until five in the morning, counts as the day before). Gives back an id for the visit, which the
    /// preview picture is sent to afterwards.
    /// </summary>
    public async Task<Guid> CheckInHereAsync(UserId user, string barId, GeoPosition here, byte[] photo, CancellationToken ct = default)
    {
        var bar = (await NearbyBarsAsync(here, ct)).FirstOrDefault(b => b.BarId == barId)
            ?? throw new DomainException("Du verkar inte vara på baren. Gå dit och försök igen.");
        var now = clock.GetUtcNow();
        var visit = Guid.NewGuid();
        var night = BeerHere.Domain.Notifications.SwedenTime.Today(now.AddHours(-5));
        if (await StampAsync(user, bar.BarId, bar.Name, night, now, visit, photo, 1, ct) is null)
            throw new DomainException("Du har redan checkat in här i kväll, snyggt!");
        return visit;
    }

    /// <summary>How far from a searched place a bar can be picked (the place may be a street, not the bar itself).</summary>
    public const double PickMeters = 350;

    /// <summary>
    /// For when the phone cannot give a position: looks up a place by what was typed (a bar or a street) and lists the bars around it,
    /// the closest first. The person then picks theirs and checks in with a photo from the camera.
    /// </summary>
    public async Task<PickedBars> FindBarsByNameAsync(string term, CancellationToken ct = default)
    {
        term = term?.Trim() ?? "";
        if (term.Length is < 2 or > 100) throw new DomainException("Skriv namnet på baren eller gatan.");
        var area = await barFinder.FindAreaAsync(term, ct);
        return area is null ? new PickedBars(null, []) : new PickedBars(area.Center, await BarsAroundAsync(area.Center, ct));
    }

    private async Task<IReadOnlyList<NearbyBar>> BarsAroundAsync(GeoPosition center, CancellationToken ct) =>
        (await barFinder.SearchNearbyAsync(center, (int)PickMeters, new BarSearchOptions(false, 50), ct))
            .Select(b => new NearbyBar(b.ExternalId, b.Name, (int)Math.Round(b.Position.DistanceKmTo(center) * 1000)))
            .Where(b => b.Meters <= PickMeters).OrderBy(b => b.Meters).DistinctBy(b => b.BarId).Take(10).ToList();

    /// <summary>
    /// The same check-in as <see cref="CheckInHereAsync"/>, for a bar picked from a search (<see cref="FindBarsByNameAsync"/>) when there is no position:
    /// the photo or film from the camera is then the proof. One stamp per bar and night, as always.
    /// </summary>
    public async Task<Guid> CheckInPickedAsync(UserId user, string barId, GeoPosition searchedAround, byte[] photo, CancellationToken ct = default)
    {
        var bar = (await BarsAroundAsync(searchedAround, ct)).FirstOrDefault(b => b.BarId == barId)
            ?? throw new DomainException("Vi hittar inte baren. Sök efter den igen.");
        var now = clock.GetUtcNow();
        var visit = Guid.NewGuid();
        var night = BeerHere.Domain.Notifications.SwedenTime.Today(now.AddHours(-5));
        if (await StampAsync(user, bar.BarId, bar.Name, night, now, visit, photo, 1, ct) is null)
            throw new DomainException("Du har redan checkat in här i kväll, snyggt!");
        return visit;
    }

    /// <summary>
    /// Tells a person's friends that they are at the bar, but only if that person has turned it on. Those who were at the ping already know,
    /// blocked people are left out, and the same friend is not told about the same bar again for three hours.
    /// </summary>
    private async Task AnnounceToFriendsAsync(UserId user, Ping ping, CancellationToken ct)
    {
        try
        {
            if (!(await notifications.SharingCheckInsAsync([user], ct)).Contains(user)) return;

            var blocked = (await safety.ListBlockedEitherWayAsync(user, ct)).ToHashSet();
            var there = ping.Participants().ToHashSet();
            var friends = (await friendships.ListFriendIdsAsync(user, ct)).Where(f => !blocked.Contains(f) && !there.Contains(f)).ToList();
            if (friends.Count == 0) return;

            var name = (await users.GetAsync(user, ct))?.DisplayName ?? "En vän";
            await notifications.NotifyManyAsync(friends, NotificationKind.FriendAtBar, $"{name} är på {ping.Venue.Name} 🍻", "Titta in?", "/pings", ct, TimeSpan.FromHours(3));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // telling friends is a bonus: it must never undo a check-in that went through
        }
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
        return ping is not null && ping.IsInvolved(viewer) && !await safety.IsBlockedEitherWayAsync(viewer, photo.UserId, ct) ? photo : null;
    }

    /// <summary>
    /// The viewer's memories, newest first: their own check-in photos and clips, and the ones the others took on pings they were on, so a
    /// picture taken by one is kept for everybody who was there. People who are blocked either way are left out.
    /// </summary>
    public async Task<IReadOnlyList<Memory>> GetMemoriesAsync(UserId user, CancellationToken ct = default)
    {
        var mine = (await stamps.ListForUserAsync(user, ct)).ToList();

        var blocked = (await safety.ListBlockedEitherWayAsync(user, ct)).ToHashSet();
        var onPings = await pings.ListIdsInvolvingAsync(user, ct);
        var others = (await stamps.ListForPingsAsync(onPings, ct)).Where(s => s.UserId != user && !blocked.Contains(s.UserId)).ToList();

        var all = mine.Concat(others).ToList();
        var ids = all.Select(s => s.Id).ToList();
        var kinds = await photos.ContentTypesAsync(ids, ct);
        var thumbs = await photos.WithThumbnailAsync(ids, ct);
        var names = (await users.GetManyAsync(others.Select(s => s.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.DisplayName);

        return all.Where(s => kinds.ContainsKey(s.Id))
            .OrderByDescending(s => s.Day).ThenByDescending(s => s.StampedAt)
            .Select(s => new Memory(s.Id, s.BarId, s.BarName, s.Day, kinds[s.Id].StartsWith("video/", StringComparison.Ordinal), thumbs.Contains(s.Id),
                s.UserId == user ? null : names.GetValueOrDefault(s.UserId, "Okänd")))
            .ToList();
    }

    /// <summary>
    /// The evenings the viewer and a friend were at together (both took part in the ping), with the photos either of them took there.
    /// Nothing for people who are blocked or are not friends.
    /// </summary>
    public async Task<IReadOnlyList<Memory>> GetSharedMemoriesAsync(UserId viewer, UserId friend, CancellationToken ct = default)
    {
        if (viewer == friend) return await GetMemoriesAsync(viewer, ct);
        if (await friendships.FindActiveBetweenAsync(viewer, friend, ct) is not { Status: FriendshipStatus.Accepted }
            || await safety.IsBlockedEitherWayAsync(viewer, friend, ct))
            return [];

        var both = (await stamps.ListForUsersAsync([viewer, friend], ct)).Where(s => s.PingId is not null).ToList();
        var together = new HashSet<Guid>();
        foreach (var pingId in both.Select(s => s.PingId!.Value).Distinct())
            if (await pings.GetAsync(new PingId(pingId), ct) is { } ping && ping.IsParticipant(viewer) && ping.IsParticipant(friend))
                together.Add(pingId);

        var shared = both.Where(s => together.Contains(s.PingId!.Value)).ToList();
        var ids = shared.Select(s => s.Id).ToList();
        var kinds = await photos.ContentTypesAsync(ids, ct);
        var thumbs = await photos.WithThumbnailAsync(ids, ct);
        var names = (await users.GetManyAsync([viewer, friend], ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        return shared.Where(s => kinds.ContainsKey(s.Id))
            .OrderByDescending(s => s.Day).ThenByDescending(s => s.StampedAt)
            .Select(s => new Memory(s.Id, s.BarId, s.BarName, s.Day, kinds[s.Id].StartsWith("video/", StringComparison.Ordinal), thumbs.Contains(s.Id),
                s.UserId == viewer ? "Du" : names.GetValueOrDefault(s.UserId, "Okänd")))
            .ToList();
    }

    // ---- Preview pictures ----

    /// <summary>
    /// Saves the small preview picture the browser made of the photo that the user just took at the ping.
    /// Only the owner of the photo can do this, and only once.
    /// </summary>
    public async Task SetThumbnailAsync(UserId user, PingId pingId, byte[] thumb, CancellationToken ct = default)
    {
        var stamp = (await stamps.ListForPingAsync(pingId.Value, ct)).FirstOrDefault(s => s.UserId == user)
            ?? throw new DomainException("Du har inte checkat in här än.");
        var photo = await photos.GetForUpdateAsync(stamp.Id, ct) ?? throw new DomainException("Vi hittar inte bilden.");
        if (photo.Thumb is not null) return;
        photo.SetThumbnail(thumb);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>The preview of a photo for someone who may see the photo. Null when there is none (or the viewer may not see it).</summary>
    public async Task<byte[]?> GetThumbnailAsync(UserId viewer, Guid stampId, CancellationToken ct = default) =>
        await MayViewAsync(viewer, stampId, ct) ? await photos.GetThumbAsync(stampId, ct) : null;

    private async Task<bool> MayViewAsync(UserId viewer, Guid stampId, CancellationToken ct)
    {
        var info = await photos.GetInfoAsync(stampId, ct);
        if (info is null) return false;
        if (info.UserId == viewer) return true;
        var ping = await pings.GetAsync(new PingId(info.PingId), ct);
        return ping is not null && ping.IsInvolved(viewer) && !await safety.IsBlockedEitherWayAsync(viewer, info.UserId, ct);
    }

    // ---- Reactions ----

    /// <summary>Gives (or changes, or with the same emoji again: removes) the viewer's reaction on a photo they may see.</summary>
    public async Task ReactAsync(UserId user, Guid stampId, string emoji, CancellationToken ct = default)
    {
        if (!await MayViewAsync(user, stampId, ct)) throw new DomainException("Det går inte att reagera på den här bilden.");
        var now = clock.GetUtcNow();
        var existing = await reactions.FindAsync(stampId, user, ct);
        var announce = false;
        if (existing is null)
        {
            await reactions.AddAsync(StampReaction.Create(stampId, user, emoji, now), ct);
            announce = true;
        }
        else if (existing.Emoji == emoji) reactions.Remove(existing);
        else { existing.Change(emoji, now); announce = true; }
        await unitOfWork.SaveChangesAsync(ct);

        var owner = (await photos.GetInfoAsync(stampId, ct))!.UserId;
        if (announce && owner != user && await users.GetAsync(user, ct) is { } who)
            await notifications.NotifyAsync(owner, NotificationKind.System, $"{who.DisplayName} reagerade {emoji}",
                "På din bild från en incheckning.", "/minnen", ct);
    }

    /// <summary>The reactions on the given photos, as the viewer sees them (blocked people left out). Photos the viewer may not see give nothing.</summary>
    public async Task<IReadOnlyDictionary<Guid, StampReactions>> GetReactionsAsync(UserId viewer, IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default)
    {
        var allowed = new List<Guid>();
        foreach (var id in stampIds.Distinct())
            if (await MayViewAsync(viewer, id, ct)) allowed.Add(id);

        var blocked = (await safety.ListBlockedEitherWayAsync(viewer, ct)).ToHashSet();
        var rows = (await reactions.ListForStampsAsync(allowed, ct)).Where(r => !blocked.Contains(r.UserId)).ToList();
        var names = (await users.GetManyAsync(rows.Select(r => r.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.DisplayName);

        return allowed.ToDictionary(id => id, id =>
        {
            var mine = rows.Where(r => r.StampId == id).ToList();
            var items = StampReaction.Allowed
                .Select(e => (Emoji: e, Who: mine.Where(r => r.Emoji == e).ToList()))
                .Where(x => x.Who.Count > 0)
                .Select(x => new ReactionView(x.Emoji, x.Who.Count, x.Who.Any(r => r.UserId == viewer),
                    x.Who.Select(r => r.UserId == viewer ? "Du" : names.GetValueOrDefault(r.UserId, "Okänd")).ToList()))
                .ToList();
            return new StampReactions(items, mine.FirstOrDefault(r => r.UserId == viewer)?.Emoji);
        });
    }

    // ---- "On my way" / "here" ----

    /// <summary>People can say they are on their way from this long before the start until the check-in window closes.</summary>
    public static readonly TimeSpan ArrivalBefore = TimeSpan.FromHours(2);

    public static bool IsArrivalOpen(Ping ping, DateTimeOffset now) =>
        ping.Status == PingStatus.Open && now >= ping.StartsAt - ArrivalBefore && now <= ping.StartsAt + Ping.CheckInAfter;

    /// <summary>Sets the user's status for the ping (or clears it with null). The other people going get a notification when it is set.</summary>
    public async Task SetArrivalAsync(UserId user, PingId pingId, ArrivalKind? kind, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var ping = await pings.GetAsync(pingId, ct) ?? throw new DomainException("Vi hittar inte pingen.");
        if (!ping.IsParticipant(user)) throw new DomainException("Det är de som är med på pingen som kan säga att de är på väg.");
        if (!IsArrivalOpen(ping, now)) throw new DomainException("Det är lite för tidigt (eller för sent) för det här.");

        var existing = await arrivals.FindAsync(pingId.Value, user, ct);
        if (kind is null)
        {
            if (existing is not null) arrivals.Remove(existing);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var changed = existing is null || existing.Kind != kind;
        if (existing is null) await arrivals.AddAsync(PingArrival.Create(pingId.Value, user, kind.Value, now), ct);
        else if (changed) existing.Change(kind.Value, now);
        await unitOfWork.SaveChangesAsync(ct);

        if (changed && await users.GetAsync(user, ct) is { } who)
            await notifications.NotifyManyAsync(ping.Participants().Where(p => p != user), NotificationKind.System,
                kind == ArrivalKind.Here ? $"{who.DisplayName} är på plats 📍" : $"{who.DisplayName} är på väg 🚶",
                ping.Venue.Name, "/pings", ct);
    }

    private async Task<IReadOnlyList<ArrivalView>> ArrivalViewsAsync(Guid pingId, CancellationToken ct)
    {
        var rows = await arrivals.ListForPingsAsync([pingId], ct);
        var names = (await users.GetManyAsync(rows.Select(r => r.UserId).ToList(), ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        return rows.OrderBy(r => r.At).Select(r => new ArrivalView(r.UserId.Value, names.GetValueOrDefault(r.UserId, "Okänd"), r.Kind)).ToList();
    }
    private static DateOnly DayOf(Ping ping) => DateOnly.FromDateTime(ping.StartsAt.UtcDateTime);

    private async Task<BarStamp?> StampAsync(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, Guid pingId, byte[] photo, int groupSize, CancellationToken ct)
    {
        if (await stamps.ExistsAsync(user, barId, day, ct)) return null;
        var account = await users.GetAsync(user, ct);
        if (account is null) return null;

        var stamp = BarStamp.Create(user, barId, barName, day, now, pingId, groupSize);
        var picture = StampPhoto.Create(stamp.Id, user, pingId, photo, now);   // checks the photo before anything is saved

        var before = await StatsAsync(user, ct);
        var daysBefore = (await stamps.ListForUserAsync(user, ct)).Select(s => s.Day).ToList();
        var streakBefore = Streaks.From(daysBefore, day);
        await stamps.AddAsync(stamp, ct);
        await photos.AddAsync(picture, ct);
        await unitOfWork.SaveChangesAsync(ct);
        var after = await StatsAsync(user, ct);

        await AnnounceAsync(user, barName, day, before, after, ct);
        await AnnounceStreakAsync(account, streakBefore, Streaks.From([.. daysBefore, day], day), ct);
        await inventory.FindAtCheckInAsync(user, barId, barName, ct);   // every check-in finds something, closed
        account.SetAnnouncedRank(Ranking.RankFor(after.RatingAt(now)).Number);   // so the rank announcer does not say it twice
        await unitOfWork.SaveChangesAsync(ct);
        return stamp;
    }

    /// <summary>The first check-in of a week that extends a streak (two weeks or more) says so, and gives coins on the milestones (see <see cref="Streaks.Bonus"/>).</summary>
    private async Task AnnounceStreakAsync(User account, StreakInfo before, StreakInfo after, CancellationToken ct)
    {
        if (before.ThisWeekDone || after.Current < 2) return;
        var bonus = Streaks.Bonus(after.Current);
        if (bonus > 0) account.GiveCoins(bonus);
        await notifications.NotifyAsync(account.Id, NotificationKind.System, $"🔥 {after.Current} veckor i rad!",
            bonus > 0 ? $"Du har varit ute {after.Current} veckor i rad. +{bonus} mynt till dig 🪙" : $"Du har varit ute {after.Current} veckor i rad. Håll den vid liv!", "/profile", ct);
    }

    /// <summary>
    /// A nudge on Friday afternoon, and a last call on Sunday afternoon, to people whose streak (two weeks or more) has no check-in this week yet.
    /// Called every minute, it only does anything in the first minutes of those hours.
    /// </summary>
    public async Task SendStreakRemindersAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var local = BeerHere.Domain.Notifications.SwedenTime.Local(now);
        var last = local.DayOfWeek == DayOfWeek.Sunday && local.Hour == 15;
        if (local.Minute >= 10 || !(last || (local.DayOfWeek == DayOfWeek.Friday && local.Hour == 16))) return;

        var today = BeerHere.Domain.Notifications.SwedenTime.Today(now.AddHours(-5));
        var all = (await users.ListAllAsync(ct)).Select(u => u.Id).ToList();
        foreach (var group in (await stamps.ListForUsersAsync(all, ct)).GroupBy(s => s.UserId))
        {
            var streak = Streaks.From(group.Select(s => s.Day), today);
            if (!streak.AtRisk || streak.Current < 2) continue;
            await notifications.NotifyAsync(group.Key, NotificationKind.System,
                last ? $"Sista chansen för din streak 🔥" : $"Din streak på {streak.Current} veckor 🔥",
                last ? $"Checka in någonstans i kväll så håller du {streak.Current} veckor i rad." : "Ta en öl med någon före söndag, så lever den vidare.",
                "/checkin", ct, TimeSpan.FromDays(2));
        }
    }

    private async Task AnnounceAsync(UserId user, string barName, DateOnly day, CollectorStats before, CollectorStats after, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var (afterElo, beforeElo) = (after.RatingAt(now), before.RatingAt(now));
        var gained = afterElo - beforeElo;
        var rankUp = Ranking.RankFor(afterElo).Number > Ranking.RankFor(beforeElo).Number
            ? Ranking.RankFor(afterElo) : null;

        if (rankUp is not null)
            await notifications.NotifyAsync(user, NotificationKind.System, $"Ny rank: {rankUp.Emoji} {rankUp.Name} 🎉",
                $"Du är nu {rankUp.Name} med {afterElo} elo. Stämpel: {barName}.", "/profile", ct);
        else
            await notifications.NotifyAsync(user, NotificationKind.System, $"+{gained} elo · {barName} 🍺",
                $"Du har nu {afterElo} elo ({day:yyyy-MM-dd}).", "/profile", ct);
    }

    private async Task<CollectorStats> StatsAsync(UserId user, CancellationToken ct) =>
        Ranking.StatsFrom(await stamps.ListForUserAsync(user, ct), await redemptions.CountForInviterAsync(user, ct), await ActivityOfAsync(user, ct));

    private async Task<ActivityCounts> ActivityOfAsync(UserId user, CancellationToken ct) =>
        (await activity.CountsAsync([user], ct)).GetValueOrDefault(user, ActivityCounts.None);

    /// <summary>
    /// A collector's profile. Visible to the person themselves and to their friends, not to anyone else.
    /// </summary>
    public async Task<CollectorProfile> GetProfileAsync(UserId viewer, UserId target, CancellationToken ct = default)
    {
        if (viewer != target)
        {
            var friendship = await friendships.FindActiveBetweenAsync(viewer, target, ct);
            if (friendship?.Status != FriendshipStatus.Accepted || await safety.IsBlockedEitherWayAsync(viewer, target, ct))
                throw new DomainException("Du kan titta på dina vänners profiler.");
        }

        var user = await users.GetAsync(target, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var mine = await stamps.ListForUserAsync(target, ct);
        var stats = Ranking.StatsFrom(mine, await redemptions.CountForInviterAsync(target, ct), await ActivityOfAsync(target, ct));
        var now = clock.GetUtcNow();
        var rating = stats.RatingAt(now);

        var visits = mine.GroupBy(s => s.BarId).ToDictionary(g => g.Key, g => (Name: g.First().BarName, Count: g.Count()));
        var area = await SafeAreaBarsAsync(ct);

        var collection = area.Select(b => new CollectionBar(b.ExternalId, b.Name, b.Kind,
                visits.TryGetValue(b.ExternalId, out var v) ? v.Count : 0, b.ImageUrl, b.ImageSourceUrl))
            .OrderByDescending(b => b.Collected).ThenBy(b => b.Name).ToList();
        var inCollection = area.Select(b => b.ExternalId).ToHashSet();
        var others = visits.Where(kv => !inCollection.Contains(kv.Key))
            .Select(kv => new CollectionBar(kv.Key, kv.Value.Name, BarKind.Bar, kv.Value.Count))
            .OrderByDescending(b => b.Visits).ThenBy(b => b.Name).ToList();

        return new CollectorProfile(UserSummary.From(user, now), viewer == target && user.IsSuperAdmin,
            Ranking.RankFor(rating), Ranking.NextRank(rating), rating, stats.Parts(now),
            CollectionName, collection, others,
            stats.Stamps, stats.DistinctBars, (await friendships.ListFriendIdsAsync(target, ct)).Count, stats.InvitedFriends,
            Streaks.From(mine.Select(s => s.Day), BeerHere.Domain.Notifications.SwedenTime.Today(now.AddHours(-5))));
    }

    /// <summary>A short rank summary per friend (rank and rating), for lists. Strangers get none.</summary>
    public async Task<IReadOnlyDictionary<UserId, CollectorSummary>> GetSummariesAsync(
        UserId viewer, IReadOnlyCollection<UserId> people, CancellationToken ct = default)
    {
        var friendIds = (await friendships.ListFriendIdsAsync(viewer, ct)).ToHashSet();
        var ids = people.Where(p => p == viewer || friendIds.Contains(p)).Distinct().ToList();
        var allStamps = (await stamps.ListForUsersAsync(ids, ct)).ToLookup(s => s.UserId);
        var invited = await redemptions.CountsForInvitersAsync(ids, ct);
        var active = await activity.CountsAsync(ids, ct);

        return ids.ToDictionary(id => id, id =>
        {
            var stats = Ranking.StatsFrom(allStamps[id], invited.GetValueOrDefault(id), active.GetValueOrDefault(id));
            var rating = stats.RatingAt(clock.GetUtcNow());
            return new CollectorSummary(Ranking.RankFor(rating), rating);
        });
    }

    /// <summary>One row on the friends' leaderboard.</summary>
    public sealed record LeaderboardRow(UserId UserId, string Name, long? AvatarVersion, Rank Rank, int Rating, bool IsMe);

    /// <summary>The viewer and their friends (not blocked), highest elo first.</summary>
    public async Task<IReadOnlyList<LeaderboardRow>> GetLeaderboardAsync(UserId viewer, CancellationToken ct = default)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(viewer, ct)).ToHashSet();
        var ids = (await friendships.ListFriendIdsAsync(viewer, ct)).Where(f => !blocked.Contains(f)).Append(viewer).Distinct().ToList();
        var summaries = await GetSummariesAsync(viewer, ids, ct);
        var accounts = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);
        return ids.Where(id => summaries.ContainsKey(id) && accounts.ContainsKey(id))
            .Select(id => new LeaderboardRow(id, accounts[id].DisplayName, accounts[id].AvatarVersion, summaries[id].Rank, summaries[id].Rating, id == viewer))
            .OrderByDescending(r => r.Rating).ThenBy(r => r.Name).ToList();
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
