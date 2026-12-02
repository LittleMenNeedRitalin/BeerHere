using BeerHere.Domain.Users;

namespace BeerHere.Domain.Chess;

/// <summary>One player's chess rating and record.</summary>
public sealed record ChessStanding(UserId User, int Rating, int Games, int Wins, int Draws, int Losses)
{
    /// <summary>Until a player has played a few rated games the number is only a rough guess.</summary>
    public bool Provisional => Games < ChessRating.SettledAfter;
}

/// <summary>
/// The classic Elo rating for chess between the players of the app. Calculated from the finished games every time (nothing is stored):
/// everybody starts at 1200 and each game moves the two players' ratings by how surprising the result was.
/// </summary>
public static class ChessRating
{
    public const int Start = 1200;
    public const int SettledAfter = 10;
    private const int NewPlayerK = 32, SettledK = 20, KDropsAfterGames = 30;

    /// <summary>A game only counts when both players have made at least two moves, so resigning at once does not give a free win.</summary>
    public const int MinPliesToCount = 4;

    public static bool IsRated(ChessGame game) => game.IsFinished && game.MoveList.Count >= MinPliesToCount;

    public static IReadOnlyDictionary<UserId, ChessStanding> Calculate(IEnumerable<ChessGame> games)
    {
        var rating = new Dictionary<UserId, double>();
        var record = new Dictionary<UserId, (int Games, int Wins, int Draws, int Losses)>();

        foreach (var game in games.Where(IsRated).OrderBy(g => g.UpdatedAt))
        {
            var (a, b) = (game.WhiteId, game.BlackId);
            var (ra, rb) = (rating.GetValueOrDefault(a, Start), rating.GetValueOrDefault(b, Start));
            var scoreA = game.ScoreFor(a) ?? 0.5;
            var expectedA = 1 / (1 + Math.Pow(10, (rb - ra) / 400.0));

            rating[a] = ra + K(record.GetValueOrDefault(a).Games) * (scoreA - expectedA);
            rating[b] = rb + K(record.GetValueOrDefault(b).Games) * ((1 - scoreA) - (1 - expectedA));
            record[a] = Add(record.GetValueOrDefault(a), scoreA);
            record[b] = Add(record.GetValueOrDefault(b), 1 - scoreA);
        }

        return record.ToDictionary(kv => kv.Key, kv => new ChessStanding(
            kv.Key, (int)Math.Round(rating[kv.Key]), kv.Value.Games, kv.Value.Wins, kv.Value.Draws, kv.Value.Losses));
    }

    /// <summary>The standing of someone who has not played a rated game yet.</summary>
    public static ChessStanding Unrated(UserId user) => new(user, Start, 0, 0, 0, 0);

    private static int K(int gamesPlayed) => gamesPlayed < KDropsAfterGames ? NewPlayerK : SettledK;

    private static (int Games, int Wins, int Draws, int Losses) Add((int Games, int Wins, int Draws, int Losses) r, double score) =>
        (r.Games + 1, r.Wins + (score == 1 ? 1 : 0), r.Draws + (score == 0.5 ? 1 : 0), r.Losses + (score == 0 ? 1 : 0));
}
