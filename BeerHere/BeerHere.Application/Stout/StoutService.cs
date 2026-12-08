using BeerHere.Application.Bars;
using BeerHere.Application.Friends;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Stout;

public sealed record SplitResult(Guid Id, double Ratio, double Score, double Off, string Verdict, bool NewBest);

public sealed record SplitEntry(Guid Id, UserSummary Who, string BarId, string BarName, double Score, double Off, DateTimeOffset At, bool Mine, SplitMarks? Marks = null);

public sealed record SplitBoard(IReadOnlyList<SplitEntry> Friends, IReadOnlyList<SplitEntry> Mine);

/// <summary>Where the G's top and bottom and the beer line were put, as shares of the photo's height from its top.</summary>
public sealed record SplitMarks(double Top, double Bottom, double Line);

public sealed record DuelSide(UserSummary Who, bool Done, double? Score, double? Off, Guid? SplitId, SplitMarks? Marks = null);

public sealed record DuelView(
    Guid Id, string BarName, DuelStatus Status, string? Code, DuelSide Me, DuelSide? Other, UserSummary? Winner,
    bool Draw, bool IAmChallenger, bool IWon, DateTimeOffset CreatedAt);

/// <summary>What the person who scans a code sees before joining.</summary>
public sealed record DuelInvite(Guid Id, string BarName, UserSummary Challenger, bool CanJoin, string? Reason);

public sealed record DuelRecord(int Wins, int Losses, int Draws);

/// <summary>What an ordinary beer costs at a bar. <see cref="Reports"/> is how many guests said so (0 when it comes from the bar's own menu).</summary>
public sealed record BeerPriceView(int Sek, int Reports, bool Estimated = false)
{
    public bool FromGuests => Reports > 0;
}

public sealed record ChallengeWinner(UserSummary Who, double Score, string BarName);

/// <summary>This week's bar and how it is going. <see cref="Board"/> is the best splits there this week among friends and you.</summary>
public sealed record ChallengeView(
    string BarId, string BarName, double Latitude, double Longitude, DateTimeOffset EndsAt,
    double? MyBest, IReadOnlyList<SplitEntry> Board, ChallengeWinner? LastWinner);

public sealed class StoutService(
    IBarFinder finder,
    BeerHere.Application.Items.AdminGiftService prizes,
    BeerHere.Application.Common.IReadCache cache,
    BeerHere.Application.Notifications.NotificationService notifications,
    IMenuScanQueue menuQueue,
    IStoutRepository stout,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Says "they serve stout here". Counts as a report, so a bar many people confirm is trusted more.</summary>
    public async Task ReportStoutAsync(UserId me, string barId, string name, double lat, double lon, CancellationToken ct = default)
    {
        Validate(barId, name);
        await EnsureBarAsync(barId, name, lat, lon, ct);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate(FlagGroup);
    }

    /// <summary>Measures and saves a split. The three heights are shares (0 to 1) from the top of the photo.</summary>
    public async Task<SplitResult> SubmitAsync(UserId me, string barId, string name, double lat, double lon, byte[] photo,
        double gTop, double gBottom, double beerLine, double? userLat = null, double? userLon = null, CancellationToken ct = default)
    {
        Validate(barId, name);
        CheckMarks(gTop, gBottom, beerLine);

        var now = clock.GetUtcNow();
        var challenge = await ThisWeeksChallengeAsync(now, ct);
        if (challenge is not null && challenge.BarId == barId.Trim())   // splits for the week's challenge only count if you are really there
        {
            if (userLat is null || userLon is null) throw new DomainException("Vi behöver din plats för att se att du är på baren. Tillåt platsåtkomst och testa igen.");
            await EnsureAtBarAsync(barId.Trim(), challenge.BarName, userLat.Value, userLon.Value, ct);
        }
        var ratio = SplitTheG.Ratio(gTop, gBottom, beerLine);
        var split = GSplit.Create(me, barId, name, ratio, photo, now, gTop, gBottom, beerLine);

        var best = (await stout.BestPerUserAsync([me], 1, ct)).Select(r => r.Score).DefaultIfEmpty(-1).Max();
        var bestThisWeek = challenge is null ? -1 : (await stout.ListSplitsAtBarAsync(challenge.BarId, challenge.StartsAt, challenge.EndsAt, ct)).Where(r => r.UserId == me).Select(r => r.Score).DefaultIfEmpty(-1).Max();
        await stout.AddSplitAsync(split, ct);
        await EnsureBarAsync(barId, name, lat, lon, ct);   // someone poured a stout there, so they have it
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate(FlagGroup);

        if (challenge is not null && challenge.BarId == barId.Trim() && split.Score > bestThisWeek) await TellOvertakenAsync(me, challenge, split.Score, bestThisWeek, ct);
        return new SplitResult(split.Id, ratio, split.Score, SplitTheG.Off(ratio), SplitTheG.Verdict(ratio), split.Score > best);
    }

    /// <summary>The best splits among friends (and you), and your own latest ones.</summary>
    public async Task<SplitBoard> BoardAsync(UserId me, CancellationToken ct = default)
    {
        var ids = await VisibleAsync(me, ct);
        var best = await stout.BestPerUserAsync(ids, 20, ct);
        var recent = await stout.RecentAsync(me, 10, ct);
        var who = await NamesAsync(ids, ct);
        return new SplitBoard(best.Select(r => Entry(r, me, who)).ToList(), recent.Select(r => Entry(r, me, who)).ToList());
    }

    /// <summary>The best splits made at one bar, by friends and you.</summary>
    public async Task<IReadOnlyList<SplitEntry>> BarBoardAsync(UserId me, string barId, CancellationToken ct = default)
    {
        var visible = (await VisibleAsync(me, ct)).ToHashSet();
        var rows = (await stout.BestAtBarAsync(barId, 50, ct)).Where(r => visible.Contains(r.UserId)).Take(5).ToList();
        var who = await NamesAsync(rows.Select(r => r.UserId).Distinct().ToList(), ct);
        return rows.Select(r => Entry(r, me, who)).ToList();
    }

    /// <summary>Which of these bars are known to pour stout, and how many have said so.</summary>
    private sealed record Flag(int Reports, string? Evidence, int? Price = null, int PriceReports = 0);
    private const string FlagGroup = "stout-flags";
    private static readonly TimeSpan FlagTtl = TimeSpan.FromMinutes(2);

    /// <summary>What is known about each bar, remembered per bar for a couple of minutes (also that nothing is known), and refreshed in one query for the ones not remembered.</summary>
    private async Task<Dictionary<string, Flag>> FlagsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct)
    {
        var result = new Dictionary<string, Flag>();
        var missing = new List<string>();
        foreach (var id in barIds.Distinct())
            if (cache.TryGet(FlagGroup, id, out Flag? flag) && flag is not null) result[id] = flag; else missing.Add(id);

        if (missing.Count > 0)
        {
            var reports = (await stout.ListBarsAsync(missing, ct)).ToDictionary(b => b.BarId, b => b.Reports);
            var scans = (await stout.ListScansAsync(missing, ct)).ToDictionary(m => m.BarId);
            var guestPrices = (await stout.ListPriceReportsAsync(missing, ct)).GroupBy(r => r.BarId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var id in missing)
            {
                var found = scans.TryGetValue(id, out var scan) && scan.Status == MenuScanStatus.Found;
                var price = scans.TryGetValue(id, out var any) && any.Status != MenuScanStatus.Unreachable ? any.BeerPrice : null;
                // the bar's own menu comes first; what guests say is used where the menu has no price
                var fresh = guestPrices.GetValueOrDefault(id)?.Where(r => clock.GetUtcNow() - r.ReportedAt <= BeerPriceReport.Valid).ToList() ?? [];
                var guest = BeerPriceReport.Typical(fresh, clock.GetUtcNow());
                var flag = new Flag(Math.Max(reports.GetValueOrDefault(id), found ? 1 : 0), found ? scan!.Evidence : null, price ?? guest, price is null && guest is not null ? fresh.Count : 0);   // the bar's own menu counts as one
                cache.Set(FlagGroup, id, flag, FlagTtl);
                result[id] = flag;
            }
        }
        return result;
    }

    /// <summary>Which of these bars are known to pour stout, and how many have said so.</summary>
    public async Task<IReadOnlyDictionary<string, int>> StoutBarsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default) =>
        barIds.Count == 0 ? new Dictionary<string, int>()
            : (await FlagsAsync(barIds, ct)).Where(x => x.Value.Reports > 0).ToDictionary(x => x.Key, x => x.Value.Reports);

    /// <summary>For bars whose own website mentions stout: the words around it.</summary>
    public async Task<IReadOnlyDictionary<string, string>> MenuEvidenceAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default) =>
        barIds.Count == 0 ? new Dictionary<string, string>()
            : (await FlagsAsync(barIds, ct)).Where(x => x.Value.Evidence is not null).ToDictionary(x => x.Key, x => x.Value.Evidence!);

    /// <summary>What a beer is taken to cost when nothing is known about the bar or the area, in kronor (draught, about 40 cl, at an ordinary bar).</summary>
    public const int DefaultBeerSek = 75;

    /// <summary>The fewest bars with a known price that an area's typical price is worked out from.</summary>
    public const int MinBarsForAreaPrice = 3;

    /// <summary>
    /// What an ordinary beer costs at each of these bars, in kronor. The bar's own menu comes first, then what guests say. A bar with neither gets an
    /// estimate, marked as one: the middle price of the other bars among these that do have one (three or more), or else <see cref="DefaultBeerSek"/>.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, BeerPriceView>> BeerPricesAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default)
    {
        if (barIds.Count == 0) return new Dictionary<string, BeerPriceView>();
        var flags = await FlagsAsync(barIds, ct);
        var known = flags.Where(x => x.Value.Price is not null).ToDictionary(x => x.Key, x => new BeerPriceView(x.Value.Price!.Value, x.Value.PriceReports));

        var sorted = known.Values.Select(v => v.Sek).Order().ToList();
        var guess = sorted.Count >= MinBarsForAreaPrice ? sorted[sorted.Count / 2] : DefaultBeerSek;
        var result = new Dictionary<string, BeerPriceView>(known);
        foreach (var id in barIds.Distinct()) if (!result.ContainsKey(id)) result[id] = new BeerPriceView(guess, 0, Estimated: true);
        return result;
    }

    /// <summary>A guest says what an ordinary beer (about 40 cl) costs here. One report per guest and bar: a new one replaces the old.</summary>
    public async Task ReportBeerPriceAsync(UserId me, string barId, string barName, int sek, CancellationToken ct = default)
    {
        Validate(barId, barName);
        var now = clock.GetUtcNow();
        var existing = await stout.GetPriceReportAsync(barId.Trim(), me, ct);
        if (existing is null) await stout.AddPriceReportAsync(BeerPriceReport.Create(barId, me, sek, now), ct);
        else existing.Change(sek, now);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate(FlagGroup);
    }

    /// <summary>How many bars are still waiting to have their menu looked at.</summary>
    public int MenuScansPending => menuQueue.Pending;

    /// <summary>Has the website of each of these bars looked at, in the background and in turn (those done recently are skipped).</summary>
    public void QueueMenuScans(IEnumerable<BarInfo> bars) =>
        menuQueue.Enqueue(bars.Where(b => !string.IsNullOrWhiteSpace(b.Website)).Select(b => new MenuTarget(b.ExternalId, b.Name, b.Website!)));

    /// <summary>The photo of a split, if the viewer took it or is a friend of the one who did.</summary>
    public async Task<byte[]?> GetPhotoAsync(UserId viewer, Guid id, CancellationToken ct = default)
    {
        var split = await stout.GetSplitAsync(id, ct);
        if (split is null) return null;
        if (split.UserId == viewer) return split.Photo;
        return (await VisibleAsync(viewer, ct)).Contains(split.UserId) ? split.Photo : null;
    }

    // ---- The week's challenge ----

    private sealed record ChallengeInfo(string WeekKey, string BarId, string BarName, double Latitude, double Longitude, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    /// <summary>This week's challenge as it is stored (it does not change during the week). Remembered for ten minutes, but only once there is one.</summary>
    private async Task<ChallengeInfo?> ThisWeeksChallengeAsync(DateTimeOffset now, CancellationToken ct)
    {
        var key = BarDrops.WeekKey(now);
        if (cache.TryGet("challenge", key, out ChallengeInfo? known) && known is not null) return known;
        var found = await stout.GetChallengeAsync(key, ct);
        if (found is null) return null;
        var info = new ChallengeInfo(found.WeekKey, found.BarId, found.BarName, found.Latitude, found.Longitude, found.StartsAt, found.EndsAt);
        cache.Set("challenge", key, info, TimeSpan.FromMinutes(10));
        return info;
    }

    /// <summary>The bar of the week (picked the first time anyone asks), or null while no bar is known to pour stout.</summary>
    public async Task<WeeklyChallenge?> EnsureChallengeAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var key = BarDrops.WeekKey(now);
        var existing = await stout.GetChallengeAsync(key, ct);
        if (existing is not null) return existing;

        var bar = WeeklyChallenge.Pick(await stout.ListAllBarsAsync(ct), key);
        if (bar is null) return null;
        var made = WeeklyChallenge.Create(key, bar, BarDrops.WeekStarts(now), BarDrops.WeekEnds(now));
        await stout.AddChallengeAsync(made, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // the week's bar is announced to everyone, once (those who turned the category off are skipped by the notification itself)
        try
        {
            var everyone = (await users.ListAllAsync(ct)).Select(u => u.Id).ToList();
            await notifications.NotifyManyAsync(everyone, NotificationKind.System, "Veckans Guinness-utmaning 🏆", $"{made.BarName}. Närmast mitten av G:et vinner ett skin.", "/splitg", ct, TimeSpan.FromDays(6));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        return made;
    }

    public async Task<ChallengeView?> ChallengeAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var current = await EnsureChallengeAsync(now, ct);
        var last = await stout.GetChallengeAsync(BarDrops.WeekKey(now.AddDays(-7)), ct);
        ChallengeWinner? winner = null;
        if (last is { WinnerId: { } w, WinnerScore: { } sc })
            winner = new ChallengeWinner((await NamesAsync([w], ct))[w], sc, last.BarName);
        if (current is null) return null;

        var visible = await VisibleAsync(me, ct);
        var rows = (await stout.ListSplitsAtBarAsync(current.BarId, current.StartsAt, current.EndsAt, ct)).Where(r => visible.Contains(r.UserId)).ToList();
        var best = rows.OrderByDescending(r => r.Score).ThenBy(r => r.CreatedAt).DistinctBy(r => r.UserId).Take(5).ToList();
        var who = await NamesAsync(best.Select(r => r.UserId).Distinct().ToList(), ct);
        var mine = rows.Where(r => r.UserId == me).Select(r => (double?)r.Score).DefaultIfEmpty(null).Max();
        return new ChallengeView(current.BarId, current.BarName, current.Latitude, current.Longitude, current.EndsAt, mine,
            best.Select(r => Entry(r, me, who)).ToList(), winner);
    }

    /// <summary>Friends who were ahead of this person before and are now behind are told they were overtaken.</summary>
    private async Task TellOvertakenAsync(UserId me, ChallengeInfo challenge, double newScore, double oldBest, CancellationToken ct)
    {
        try
        {
            var friends = (await VisibleAsync(me, ct)).Where(f => f != me).ToHashSet();
            var rows = await stout.ListSplitsAtBarAsync(challenge.BarId, challenge.StartsAt, challenge.EndsAt, ct);
            var passed = rows.Where(r => friends.Contains(r.UserId)).GroupBy(r => r.UserId).Select(g => (Who: g.Key, Best: g.Max(r => r.Score)))
                .Where(x => x.Best >= oldBest && x.Best < newScore).Select(x => x.Who).ToList();
            if (passed.Count == 0) return;

            var name = (await NamesAsync([me], ct))[me].DisplayName;
            await notifications.NotifyManyAsync(passed, NotificationKind.System, "Du blev omkörd i veckans utmaning", $"{name} har {newScore.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} på {challenge.BarName}.", "/splitg", ct, TimeSpan.FromHours(6));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
    }

    /// <summary>A day before the week ends, everyone who has taken part is told where they stand. Once per week.</summary>
    public async Task<bool> RemindAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var current = await stout.GetChallengeAsync(BarDrops.WeekKey(now), ct);
        if (current is null || current.ReminderSent || current.EndsAt - now > TimeSpan.FromHours(24)) return false;

        current.MarkReminded();   // first, so it can never be sent twice
        await unitOfWork.SaveChangesAsync(ct);

        var rows = await stout.ListSplitsAtBarAsync(current.BarId, current.StartsAt, current.EndsAt, ct);
        var ranking = rows.GroupBy(r => r.UserId).Select(g => (Who: g.Key, Best: g.Max(r => r.Score))).OrderByDescending(x => x.Best).ToList();
        for (var i = 0; i < ranking.Count; i++)
        {
            var place = i == 0 ? "Du leder" : $"Du ligger {i + 1}:a";
            await notifications.NotifyAsync(ranking[i].Who, NotificationKind.System, "Utmaningen slutar snart ⏳", $"{place} på {current.BarName}. Imorgon är det över.", "/splitg", ct, TimeSpan.FromHours(20));
        }
        return ranking.Count > 0;
    }

    /// <summary>
    /// Hands out last week's prize: the closest to the middle of the G at that week's bar, among everybody, wins a really good skin.
    /// Run now and then; it does nothing until the week is over and nothing twice.
    /// </summary>
    public async Task<bool> AwardAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var last = await stout.GetChallengeAsync(BarDrops.WeekKey(now.AddDays(-7)), ct);
        if (last is null || last.Settled || now < last.EndsAt) return false;

        var best = (await stout.ListSplitsAtBarAsync(last.BarId, last.StartsAt, last.EndsAt, ct))
            .OrderByDescending(r => r.Score).ThenBy(r => r.CreatedAt).FirstOrDefault();
        if (best is null) { last.Settle(null, null, null); await unitOfWork.SaveChangesAsync(ct); return true; }

        last.Settle(best.UserId, best.Id, best.Score);   // settled first, so a failure in the prize never hands it out twice
        await unitOfWork.SaveChangesAsync(ct);

        var name = (await NamesAsync([best.UserId], ct))[best.UserId].DisplayName;
        await prizes.GrantRandomAsync(best.UserId, name, "Du vann veckans Guinness-utmaning 🏆",
            $"{best.Score.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} poäng på {last.BarName}. Öppna priset i förrådet.", null, ct);
        return true;
    }

    // ---- Duels: two friends at the same bar ----

    /// <summary>How close to the bar you must stand (checked against the map data, not against what the phone says about the bar).</summary>
    public const int NearMeters = 150;

    /// <summary>Starts a duel and gives its code, which the friend scans. Only possible while standing near the bar.</summary>
    public async Task<DuelView> StartDuelAsync(UserId me, string barId, string barName, double lat, double lon, CancellationToken ct = default)
    {
        Validate(barId, barName);
        await EnsureAtBarAsync(barId, barName, lat, lon, ct);

        var now = clock.GetUtcNow();
        foreach (var old in await stout.ListDuelsAsync(me, 20, ct))
            if (old.ChallengerId == me && old.Status == DuelStatus.Open) old.Cancel(me);   // one shown code at a time

        var duel = SplitDuel.Open(me, barId, barName, NewCode(), now);
        await stout.AddDuelAsync(duel, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await ViewAsync(duel, me, ct);
    }

    /// <summary>Looks at a scanned code: who is challenging, where, and whether the viewer can take it.</summary>
    public async Task<DuelInvite> GetInviteAsync(UserId me, string code, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelByCodeAsync(code ?? "", ct) ?? throw new DomainException("Den koden hittar vi inte.");
        var now = clock.GetUtcNow();
        var who = (await NamesAsync([duel.ChallengerId], ct))[duel.ChallengerId];
        var friends = (await VisibleAsync(me, ct)).Contains(duel.ChallengerId);

        string? reason = duel.Status switch
        {
            _ when duel.ChallengerId == me => "Det här är din egen kod. Be din kompis skanna den.",
            DuelStatus.Open when duel.IsExpired(now) => "Koden hann gå ut. Be om en ny.",
            DuelStatus.Open when !friends => "Du måste vara vän med " + who.DisplayName + " för att duellera.",
            DuelStatus.Open => null,
            _ => "Den här duellen är redan igång eller klar.",
        };
        return new DuelInvite(duel.Id, duel.BarName, who, reason is null, reason);
    }

    /// <summary>Takes a duel by its code. The joiner has to be a friend and standing near the same bar.</summary>
    public async Task<Guid> JoinDuelAsync(UserId me, string code, double lat, double lon, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelByCodeAsync(code ?? "", ct) ?? throw new DomainException("Den koden hittar vi inte.");
        if (!(await VisibleAsync(me, ct)).Contains(duel.ChallengerId)) throw new DomainException("Du behöver vara vän med den som startade duellen.");
        await EnsureAtBarAsync(duel.BarId, duel.BarName, lat, lon, ct);

        duel.Join(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return duel.Id;
    }

    /// <summary>Hands in the viewer's glass for a duel, measured the same way as a normal split.</summary>
    public async Task<SplitResult> SubmitDuelAsync(UserId me, Guid duelId, byte[] photo, double gTop, double gBottom, double beerLine, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelAsync(duelId, ct) ?? throw new DomainException("Vi hittar inte duellen.");
        if (!duel.Involves(me)) throw new DomainException("Du är inte med i den här duellen.");
        CheckMarks(gTop, gBottom, beerLine);

        var now = clock.GetUtcNow();
        var ratio = SplitTheG.Ratio(gTop, gBottom, beerLine);
        var split = GSplit.Create(me, duel.BarId, duel.BarName, ratio, photo, now, gTop, gBottom, beerLine, duel.Id);
        duel.Submit(me, ratio, split.Id, now);   // refuses when the duel is not on, before anything is saved

        var best = (await stout.BestPerUserAsync([me], 1, ct)).Select(r => r.Score).DefaultIfEmpty(-1).Max();
        await stout.AddSplitAsync(split, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new SplitResult(split.Id, ratio, split.Score, SplitTheG.Off(ratio), SplitTheG.Verdict(ratio), split.Score > best);
    }

    public async Task<DuelView> GetDuelAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelAsync(id, ct);
        if (duel is null || !duel.Involves(me)) throw new DomainException("Vi hittar inte duellen.");
        var before = duel.Status;
        duel.Expire(clock.GetUtcNow());
        if (duel.Status != before) await unitOfWork.SaveChangesAsync(ct);
        return await ViewAsync(duel, me, ct);
    }

    /// <summary>The viewer's duels, newest first (ones that ran out of time are left out).</summary>
    public async Task<IReadOnlyList<DuelView>> ListDuelsAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var shown = (await stout.ListDuelsAsync(me, 12, ct)).Where(d => d.Status is not DuelStatus.Cancelled && !d.IsExpired(now)).ToList();
        var views = new List<DuelView>();
        foreach (var d in shown) views.Add(await ViewAsync(d, me, ct));
        return views;
    }

    public async Task<DuelRecord> RecordAsync(UserId me, CancellationToken ct = default)
    {
        var done = (await stout.ListDuelsAsync(me, 1000, ct)).Where(d => d.Status == DuelStatus.Finished).ToList();
        return new DuelRecord(done.Count(d => d.WinnerId == me), done.Count(d => d.WinnerId is not null && d.WinnerId != me), done.Count(d => d.Draw));
    }

    public async Task CancelDuelAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelAsync(id, ct) ?? throw new DomainException("Vi hittar inte duellen.");
        duel.Cancel(me);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<DuelView> ViewAsync(SplitDuel d, UserId me, CancellationToken ct)
    {
        var ids = new List<UserId> { d.ChallengerId };
        if (d.OpponentId is { } o) ids.Add(o);
        var who = await NamesAsync(ids, ct);

        var iAmChallenger = d.ChallengerId == me;
        var marks = (await stout.ListRowsAsync(new[] { d.ChallengerSplitId, d.OpponentSplitId }.OfType<Guid>().ToList(), ct)).ToDictionary(r => r.Id, r => new SplitMarks(r.GTop, r.GBottom, r.BeerLine));
        DuelSide Side(UserId id, double? ratio, Guid? split, bool visible) =>
            new(who[id], ratio is not null, ratio is { } r && visible ? SplitTheG.Score(r) : null, ratio is { } r2 && visible ? SplitTheG.Off(r2) : null, visible ? split : null,
                visible && split is { } sid ? marks.GetValueOrDefault(sid) : null);

        var finished = d.Status == DuelStatus.Finished;   // the other one's glass is secret until both are in
        var mine = iAmChallenger ? Side(d.ChallengerId, d.ChallengerRatio, d.ChallengerSplitId, true)
                                 : Side(d.OpponentId!.Value, d.OpponentRatio, d.OpponentSplitId, true);
        DuelSide? other = iAmChallenger
            ? (d.OpponentId is { } oid ? Side(oid, d.OpponentRatio, d.OpponentSplitId, finished) : null)
            : Side(d.ChallengerId, d.ChallengerRatio, d.ChallengerSplitId, finished);

        return new DuelView(d.Id, d.BarName, d.Status, iAmChallenger && d.Status == DuelStatus.Open ? d.Code : null, mine, other,
            d.WinnerId is { } w ? who[w] : null, d.Draw, iAmChallenger, d.WinnerId == me, d.CreatedAt);
    }

    private async Task EnsureAtBarAsync(string barId, string barName, double lat, double lon, CancellationToken ct)
    {
        var position = new GeoPosition(lat, lon);
        IReadOnlyList<BarInfo> near;
        try { near = await finder.SearchNearbyAsync(position, NearMeters, new BarSearchOptions(false, 60), ct); }
        catch (BarSearchUnavailableException) { throw new DomainException("Kartan svarar inte just nu, så vi kan inte se var du är. Testa igen om en stund."); }
        if (!near.Any(b => b.ExternalId == barId)) throw new DomainException($"Du verkar inte vara vid {barName}. Gå närmare baren och försök igen.");
    }

    private static string NewCode() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_');

    /// <summary>The marks must be inside the photo, with the G upright, big enough to measure, and the beer not far outside it.</summary>
    private static void CheckMarks(double gTop, double gBottom, double beerLine)
    {
        if (!(gTop is >= 0 and <= 1) || !(gBottom is >= 0 and <= 1) || !(beerLine is >= 0 and <= 1)) throw new DomainException("Markeringarna behöver ligga inne i bilden.");
        if (gBottom - gTop < 0.06) throw new DomainException("G:et är lite litet i bilden. Ta bilden närmare så syns det bättre.");
        if (beerLine < gTop - (gBottom - gTop) || beerLine > gBottom + (gBottom - gTop)) throw new DomainException("Ölen står lite för långt från G:et för att räknas som en split.");
    }

    /// <summary>One split with where its marks were put, if the viewer took it or is a friend of the one who did.</summary>
    public async Task<SplitEntry?> GetEntryAsync(UserId viewer, Guid id, CancellationToken ct = default)
    {
        var row = (await stout.ListRowsAsync([id], ct)).FirstOrDefault();
        var visible = await VisibleAsync(viewer, ct);
        if (row is null || !visible.Contains(row.UserId)) return null;
        return Entry(row, viewer, await NamesAsync([row.UserId], ct));
    }

    /// <summary>The one who lost says the result is wrong. The duel then counts for no one.</summary>
    public async Task DisputeDuelAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var duel = await stout.GetDuelAsync(id, ct) ?? throw new DomainException("Vi hittar inte duellen.");
        duel.Dispute(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<List<UserId>> VisibleAsync(UserId me, CancellationToken ct)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        return (await friendships.ListFriendIdsAsync(me, ct)).Where(f => !blocked.Contains(f)).Append(me).Distinct().ToList();
    }

    private async Task<Dictionary<UserId, UserSummary>> NamesAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id, u => UserSummary.From(u, now));
    }

    private static SplitEntry Entry(GSplitRow r, UserId me, Dictionary<UserId, UserSummary> who) =>
        new(r.Id, who.GetValueOrDefault(r.UserId) ?? new UserSummary(r.UserId, "Okänd"), r.BarId, r.BarName, r.Score, SplitTheG.Off(r.Ratio), r.CreatedAt, r.UserId == me, new SplitMarks(r.GTop, r.GBottom, r.BeerLine));

    private async Task EnsureBarAsync(string barId, string name, double lat, double lon, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var bar = await stout.GetBarAsync(barId.Trim(), ct);
        if (bar is null) await stout.AddBarAsync(StoutBar.Create(barId, name, lat, lon, now), ct);
        else bar.Confirm(now);
    }

    private static void Validate(string barId, string name)
    {
        if (string.IsNullOrWhiteSpace(barId) || barId.Length > 100) throw new DomainException("Berätta vilken bar du står på.");
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Baren saknar namn.");
    }
}
