using BeerHere.Domain.Users;

namespace BeerHere.Domain.Badges;

/// <summary>Everyday use of the app, counted from what is already saved (nothing extra is stored).</summary>
public sealed record ActivityCounts(int PingsCreated = 0, int MessagesSent = 0, int ReactionsGiven = 0, int Arrivals = 0, int Friends = 0)
{
    public static readonly ActivityCounts None = new();
}

public interface IActivityRepository
{
    /// <summary>The activity of each of the given users.</summary>
    Task<IReadOnlyDictionary<UserId, ActivityCounts>> CountsAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
}

/// <summary>What a user has done so far. The rating and rank are calculated from this, never stored.</summary>
public sealed record CollectorStats(int Stamps, int DistinctBars, int InvitedFriends, ActivityCounts? Activity = null)
{
    private ActivityCounts A => Activity ?? ActivityCounts.None;

    /// <summary>
    /// Being active earns points, and exploring earns more: a new bar is worth more than a repeat visit.
    /// Everyday things (pings, messages, reactions, "on my way", friends) count up to a cap, so nobody can farm elo by spamming.
    /// </summary>
    public int Points =>
        Stamps * 10 + DistinctBars * 15 + InvitedFriends * 15
        + Math.Min(A.PingsCreated, 50) * 5
        + Math.Min(A.MessagesSent, 100)
        + Math.Min(A.ReactionsGiven, 50)
        + Math.Min(A.Arrivals, 30) * 3
        + Math.Min(A.Friends, 40) * 5;

    /// <summary>A chess-style rating: everyone starts at <see cref="Ranking.StartRating"/> and climbs with every point.</summary>
    public int Rating => Ranking.StartRating + Points * Ranking.RatingPerPoint;
}

/// <summary>A rank named after a chess piece, reached at a given rating.</summary>
public sealed record Rank(int Number, string Emoji, string Name, int MinRating);

public static class Ranking
{
    public const int StartRating = 800;
    public const int RatingPerPoint = 2;

    public static readonly IReadOnlyList<Rank> Ranks =
    [
        new(1, "♟️", "Bonde", StartRating),
        new(2, "♞", "Springare", 1000),
        new(3, "♝", "Löpare", 1200),
        new(4, "♜", "Torn", 1500),
        new(5, "♛", "Dam", 1800),
        new(6, "♚", "Kung", 2100),
        new(7, "🏆", "Stormästare", 2400),
    ];

    public static Rank RankFor(int rating) => Ranks.Last(r => rating >= r.MinRating);

    /// <summary>The next rank, or null at the top.</summary>
    public static Rank? NextRank(int rating) => Ranks.FirstOrDefault(r => r.MinRating > rating);

    public static CollectorStats StatsFrom(IEnumerable<BarStamp> stamps, int invited, ActivityCounts? activity = null)
    {
        var list = stamps.ToList();
        return new CollectorStats(list.Count, list.Select(s => s.BarId).Distinct().Count(), invited, activity);
    }
}
