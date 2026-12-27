namespace BeerHere.Domain.Badges;

/// <summary>
/// A person's streak: how many weeks in a row (Monday to Sunday) they have been out and checked in at least once.
/// It is worked out from the stamps, so nothing about it is stored.
/// </summary>
public sealed record StreakInfo(int Current, int Longest, bool ThisWeekDone)
{
    public static readonly StreakInfo None = new(0, 0, false);

    /// <summary>A streak that is still alive but has no check-in this week: it ends when the week does.</summary>
    public bool AtRisk => Current > 0 && !ThisWeekDone;

    /// <summary>The next number of weeks that gives a bonus.</summary>
    public int NextMilestone => Streaks.NextMilestone(Current);

    /// <summary>The coins the next check-in is worth, if it extends the streak to a milestone (0 if not).</summary>
    public int BonusNext => ThisWeekDone ? 0 : Streaks.Bonus(Current + 1);
}

public static class Streaks
{
    /// <summary>Monday of the week the date is in.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static StreakInfo From(IEnumerable<DateOnly> days, DateOnly today)
    {
        var weeks = days.Select(WeekStart).ToHashSet();
        if (weeks.Count == 0) return StreakInfo.None;

        var thisWeek = WeekStart(today);
        var done = weeks.Contains(thisWeek);

        var cursor = done ? thisWeek : thisWeek.AddDays(-7);
        var current = 0;
        while (weeks.Contains(cursor)) { current++; cursor = cursor.AddDays(-7); }

        int longest = 0, run = 0;
        DateOnly? previous = null;
        foreach (var week in weeks.OrderBy(w => w))
        {
            run = previous is { } p && week == p.AddDays(7) ? run + 1 : 1;
            longest = Math.Max(longest, run);
            previous = week;
        }
        return new StreakInfo(current, Math.Max(longest, current), done);
    }

    /// <summary>Coins for reaching this many weeks in a row: 2 weeks 20, 4 weeks 50, 8 weeks 100, then 100 every fourth week. Nothing otherwise.</summary>
    public static int Bonus(int weeks) => weeks switch
    {
        2 => 20,
        4 => 50,
        8 => 100,
        > 8 when weeks % 4 == 0 => 100,
        _ => 0,
    };

    public static int NextMilestone(int weeks)
    {
        var next = weeks + 1;
        while (Bonus(next) == 0) next++;
        return next;
    }
}
