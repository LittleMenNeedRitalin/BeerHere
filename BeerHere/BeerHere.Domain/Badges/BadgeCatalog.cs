namespace BeerHere.Domain.Badges;

/// <summary>What a user has done so far. Badges and level are calculated from this, never stored.</summary>
public sealed record CollectorStats(
    int Stamps, int DistinctBars, int MostVisitsOneBar, int InvitedFriends, int NightStamps = 0, int WeekendStamps = 0)
{
    public int Points => Stamps * 10 + DistinctBars * 5 + InvitedFriends * 15;
}

public sealed record Badge(string Key, string Emoji, string Name, string Description, int Progress, int Target)
{
    public bool Earned => Progress >= Target;
}

public sealed record Level(int Number, string Name, int MinPoints);

public static class BadgeCatalog
{
    public static readonly IReadOnlyList<Level> Levels =
    [
        new(1, "Nykter", 0),
        new(2, "Törstig", 30),
        new(3, "Stammis", 100),
        new(4, "Veteran", 250),
        new(5, "Legend", 500),
    ];

    public static Level LevelFor(int points) => Levels.Last(l => points >= l.MinPoints);

    /// <summary>The next level, or null at the top.</summary>
    public static Level? NextLevel(int points) => Levels.FirstOrDefault(l => l.MinPoints > points);

    public static IReadOnlyList<Badge> Evaluate(CollectorStats s) =>
    [
        new("first", "🍺", "First Sip", "Checka in på din första bar.", s.Stamps, 1),
        new("skal", "🍻", "Cheers Champion", "Checka in 10 gånger.", s.Stamps, 10),
        new("legend", "🏆", "Bar Legend", "Checka in 50 gånger. Du borde ha eget stolsben.", s.Stamps, 50),
        new("explorer", "🧭", "Pub Crawler", "Checka in på 5 olika barer.", s.DistinctBars, 5),
        new("cartographer", "🗺️", "Map Master", "Checka in på 15 olika barer.", s.DistinctBars, 15),
        new("conqueror", "🌆", "Bar Baron", "Checka in på 30 olika barer. Hela staden är din.", s.DistinctBars, 30),
        new("regular", "🪑", "The Norm", "Checka in på samma bar 5 gånger. Bartendern vet redan vad du vill ha.", s.MostVisitsOneBar, 5),
        new("furniture", "🛋️", "Part of the Furniture", "Checka in på samma bar 15 gånger. Du är en del av inredningen.", s.MostVisitsOneBar, 15),
        new("owl", "🦉", "Night Owl", "Checka in 3 gånger efter klockan 22.", s.NightStamps, 3),
        new("weekend", "🎉", "Weekend Warrior", "Checka in 5 gånger en fredag eller lördag.", s.WeekendStamps, 5),
        new("host", "🎊", "Party Starter", "Bjud in 3 vänner.", s.InvitedFriends, 3),
        new("ambassador", "📣", "Brew Ambassador", "Bjud in 10 vänner. BeerHere har aldrig haft en bättre försäljare.", s.InvitedFriends, 10),
    ];

    private static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm"); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    public static CollectorStats StatsFrom(IEnumerable<BarStamp> stamps, int invited)
    {
        var list = stamps.ToList();
        var perBar = list.GroupBy(x => x.BarId).Select(g => g.Count()).ToList();

        // "Night" and "weekend" are about when people checked in, in Swedish time.
        var local = list.Select(s => TimeZoneInfo.ConvertTime(s.StampedAt, Zone)).ToList();
        var night = local.Count(t => t.Hour >= 22 || t.Hour < 5);
        var weekend = local.Count(t => t.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday);

        return new CollectorStats(list.Count, perBar.Count, perBar.Count == 0 ? 0 : perBar.Max(), invited, night, weekend);
    }
}
