using BeerHere.Domain.Badges;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Fun;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pool;
using BeerHere.Domain.Stout;
using BeerHere.Domain.Users;
using BeerHere.Domain.Friendships;

namespace BeerHere.Application.Wrapped;

public sealed record WrappedBar(string Name, int Visits);

/// <summary>A person's year on BeerHere, worked out from what they did: where they went, with whom, what they found and how they played.</summary>
public sealed record WrappedView(
    int Year, bool HasData,
    int Nights, int Visits, int Bars, IReadOnlyList<WrappedBar> TopBars,
    string? BusiestMonth, int BusiestMonthNights, string? FavoriteWeekday, int? FavoriteHour, int LongestStreakWeeks,
    int MaxGroup, string? MaxGroupBar, int Friends, string? FirstBar, DateOnly? FirstDay, string? LastBar, DateOnly? LastDay,
    int SkinsFound, string? BestSkin, string? BestSkinGrade, int BestSkinValue, int TotalValue, int KnivesAndGloves,
    int ChessWins, int ChessLosses, int PoolWins, int PoolLosses, int SprayWins, int SprayLosses, double? BestSplit,
    string Persona, string PersonaEmoji, string PersonaText, string ShareText);

/// <summary>What the numbers are made of: plain facts that are fed in, so the sums can be tested without a database.</summary>
public sealed record WrappedStamp(string BarId, string BarName, DateOnly Day, DateTimeOffset At, int GroupSize);
public sealed record WrappedFind(string Name, string? Category, SkinGrade Grade, int Value);

public static class WrappedMath
{
    private static readonly string[] Months = ["januari", "februari", "mars", "april", "maj", "juni", "juli", "augusti", "september", "oktober", "november", "december"];
    private static readonly string[] Weekdays = ["söndag", "måndag", "tisdag", "onsdag", "torsdag", "fredag", "lördag"];

    /// <summary>The weekday as a mood: "fredagsmänniskan".</summary>
    private static string WeekdayPerson(string day) => day + "smänniskan";

    public static WrappedView Build(
        int year, IReadOnlyList<WrappedStamp> allStamps, IReadOnlyList<WrappedFind> finds, int friends,
        (int Wins, int Losses) chess, (int Wins, int Losses) pool, (int Wins, int Losses) spray, double? bestSplit)
    {
        var stamps = allStamps.Where(s => s.Day.Year == year).OrderBy(s => s.At).ToList();
        var nights = stamps.Select(s => s.Day).Distinct().Count();
        var bars = stamps.Select(s => s.BarId).Distinct().Count();

        var top = stamps.GroupBy(s => s.BarId).Select(g => new WrappedBar(g.OrderByDescending(s => s.At).First().BarName, g.Count()))
            .OrderByDescending(b => b.Visits).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Take(3).ToList();

        var month = stamps.Select(s => s.Day).Distinct().GroupBy(d => d.Month).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
        var weekday = stamps.Select(s => s.Day).Distinct().GroupBy(d => (int)d.DayOfWeek).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
        var hour = stamps.GroupBy(s => SwedenTime.Hour(s.At)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (int?)g.Key).FirstOrDefault();

        var group = stamps.OrderByDescending(s => s.GroupSize).ThenBy(s => s.At).FirstOrDefault();
        var skins = finds.OrderByDescending(f => f.Value).ToList();
        var best = skins.FirstOrDefault();
        var knivesAndGloves = finds.Count(f => f.Category is "Knives" or "Gloves");
        var streak = LongestWeekStreak(stamps.Select(s => s.Day));

        var persona = PickPersona(nights, bars, top.FirstOrDefault()?.Visits ?? 0, stamps.Count, group?.GroupSize ?? 1, friends, finds.Count, knivesAndGloves,
            chess.Wins + pool.Wins + spray.Wins, streak);

        var view = new WrappedView(
            year, nights > 0 || finds.Count > 0 || chess.Wins + chess.Losses + pool.Wins + pool.Losses + spray.Wins + spray.Losses > 0,
            nights, stamps.Count, bars, top,
            month is null ? null : Months[month.Key - 1], month?.Count() ?? 0, weekday is null ? null : Weekdays[weekday.Key], hour, streak,
            group?.GroupSize ?? 0, group?.BarName, friends, stamps.FirstOrDefault()?.BarName, stamps.FirstOrDefault()?.Day, stamps.LastOrDefault()?.BarName, stamps.LastOrDefault()?.Day,
            finds.Count, best?.Name, best is null ? null : SkinGrades.Name(best.Grade), best?.Value ?? 0, finds.Sum(f => f.Value), knivesAndGloves,
            chess.Wins, chess.Losses, pool.Wins, pool.Losses, spray.Wins, spray.Losses, bestSplit,
            persona.Title, persona.Emoji, persona.Text, "");
        return view with { ShareText = ShareText(view) };
    }

    /// <summary>The most weeks in a row with at least one night out. Weeks start on Monday.</summary>
    public static int LongestWeekStreak(IEnumerable<DateOnly> days)
    {
        static int Week(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)).DayNumber / 7;   // a running number for the week: the day number of its Monday, in sevens (day 0 was a Monday)
        var weeks = days.Select(Week).Distinct().Order().ToList();
        int best = 0, run = 0, previous = int.MinValue;
        foreach (var w in weeks) { run = w == previous + 1 ? run + 1 : 1; best = Math.Max(best, run); previous = w; }
        return best;
    }

    private sealed record Persona(string Title, string Emoji, string Text, double Score);

    /// <summary>Each kind of person gets a score from the facts, and the highest wins. A quiet year is "newcomer".</summary>
    private static Persona PickPersona(int nights, int bars, int topVisits, int visits, int group, int friends, int finds, int rare, int wins, int streak)
    {
        var candidates = new List<Persona>
        {
            new("Stamgästen", "🍻", "Du hittar ditt ställe och håller dig till det. Personalen vet redan vad du ska ha.", visits >= 4 ? 40.0 * topVisits / Math.Max(1, visits) + topVisits : 0),
            new("Upptäckaren", "🧭", "Du kan inte låta bli det nya. Varje kväll är en ny adress på kartan.", bars >= 5 ? 30.0 * bars / Math.Max(1, nights) + bars : 0),
            new("Sällskapsmänniskan", "🎉", "Kvällen blir bra när fler är med, och du ser till att det blir fler.", Math.Max(group - 2, 0) * 8 + friends * 1.5),
            new("Samlaren", "💎", "Förrådet fylls, och du vet precis vad som ligger i det.", finds * 1.2 + rare * 6),
            new("Spelaren", "🎯", "Biljard, schack, duell. Du vill hellre vinna än bara vara där.", wins * 3.0),
            new("Nattugglan", "🦉", "Du var ute när andra gick hem, och det märks på siffrorna.", nights >= 20 ? nights * 1.4 : 0),
            new("Ihärdigheten", "🔥", "Vecka efter vecka. Du är den som faktiskt kommer.", streak >= 3 ? streak * 9.0 : 0),
        };
        var winner = candidates.MaxBy(c => c.Score)!;
        return winner.Score >= 8 ? winner : new Persona("Nykomlingen", "🌱", "Året har knappt börjat för dig. Nästa år blir det mer att berätta.", 0);
    }

    public static string ShareText(WrappedView v)
    {
        var lines = new List<string> { $"Mitt BeerHere-år {v.Year} {v.PersonaEmoji} {v.Persona}" };
        if (v.Nights > 0) lines.Add($"🍺 {v.Nights} kvällar ute på {v.Bars} barer" + (v.TopBars.Count > 0 ? $", mest på {v.TopBars[0].Name}" : ""));
        if (v.SkinsFound > 0) lines.Add($"💎 {v.SkinsFound} skins" + (v.BestSkin is null ? "" : $", bäst: {v.BestSkin}"));
        var wins = v.ChessWins + v.PoolWins + v.SprayWins;
        if (wins > 0) lines.Add($"🎯 {wins} vunna matcher");
        if (v.LongestStreakWeeks >= 2) lines.Add($"🔥 {v.LongestStreakWeeks} veckor i rad");
        return string.Join('\n', lines);
    }

    public static string WeekdayLabel(string? day) => day is null ? "" : WeekdayPerson(day);
}

/// <summary>Gathers a person's facts for the year from what the app already keeps, and works out the summary.</summary>
public sealed class WrappedService(
    IBarStampRepository stamps,
    IInventoryRepository items,
    IChessRepository chess,
    IPoolRepository pool,
    ISprayDuelRepository sprays,
    IStoutRepository stout,
    IFriendshipRepository friendships,
    TimeProvider clock)
{
    /// <summary>The year to show: this year, except in January, when the one that just ended is the one people want.</summary>
    public int DefaultYear()
    {
        var now = clock.GetUtcNow();
        return now.Month == 1 ? now.Year - 1 : now.Year;
    }

    public async Task<WrappedView> GetAsync(UserId me, int? year = null, CancellationToken ct = default)
    {
        var y = year ?? DefaultYear();
        var now = clock.GetUtcNow();
        if (y < 2020 || y > now.Year) y = DefaultYear();

        var stampRows = (await stamps.ListForUserAsync(me, ct)).Select(s => new WrappedStamp(s.BarId, s.BarName, s.Day, s.StampedAt, s.GroupSize)).ToList();
        var finds = (await items.ListForUserAsync(me, ct)).Where(i => i.IsSkin && i.FoundAt.Year == y)
            .Select(i => new WrappedFind(i.Name, i.SkinCategory, i.SkinGradeValue, i.Value)).ToList();
        var friends = (await friendships.ListFriendIdsAsync(me, ct)).Count;

        var chessGames = (await chess.ListForUserAsync(me, 1000, ct)).Where(g => g.Status == ChessGameStatus.Finished && g.UpdatedAt.Year == y).ToList();
        var chessWins = chessGames.Count(g => g.Result == ChessResult.WhiteWins && g.WhiteId == me || g.Result == ChessResult.BlackWins && g.BlackId == me);
        var chessLosses = chessGames.Count(g => g.Result == ChessResult.WhiteWins && g.BlackId == me || g.Result == ChessResult.BlackWins && g.WhiteId == me);

        var poolGames = (await pool.ListForUserAsync(me, 1000, ct)).Where(g => g.Status == PoolStatus.Finished && g.UpdatedAt.Year == y && g.WinnerId is not null).ToList();
        var sprayDuels = (await sprays.ListForUserAsync(me, 200, ct)).Where(d => d.Status == SprayDuelStatus.Finished && d.CreatedAt.Year == y && !d.Draw).ToList();
        var splits = (await stout.RecentAsync(me, 500, ct)).Where(s => s.CreatedAt.Year == y).ToList();

        return WrappedMath.Build(y, stampRows, finds, friends, (chessWins, chessLosses),
            (poolGames.Count(g => g.WinnerId == me), poolGames.Count(g => g.WinnerId != me)),
            (sprayDuels.Count(d => d.WinnerId == me), sprayDuels.Count(d => d.WinnerId != me)),
            splits.Count == 0 ? null : splits.Max(s => s.Score));
    }
}
