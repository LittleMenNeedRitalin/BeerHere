using BeerHere.Domain.Users;

namespace BeerHere.Domain.Badges;

/// <summary>Everyday use of the app, counted from what is already saved (nothing extra is stored).</summary>
public sealed record ActivityCounts(
    int PingsCreated = 0, int MessagesSent = 0, int ReactionsGiven = 0, int Arrivals = 0, int Friends = 0,
    int ChessGames = 0, int ChessWins = 0,
    DateTimeOffset? LastActiveAt = null)
{
    public static readonly ActivityCounts None = new();
}

public interface IActivityRepository
{
    /// <summary>The activity of each of the given users.</summary>
    Task<IReadOnlyDictionary<UserId, ActivityCounts>> CountsAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
}

/// <summary>One line in "where does my elo come from".</summary>
public sealed record EloPart(string Emoji, string Label, int Count, int Elo, bool Capped = false);

/// <summary>What a user has done so far. The rating and rank are calculated from this, never stored.</summary>
public sealed record CollectorStats(
    int Stamps, int DistinctBars, int InvitedFriends, ActivityCounts? Activity = null, DateTimeOffset? LastStampAt = null, int GroupExtras = 0)
{
    private ActivityCounts A => Activity ?? ActivityCounts.None;

    /// <summary>Everyday things count up to a cap, so nobody can farm elo by spamming.</summary>
    /// <summary>Each friend along on a ping, beyond the first two, adds this many points to that check-in, for up to <see cref="MaxGroupExtras"/> friends.</summary>
    public const int GroupPoints = 3, MaxGroupExtras = 6;

    public const int PingCap = 50, MessageCap = 100, ReactionCap = 50, ArrivalCap = 30, FriendCap = 40, ChessGameCap = 50, ChessWinCap = 50;

    /// <summary>
    /// Being active earns points, and exploring earns more: a new bar is worth more than a repeat visit.
    /// </summary>
    public int Points =>
        Stamps * 10 + DistinctBars * 15 + InvitedFriends * 15 + GroupExtras * GroupPoints
        + Math.Min(A.PingsCreated, PingCap) * 5
        + Math.Min(A.MessagesSent, MessageCap)
        + Math.Min(A.ReactionsGiven, ReactionCap)
        + Math.Min(A.Arrivals, ArrivalCap) * 3
        + Math.Min(A.Friends, FriendCap) * 5
        + Math.Min(A.ChessGames, ChessGameCap) * 3
        + Math.Min(A.ChessWins, ChessWinCap) * 5;

    /// <summary>The elo earned so far, before any loss for being away.</summary>
    public int EarnedElo => Points * Ranking.RatingPerPoint;

    /// <summary>The last time the user did anything we can see (a stamp, a ping, a message, a reaction...).</summary>
    public DateTimeOffset? LastActiveAt =>
        LastStampAt is null ? A.LastActiveAt : A.LastActiveAt is null ? LastStampAt : (LastStampAt > A.LastActiveAt ? LastStampAt : A.LastActiveAt);

    /// <summary>
    /// Elo is lost for being away: after <see cref="Ranking.DecayGraceDays"/> days without activity you lose
    /// <see cref="Ranking.DecayPerWeek"/> elo per week, but never more than half of what you have earned.
    /// </summary>
    public int DecayAt(DateTimeOffset now)
    {
        if (LastActiveAt is not { } last) return 0;
        var idleDays = (now - last).TotalDays - Ranking.DecayGraceDays;
        if (idleDays <= 0) return 0;
        var lost = (int)(idleDays / 7 * Ranking.DecayPerWeek) + Ranking.DecayPerWeek / 2;   // starts to bite the day the grace ends
        return Math.Min(lost, EarnedElo / 2);
    }

    /// <summary>An Elo-style rating: everyone starts at <see cref="Ranking.StartRating"/> and climbs with activity.</summary>
    public int RatingAt(DateTimeOffset now) => Ranking.StartRating + EarnedElo - DecayAt(now);

    /// <summary>Where the elo comes from, biggest first, with the loss for being away last.</summary>
    public IReadOnlyList<EloPart> Parts(DateTimeOffset now)
    {
        const int k = Ranking.RatingPerPoint;
        var parts = new List<EloPart>
        {
            new("🍺", "Incheckningar", Stamps, Stamps * 10 * k),
            new("🧭", "Nya barer", DistinctBars, DistinctBars * 15 * k),
            new("👯", "Fler på pingen", GroupExtras, GroupExtras * GroupPoints * k),
            new("📣", "Inbjudna vänner", InvitedFriends, InvitedFriends * 15 * k),
            new("🍻", "Pingar", A.PingsCreated, Math.Min(A.PingsCreated, PingCap) * 5 * k, A.PingsCreated > PingCap),
            new("📍", "På väg / på plats", A.Arrivals, Math.Min(A.Arrivals, ArrivalCap) * 3 * k, A.Arrivals > ArrivalCap),
            new("👥", "Vänner", A.Friends, Math.Min(A.Friends, FriendCap) * 5 * k, A.Friends > FriendCap),
            new("💬", "Meddelanden", A.MessagesSent, Math.Min(A.MessagesSent, MessageCap) * k, A.MessagesSent > MessageCap),
            new("❤️", "Reaktioner", A.ReactionsGiven, Math.Min(A.ReactionsGiven, ReactionCap) * k, A.ReactionsGiven > ReactionCap),
            new("♟️", "Schackpartier", A.ChessGames, Math.Min(A.ChessGames, ChessGameCap) * 3 * k, A.ChessGames > ChessGameCap),
            new("🏆", "Schackvinster", A.ChessWins, Math.Min(A.ChessWins, ChessWinCap) * 5 * k, A.ChessWins > ChessWinCap),
        };
        var shown = parts.Where(p => p.Count > 0).OrderByDescending(p => p.Elo).ToList();
        if (DecayAt(now) is > 0 and var decay) shown.Add(new EloPart("😴", "Borta ett tag", 0, -decay));
        return shown;
    }
}

/// <summary>A rank, reached at a given rating. Emoji is the plain-text stand-in (notifications); the app draws its own icon.</summary>
public sealed record Rank(int Number, string Emoji, string Name, int MinRating);

public static class Ranking
{
    public const int StartRating = 800;
    public const int RatingPerPoint = 2;
    public const int DecayGraceDays = 21;
    public const int DecayPerWeek = 25;

    public static readonly IReadOnlyList<Rank> Ranks =
    [
        new(1, "💧", "Nykter", StartRating),
        new(2, "🥤", "Törstig", 1100),
        new(3, "🍻", "Sista", 1700),
        new(4, "🏠", "Gå Hem", 2400),
    ];

    public static Rank RankFor(int rating) => Ranks.Last(r => rating >= r.MinRating);

    /// <summary>The next rank, or null at the top.</summary>
    public static Rank? NextRank(int rating) => Ranks.FirstOrDefault(r => r.MinRating > rating);

    public static CollectorStats StatsFrom(IEnumerable<BarStamp> stamps, int invited, ActivityCounts? activity = null)
    {
        var list = stamps.ToList();
        return new CollectorStats(list.Count, list.Select(s => s.BarId).Distinct().Count(), invited, activity,
            list.Count == 0 ? null : list.Max(s => s.StampedAt),
            list.Sum(s => Math.Min(Math.Max(s.GroupSize - 2, 0), CollectorStats.MaxGroupExtras)));
    }
}
