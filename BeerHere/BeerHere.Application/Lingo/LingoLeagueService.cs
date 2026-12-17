using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Lingo;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Lingo;

/// <summary>What a set of saved rows adds up to: streaks and points.</summary>
public static class LingoStats
{
    public static readonly LingoKind[] AllKinds = [LingoKind.Sentences, LingoKind.Numbers, LingoKind.Script];

    /// <summary>The days when all three chapters were completed.</summary>
    public static HashSet<DateOnly> FullDays(IEnumerable<LingoProgress> rows) =>
        rows.Where(r => r.Completed).GroupBy(r => r.Date).Where(g => AllKinds.All(k => g.Any(r => r.Kind == k))).Select(g => g.Key).ToHashSet();

    /// <summary>Days in a row ending today (or yesterday, if today is not done yet), and the longest run ever.</summary>
    public static (int Streak, int Best) Streaks(IReadOnlySet<DateOnly> full, DateOnly today)
    {
        var streak = 0;
        for (var d = full.Contains(today) ? today : today.AddDays(-1); full.Contains(d); d = d.AddDays(-1)) streak++;
        var best = 0;
        foreach (var start in full.Where(d => !full.Contains(d.AddDays(-1))))
        {
            var length = 0;
            for (var d = start; full.Contains(d); d = d.AddDays(1)) length++;
            best = Math.Max(best, length);
        }
        return (streak, best);
    }

    /// <summary>Points for one finished chapter: 10 a level, 5 off for each hint, nothing for looking at the answer.</summary>
    public static int Points(LingoProgress r) => !r.Completed || r.GaveUp ? 0 : Math.Max(5, r.Level * 10 - r.Hints * 5);

    /// <summary>The best result for each chapter and day counts once, so playing a low level after a high one adds nothing.</summary>
    public static int PointsSince(IEnumerable<LingoProgress> rows, DateOnly from) =>
        rows.Where(r => r.Date >= from).GroupBy(r => (r.Date, r.Kind)).Sum(g => g.Max(Points));

    public static DateOnly WeekStart(DateOnly today) => today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
}

public sealed record LingoBadge(string Key, string Icon, string Title, string Description, bool Earned);

public static class LingoBadges
{
    public static IReadOnlyList<LingoBadge> For(IReadOnlyList<LingoProgress> rows, DateOnly today)
    {
        var done = rows.Where(r => r.Completed).ToList();
        var clean = done.Where(r => !r.GaveUp && r.Hints == 0).ToList();
        var (_, best) = LingoStats.Streaks(LingoStats.FullDays(rows), today);
        var languages = done.Select(r => r.Date).Distinct().Count();
        var expert = done.Where(r => r.Level > 5).ToList();

        return
        [
            new("first", "🌱", "Första kapitlet", "Klara ett kapitel.", done.Count > 0),
            new("day", "☀️", "Hel dag", "Klara alla tre kapitel samma dag.", best >= 1),
            new("streak3", "🔥", "3 dagar i rad", "Klara alla tre kapitel tre dagar i rad.", best >= 3),
            new("streak7", "🔥", "7 dagar i rad", "En hel vecka i rad.", best >= 7),
            new("streak30", "🌋", "30 dagar i rad", "En hel månad i rad.", best >= 30),
            new("clean", "💡", "Utan ledtråd", "Klara ett kapitel utan ledtråd.", clean.Count >= 1),
            new("clean10", "🧠", "Rena händer", "Klara tio kapitel utan ledtråd.", clean.Count >= 10),
            new("expert", "🎓", "Expert", "Klara ett kapitel på nivå 6 eller högre.", expert.Count > 0),
            new("master", "👑", "Mästare", "Klara nivå 8 utan ledtråd.", clean.Any(r => r.Level == 8)),
            new("levels", "🪜", "Alla nivåer", "Klara minst ett kapitel på varje nivå, 1 till 8.", Enumerable.Range(1, LingoGenerator.Levels).All(l => done.Any(r => r.Level == l))),
            new("allround", "🧭", "Allroundare", "Klara alla tre sorters kapitel på nivå 6 eller högre.", LingoStats.AllKinds.All(k => expert.Any(r => r.Kind == k))),
            new("languages10", "🗺️", "Tio folk", "Klara kapitel för tio olika språk.", languages >= 10),
            new("languages30", "🌍", "Trettio folk", "Klara kapitel för trettio olika språk.", languages >= 30),
        ];
    }
}

public sealed record LingoLeagueRow(UserSummary User, bool IsMe, int WeekPoints, int TotalPoints, int Streak, int TodayChapters, int Badges);

public sealed record LingoLeagueView(IReadOnlyList<LingoLeagueRow> Rows, DateOnly WeekStart);

/// <summary>A language the person has met, and the words it taught them.</summary>
public sealed record LingoDictionaryEntry(DateOnly Date, string Language, IReadOnlyList<LingoKind> Chapters, IReadOnlyList<LingoWord> Words);

/// <summary>One question in the repetition: a task from an earlier day that the person has solved before.</summary>
public sealed record LingoReviewItem(DateOnly Date, LingoKind Kind, int Level, int Index);

/// <summary>The league among friends, the dictionary, the badges, the repetition and the challenge. Built on what is already saved; nothing here makes up progress.</summary>
public sealed class LingoLeagueService(
    ILingoProgressRepository progress,
    IFriendshipRepository friendships,
    IUserRepository users,
    NotificationService notifications,
    TimeProvider clock)
{
    public const int ReviewSize = 5;
    private const int DictionaryMax = 60;

    public async Task<LingoLeagueView> LeagueAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = SwedenTime.Today(now);
        var week = LingoStats.WeekStart(today);
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Append(me).Distinct().ToList();
        var rows = await progress.ListForManyAsync(ids, ct);
        var people = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);

        var result = new List<LingoLeagueRow>();
        foreach (var id in ids)
        {
            if (!people.TryGetValue(id, out var user)) continue;
            var mine = rows.Where(r => r.UserId == id).ToList();
            var full = LingoStats.FullDays(mine);
            result.Add(new LingoLeagueRow(
                UserSummary.From(user, now), id == me,
                LingoStats.PointsSince(mine, week), LingoStats.PointsSince(mine, DateOnly.MinValue),
                LingoStats.Streaks(full, today).Streak,
                mine.Where(r => r.Date == today && r.Completed).Select(r => r.Kind).Distinct().Count(),
                LingoBadges.For(mine, today).Count(b => b.Earned)));
        }
        return new LingoLeagueView(result.OrderByDescending(r => r.WeekPoints).ThenByDescending(r => r.TotalPoints).ThenBy(r => r.User.DisplayName).ToList(), week);
    }

    public async Task<IReadOnlyList<LingoBadge>> BadgesAsync(UserId me, CancellationToken ct = default) =>
        LingoBadges.For(await progress.ListForAsync(me, ct), SwedenTime.Today(clock.GetUtcNow()));

    /// <summary>The languages the person has finished a chapter in, newest first, with the words each chapter taught.</summary>
    public async Task<IReadOnlyList<LingoDictionaryEntry>> DictionaryAsync(UserId me, CancellationToken ct = default)
    {
        var rows = (await progress.ListForAsync(me, ct)).Where(r => r.Completed).ToList();
        var entries = new List<LingoDictionaryEntry>();
        foreach (var day in rows.GroupBy(r => r.Date).OrderByDescending(g => g.Key).Take(DictionaryMax))
        {
            var words = new Dictionary<string, LingoWord>();
            string? name = null;
            foreach (var row in day.OrderBy(r => r.Kind))
            {
                var puzzle = LingoGenerator.For(row.Date, row.Level, row.Kind);
                name ??= puzzle.LanguageName;
                foreach (var w in puzzle.Words) words.TryAdd(w.Foreign + "|" + w.Swedish, w);
            }
            entries.Add(new LingoDictionaryEntry(day.Key, name ?? "", day.Select(r => r.Kind).Distinct().Order().ToList(), words.Values.ToList()));
        }
        return entries;
    }

    /// <summary>
    /// Five tasks the person solved on earlier days, the same five all day. Fewer than three solved before means there is nothing to repeat yet.
    /// </summary>
    public async Task<IReadOnlyList<LingoReviewItem>> ReviewAsync(UserId me, CancellationToken ct = default)
    {
        var today = SwedenTime.Today(clock.GetUtcNow());
        var pool = new List<LingoReviewItem>();
        foreach (var r in (await progress.ListForAsync(me, ct)).Where(r => r.Date < today))
            for (var i = 0; i < LingoProgress.Tasks; i++)
                if ((r.SolvedMask & (1 << i)) != 0) pool.Add(new LingoReviewItem(r.Date, r.Kind, r.Level, i));

        // One task per language and chapter, so the questions are not all from the same puzzle.
        var distinct = pool.GroupBy(p => (p.Date, p.Kind)).Select(g => g.ToList()).ToList();
        if (distinct.Count < 3) return [];

        var rng = new Random(me.Value.GetHashCode() ^ today.DayNumber * 7919);
        var picks = distinct.OrderBy(_ => rng.Next()).Take(ReviewSize).Select(g => g[rng.Next(g.Count)]).ToList();
        return picks;
    }

    /// <summary>Tells a friend about today's language, to see who solves it first.</summary>
    public async Task ChallengeAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        if (me == friend) throw new DomainException("Välj en vän.");
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is null) throw new DomainException("Du kan bara utmana dina vänner.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        var today = SwedenTime.Today(clock.GetUtcNow());
        var language = LingoGenerator.For(today, LingoGenerator.LevelFor(today.DayOfWeek)).LanguageName;
        await notifications.NotifyAsync(friend, NotificationKind.System, $"{self.DisplayName} utmanar dig", $"Dagens språk är {language}. Vem löser det först?", "/lingo", ct, TimeSpan.FromHours(6));
    }
}
