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

public sealed record LingoEloChange(DateOnly Date, LingoKind Kind, int Level, int Delta, int After, bool GaveUp);

public sealed record LingoEloResult(int Rating, int Peak, int Games, IReadOnlyList<LingoEloChange> History)
{
    public string Title => LingoElo.TitleFor(Rating);
}

/// <summary>
/// An Elo rating for the puzzles. Every finished chapter (solved, or given up on) is a game against that level: level 1 is rated 825 and level 8 is rated 1700.
/// Solving without hints scores 1, each hint takes 0.15 off, and looking at the answer scores 0. Everyone starts at 1000.
/// </summary>
public static class LingoElo
{
    public const int Start = 1000;
    public const int K = 24;
    public const int Floor = 100;

    public static int PuzzleRating(int level) => 700 + 125 * level;

    public static double Score(LingoProgress r) => r.GaveUp ? 0 : Math.Max(0.5, 1 - 0.15 * r.Hints);

    public static LingoEloResult Compute(IEnumerable<LingoProgress> rows)
    {
        var rating = Start;
        var peak = Start;
        var history = new List<LingoEloChange>();
        foreach (var r in rows.Where(r => r.Completed || r.GaveUp).OrderBy(r => r.CompletedAt ?? r.UpdatedAt).ThenBy(r => r.Id))
        {
            var expected = 1 / (1 + Math.Pow(10, (PuzzleRating(r.Level) - rating) / 400.0));
            var delta = (int)Math.Round(K * (Score(r) - expected));
            rating = Math.Max(Floor, rating + delta);
            peak = Math.Max(peak, rating);
            history.Add(new LingoEloChange(r.Date, r.Kind, r.Level, delta, rating, r.GaveUp));
        }
        return new LingoEloResult(rating, peak, history.Count, history);
    }

    public static string TitleFor(int rating) => rating switch
    {
        < 900 => "Nybörjare",
        < 1100 => "Lärling",
        < 1300 => "Kunnig",
        < 1500 => "Skicklig",
        < 1700 => "Expert",
        _ => "Mästare",
    };
}

public sealed record LingoEloRow(UserSummary User, bool IsMe, int Rating, int Games);

public sealed record LingoEloView(LingoEloResult Me, IReadOnlyList<LingoEloChange> Recent, IReadOnlyList<string> RecentLanguages, IReadOnlyList<LingoEloRow> Friends);

public sealed record LingoLeagueRow(UserSummary User, bool IsMe, int WeekPoints, int TotalPoints, int Streak, int TodayChapters, int Elo);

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

    private const string Closed = "Topplistan öppnas när du har spelat Lingo, eller när en vän som spelar har bjudit in dig.";

    /// <summary>
    /// The league is only for people who take part: those who have played Lingo themselves, and the friends of someone who plays (so a challenge always reaches them).
    /// Everybody else neither sees the list nor gets to it.
    /// </summary>
    public async Task<bool> CanSeeLeagueAsync(UserId me, CancellationToken ct = default)
    {
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Append(me).Distinct().ToList();
        return (await progress.ListForManyAsync(ids, ct)).Count > 0;
    }

    public async Task<LingoLeagueView> LeagueAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = LingoGenerator.Today(now);
        var week = LingoStats.WeekStart(today);
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Append(me).Distinct().ToList();
        var rows = await progress.ListForManyAsync(ids, ct);
        if (rows.Count == 0) throw new DomainException(Closed);
        ids = ids.Where(id => id == me || rows.Any(r => r.UserId == id)).ToList();   // friends who never play are not on the list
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
                LingoElo.Compute(mine).Rating));
        }
        return new LingoLeagueView(result.OrderByDescending(r => r.WeekPoints).ThenByDescending(r => r.TotalPoints).ThenBy(r => r.User.DisplayName).ToList(), week);
    }

    /// <summary>The person's rating, the latest changes, and the friends ranked by rating.</summary>
    public async Task<LingoEloView> EloAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Append(me).Distinct().ToList();
        var rows = await progress.ListForManyAsync(ids, ct);
        ids = ids.Where(id => id == me || rows.Any(r => r.UserId == id)).ToList();
        var people = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);

        var friends = new List<LingoEloRow>();
        LingoEloResult mine = LingoElo.Compute([]);
        foreach (var id in ids)
        {
            if (!people.TryGetValue(id, out var user)) continue;
            var result = LingoElo.Compute(rows.Where(r => r.UserId == id));
            if (id == me) mine = result;
            friends.Add(new LingoEloRow(UserSummary.From(user, now), id == me, result.Rating, result.Games));
        }

        var recent = mine.History.TakeLast(10).Reverse().ToList();
        var names = recent.Select(c => LingoGenerator.For(c.Date, c.Level, c.Kind).LanguageName).ToList();
        return new LingoEloView(mine, recent, names, friends.OrderByDescending(f => f.Rating).ThenBy(f => f.User.DisplayName).ToList());
    }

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
        var today = LingoGenerator.Today(clock.GetUtcNow());
        var pool = new List<LingoReviewItem>();
        foreach (var r in (await progress.ListForAsync(me, ct)).Where(r => r.Date < today))
            for (var i = 0; i < LingoProgress.MaxTasks; i++)
                if ((r.SolvedMask & (1 << i)) != 0) pool.Add(new LingoReviewItem(r.Date, r.Kind, r.Level, i));

        // One task per language and chapter, so the questions are not all from the same puzzle.
        var distinct = pool.GroupBy(p => (p.Date, p.Kind)).Select(g => g.ToList()).ToList();
        if (distinct.Count < 3) return [];

        var rng = new Random(me.Value.GetHashCode() ^ today.DayNumber * 7919);
        // Only tasks that are answered by typing a line fit here: matching, gaps and dictionaries need their own view.
        var picks = new List<LingoReviewItem>();
        foreach (var g in distinct.OrderBy(_ => rng.Next()))
        {
            if (picks.Count == ReviewSize) break;
            var typed = g.Where(p => { var tasks = LingoGenerator.For(p.Date, p.Level, p.Kind).Tasks; return p.Index < tasks.Count && tasks[p.Index].Kind == LingoTaskKind.Translate; }).ToList();
            if (typed.Count > 0) picks.Add(typed[rng.Next(typed.Count)]);
        }
        return picks;
    }

    /// <summary>Tells a friend about today's language, to see who solves it first.</summary>
    public async Task ChallengeAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        if (me == friend) throw new DomainException("Välj en vän.");
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is null) throw new DomainException("Du kan bara utmana dina vänner.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        var today = LingoGenerator.Today(clock.GetUtcNow());
        var language = LingoGenerator.For(today, LingoGenerator.LevelFor(today.DayOfWeek)).LanguageName;
        await notifications.NotifyAsync(friend, NotificationKind.System, $"{self.DisplayName} utmanar dig", $"Dagens språk är {language}. Vem löser det först?", "/lingo", ct, TimeSpan.FromHours(6));
    }
}
