using BeerHere.Application.Wrapped;
using BeerHere.Domain.Items;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class WrappedTests
{
    private static WrappedStamp Night(string bar, string name, DateOnly day, int hour = 21, int group = 2) =>
        new(bar, name, day, new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(1)), group);

    private static WrappedView Build(IReadOnlyList<WrappedStamp> stamps, IReadOnlyList<WrappedFind>? finds = null, int friends = 3, int chessWins = 0, int poolWins = 0, int sprayWins = 0) =>
        WrappedMath.Build(2026, stamps, finds ?? [], friends, (chessWins, 0), (poolWins, 0), (sprayWins, 0), null);

    [Fact]
    public void Nights_bars_and_the_top_bars_are_counted_for_the_year_only()
    {
        var stamps = new List<WrappedStamp>
        {
            Night("a", "Pub A", new DateOnly(2026, 3, 6)), Night("a", "Pub A", new DateOnly(2026, 3, 13)), Night("a", "Pub A", new DateOnly(2026, 4, 3)),
            Night("b", "Bar B", new DateOnly(2026, 3, 20)), Night("b", "Bar B", new DateOnly(2026, 5, 1)), Night("c", "Krog C", new DateOnly(2026, 6, 5)),
            Night("z", "Förra året", new DateOnly(2025, 12, 31)),
        };
        var v = Build(stamps);
        Assert.Equal((6, 6, 3), (v.Nights, v.Visits, v.Bars));
        Assert.Equal(["Pub A", "Bar B", "Krog C"], v.TopBars.Select(b => b.Name));
        Assert.Equal(3, v.TopBars[0].Visits);
        Assert.Equal("Pub A", v.FirstBar);
        Assert.Equal("Krog C", v.LastBar);
        Assert.Equal("mars", v.BusiestMonth);
        Assert.Equal(3, v.BusiestMonthNights);
        Assert.Equal("fredag", v.FavoriteWeekday);   // five of the six nights were Fridays
        Assert.Equal(21, v.FavoriteHour);
    }

    [Fact]
    public void The_streak_counts_weeks_in_a_row_with_a_night_out_and_the_weeks_run_from_Monday()
    {
        // a Sunday and the Monday after are two different weeks; two nights in one week are one
        var days = new[] { new DateOnly(2026, 1, 4), new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 26) };
        Assert.Equal(3, WrappedMath.LongestWeekStreak(days));   // the weeks of 29 Dec, 5 Jan and 12 Jan; then a gap
        Assert.Equal(0, WrappedMath.LongestWeekStreak([]));
        Assert.Equal(1, WrappedMath.LongestWeekStreak([new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 11)]));   // Monday to Sunday is one week
    }

    [Fact]
    public void The_biggest_company_and_the_skins_of_the_year_are_found()
    {
        var stamps = new List<WrappedStamp> { Night("a", "Pub A", new DateOnly(2026, 2, 6), group: 2), Night("b", "Bar B", new DateOnly(2026, 2, 13), group: 6) };
        var finds = new List<WrappedFind>
        {
            new("AK-47 | Redline", "Rifles", SkinGrade.Classified, 300), new("★ Karambit | Fade", "Knives", SkinGrade.RareSpecial, 5000), new("P250 | Sand Dune", "Pistols", SkinGrade.Consumer, 5),
        };
        var v = Build(stamps, finds);
        Assert.Equal((6, "Bar B"), (v.MaxGroup, v.MaxGroupBar));
        Assert.Equal(3, v.SkinsFound);
        Assert.Equal("★ Karambit | Fade", v.BestSkin);
        Assert.Equal(5305, v.TotalValue);
        Assert.Equal(1, v.KnivesAndGloves);
    }

    [Fact]
    public void The_kind_of_person_follows_the_facts()
    {
        var regular = Enumerable.Range(0, 12).Select(i => Night("home", "Stamkrogen", new DateOnly(2026, 1, 2).AddDays(i * 14), group: 2)).ToList();
        Assert.Equal("Stamgästen", Build(regular, friends: 1).Persona);

        var explorer = Enumerable.Range(0, 10).Select(i => Night("bar" + i, "Bar " + i, new DateOnly(2026, 2, 1).AddDays(i * 9), group: 2)).ToList();
        Assert.Equal("Upptäckaren", Build(explorer, friends: 1).Persona);

        Assert.Equal("Sällskapsmänniskan", Build([Night("a", "A", new DateOnly(2026, 5, 1), group: 8)], friends: 12).Persona);
        Assert.Equal("Spelaren", Build([], chessWins: 6, poolWins: 5, sprayWins: 4, friends: 0).Persona);
        Assert.Equal("Nykomlingen", Build([], friends: 0).Persona);
    }

    [Fact]
    public void A_person_with_nothing_has_no_data_and_the_share_text_tells_the_story()
    {
        Assert.False(Build([], friends: 0).HasData);

        var v = Build([Night("a", "Pub A", new DateOnly(2026, 3, 6))], [new WrappedFind("AK-47 | Redline", "Rifles", SkinGrade.Classified, 300)], poolWins: 2);
        Assert.True(v.HasData);
        Assert.Contains("1 kvällar", v.ShareText.Replace("kväll ", "kvällar "));
        Assert.Contains("Pub A", v.ShareText);
        Assert.Contains("AK-47 | Redline", v.ShareText);
        Assert.Contains("2 vunna matcher", v.ShareText);
    }
}
