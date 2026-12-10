using System.Globalization;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Fun;

/// <summary>How a weapon is shot in a spray duel: how many shots, how wide it spreads, and where the hits land.</summary>
public static class SprayShooting
{
    /// <summary>The weapons that can be used: the name the inspect view uses, then the name, the shots in a magazine and how wide the hits spread (in wall units).</summary>
    public static readonly IReadOnlyDictionary<string, (string Name, int Size, double Spread)> Weapons = new Dictionary<string, (string, int, double)>
    {
        ["ak-47"] = ("AK-47", 30, 5.5),
        ["m4a4"] = ("M4A4", 30, 4.5),
        ["m4a1-s"] = ("M4A1-S", 25, 3.8),
        ["desert-eagle"] = ("Desert Eagle", 7, 3.0),
    };

    /// <summary>The weapon of a skin ("AK-47 | Redline" is "ak-47"), or null when the weapon cannot be used.</summary>
    public static string? SlugOf(string? skinName)
    {
        if (string.IsNullOrWhiteSpace(skinName)) return null;
        var weapon = skinName.Replace("★", "").Replace("StatTrak™", "").Split('|')[0].Trim().ToLowerInvariant();
        var slug = System.Text.RegularExpressions.Regex.Replace(weapon, "[^a-z0-9]+", "-").Trim('-');
        return Weapons.ContainsKey(slug) ? slug : null;
    }

    /// <summary>
    /// The hits of one emptied magazine, around the middle of the wall (the aim is taken to follow the recoil). The spread grows with every shot, and a cleaner
    /// weapon (a low float) is up to 15 % tighter. Luck decides most of it, so the weapon and the skin matter little.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)> Shoot(string slug, double floatValue, Random random)
    {
        var (_, size, spread) = Weapons[slug];
        var tight = 1 - 0.15 * (1 - Math.Clamp(floatValue, 0, 1));
        var hits = new List<(double, double)>(size);
        for (var i = 0; i < size; i++)
        {
            var radius = spread * tight * (1 + i * 0.05) * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * 0.6;
            var angle = random.NextDouble() * Math.PI * 2;
            hits.Add((Math.Round(radius * Math.Cos(angle), 1), Math.Round(radius * Math.Sin(angle), 1)));
        }
        return hits;
    }

    /// <summary>How far off the middle the hits are on average. Lower is better.</summary>
    public static double Score(IReadOnlyList<(double X, double Y)> hits) =>
        hits.Count == 0 ? double.MaxValue : Math.Round(hits.Average(h => Math.Sqrt(h.X * h.X + h.Y * h.Y)), 2);

    public static string Pack(IReadOnlyList<(double X, double Y)> hits) =>
        string.Join(';', hits.Select(h => h.X.ToString("0.0", CultureInfo.InvariantCulture) + "," + h.Y.ToString("0.0", CultureInfo.InvariantCulture)));

    public static IReadOnlyList<(double X, double Y)> Unpack(string? packed) =>
        string.IsNullOrEmpty(packed) ? [] : packed.Split(';').Select(p => p.Split(',')).Select(p => (double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture))).ToList();
}

public enum SprayDuelStatus { Open, Finished, Declined, Cancelled, Expired }

/// <summary>
/// A challenge between two friends: each puts coins on it and a weapon skin, both empty a magazine at the same wall, and the one whose hits are closest to the
/// middle takes both stakes. The coins of the challenger are held from the moment of the challenge, and are paid back if nobody takes it.
/// </summary>
public sealed class SprayDuel
{
    public const int MinStake = 5;
    public const int MaxStake = 200;

    /// <summary>How long a challenge waits for an answer.</summary>
    public static readonly TimeSpan OpenFor = TimeSpan.FromHours(24);

    private SprayDuel() { }

    public Guid Id { get; private set; }
    public UserId ChallengerId { get; private set; }
    public UserId OpponentId { get; private set; }
    public int Stake { get; private set; }
    public SprayDuelStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    public Guid ChallengerItemId { get; private set; }
    public string ChallengerWeapon { get; private set; } = "";
    public double ChallengerFloat { get; private set; }
    public Guid? OpponentItemId { get; private set; }
    public string? OpponentWeapon { get; private set; }
    public double? OpponentFloat { get; private set; }

    public string? ChallengerHits { get; private set; }
    public string? OpponentHits { get; private set; }
    public double? ChallengerScore { get; private set; }
    public double? OpponentScore { get; private set; }
    public UserId? WinnerId { get; private set; }
    public bool Draw { get; private set; }

    public static SprayDuel Open(UserId challenger, UserId opponent, int stake, Guid itemId, string weapon, double floatValue, DateTimeOffset now)
    {
        if (challenger == opponent) throw new DomainException("Du kan inte utmana dig själv.");
        if (stake is < MinStake or > MaxStake) throw new DomainException($"Insatsen ska vara mellan {MinStake} och {MaxStake} mynt.");
        return new SprayDuel { Id = Guid.NewGuid(), ChallengerId = challenger, OpponentId = opponent, Stake = stake, Status = SprayDuelStatus.Open, CreatedAt = now, ChallengerItemId = itemId, ChallengerWeapon = weapon, ChallengerFloat = floatValue };
    }

    public bool Involves(UserId user) => user == ChallengerId || user == OpponentId;

    public bool IsExpired(DateTimeOffset now) => Status == SprayDuelStatus.Open && now - CreatedAt > OpenFor;

    /// <summary>The friend takes the challenge and both magazines are emptied. The one closest to the middle wins; a tie is a draw.</summary>
    public void Finish(Guid opponentItemId, string opponentWeapon, double opponentFloat, string challengerHits, string opponentHits, double challengerScore, double opponentScore, DateTimeOffset now)
    {
        if (Status != SprayDuelStatus.Open) throw new DomainException("Utmaningen är inte öppen längre.");
        (OpponentItemId, OpponentWeapon, OpponentFloat) = (opponentItemId, opponentWeapon, opponentFloat);
        (ChallengerHits, OpponentHits, ChallengerScore, OpponentScore) = (challengerHits, opponentHits, challengerScore, opponentScore);
        Draw = Math.Abs(challengerScore - opponentScore) < 0.01;
        WinnerId = Draw ? null : challengerScore < opponentScore ? ChallengerId : OpponentId;
        Status = SprayDuelStatus.Finished;
        FinishedAt = now;
    }

    public void Close(SprayDuelStatus status, DateTimeOffset now)
    {
        if (Status != SprayDuelStatus.Open) throw new DomainException("Utmaningen är inte öppen längre.");
        Status = status;
        FinishedAt = now;
    }
}

public interface ISprayDuelRepository
{
    Task AddAsync(SprayDuel duel, CancellationToken ct = default);
    Task<SprayDuel?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<SprayDuel>> ListForUserAsync(UserId user, int take, CancellationToken ct = default);
}
