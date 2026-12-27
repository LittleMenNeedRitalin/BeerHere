using BeerHere.Domain.Badges;
using Xunit;

namespace BeerHere.Domain.Tests;

public class StreakTests
{
    private static readonly DateOnly Friday = new(2026, 11, 27);

    [Fact]
    public void Weeks_run_from_monday_to_sunday()
    {
        Assert.Equal(new DateOnly(2026, 11, 23), Streaks.WeekStart(Friday));
        Assert.Equal(new DateOnly(2026, 11, 23), Streaks.WeekStart(new DateOnly(2026, 11, 29)));   // Sunday
        Assert.Equal(new DateOnly(2026, 11, 30), Streaks.WeekStart(new DateOnly(2026, 11, 30)));   // next Monday
    }

    [Fact]
    public void No_stamps_is_no_streak()
    {
        Assert.Equal(StreakInfo.None, Streaks.From([], Friday));
        Assert.False(StreakInfo.None.AtRisk);
    }

    [Fact]
    public void Weeks_in_a_row_count_and_two_stamps_in_one_week_count_once()
    {
        var days = new[] { Friday, Friday.AddDays(-1), Friday.AddDays(-7), Friday.AddDays(-14) };
        var s = Streaks.From(days, Friday);
        Assert.Equal(3, s.Current);
        Assert.True(s.ThisWeekDone);
        Assert.False(s.AtRisk);
    }

    [Fact]
    public void A_streak_lives_on_until_the_week_ends_but_is_at_risk()
    {
        var s = Streaks.From([Friday.AddDays(-7), Friday.AddDays(-14)], Friday);
        Assert.Equal(2, s.Current);
        Assert.False(s.ThisWeekDone);
        Assert.True(s.AtRisk);
        Assert.Equal(0, s.BonusNext);   // week three is no milestone
    }

    [Fact]
    public void A_missed_week_ends_the_streak_but_the_longest_is_kept()
    {
        var s = Streaks.From([Friday.AddDays(-28), Friday.AddDays(-21), Friday.AddDays(-14)], Friday);   // last seen two weeks ago
        Assert.Equal(0, s.Current);
        Assert.Equal(3, s.Longest);
        Assert.False(s.AtRisk);
    }

    [Fact]
    public void Bonuses_come_at_two_four_eight_and_every_fourth_week_after()
    {
        Assert.Equal([0, 0, 20, 0, 50, 0, 0, 0, 100, 0, 0, 0, 100], Enumerable.Range(0, 13).Select(Streaks.Bonus));
        Assert.Equal(2, Streaks.NextMilestone(0));
        Assert.Equal(4, Streaks.NextMilestone(2));
        Assert.Equal(8, Streaks.NextMilestone(7));
        Assert.Equal(12, Streaks.NextMilestone(8));
    }
}
