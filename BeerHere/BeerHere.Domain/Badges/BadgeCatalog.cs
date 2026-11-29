namespace BeerHere.Domain.Badges;

/// <summary>What a user has done so far. Badges and level are calculated from this, never stored.</summary>
public sealed record CollectorStats(int Stamps, int DistinctBars, int MostVisitsOneBar, int InvitedFriends, bool IsSuperAdmin)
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
        new("first", "🍺", "Första stämpeln", "Samla din första barstämpel.", s.Stamps, 1),
        new("explorer", "🗺️", "Utforskaren", "Samla stämplar från 5 olika barer.", s.DistinctBars, 5),
        new("walker", "🧭", "Stadsvandraren", "Samla stämplar från 15 olika barer.", s.DistinctBars, 15),
        new("regular", "🏙️", "Stamgäst", "Besök samma bar 5 gånger.", s.MostVisitsOneBar, 5),
        new("host", "💌", "Värden", "Bjud in 3 vänner.", s.InvitedFriends, 3),
        new("owner", "👑", "Superadmin", "Appens ägare.", s.IsSuperAdmin ? 1 : 0, 1),
    ];

    public static CollectorStats StatsFrom(IEnumerable<BarStamp> stamps, int invited, bool isSuperAdmin)
    {
        var list = stamps.ToList();
        var perBar = list.GroupBy(x => x.BarId).Select(g => g.Count()).ToList();
        return new CollectorStats(list.Count, perBar.Count, perBar.Count == 0 ? 0 : perBar.Max(), invited, isSuperAdmin);
    }
}
