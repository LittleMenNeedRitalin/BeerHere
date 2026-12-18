using System.Text.Json;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pool;

public enum PoolStatus { Invited, Active, Finished, Declined, Cancelled }
public enum BallInHand { None, Behind, Anywhere }
public enum PoolEnd { None, EightBall, EightBallFoul, NineBall, Forfeit, Resignation }

/// <summary>How long a player gets for each shot. Live games are quick; daily games wait for the other player.</summary>
public sealed record ShotClock(int Seconds)
{
    public const int MinLiveSeconds = 15, MaxLiveSeconds = 180;
    public const int MinDailySeconds = 3600, MaxDailySeconds = 7 * 24 * 3600;

    /// <summary>Anything up to five minutes is a live game: both players are in the app.</summary>
    public bool IsLive => Seconds <= 300;

    public static ShotClock Live(int seconds) => Validate(new ShotClock(seconds));
    public static ShotClock Daily(int hours) => Validate(new ShotClock(hours * 3600));

    public static ShotClock Validate(ShotClock clock)
    {
        if (clock.Seconds is >= MinLiveSeconds and <= MaxLiveSeconds || clock.Seconds is >= MinDailySeconds and <= MaxDailySeconds) return clock;
        throw new DomainException("Välj en tid per skott: 15 till 180 sekunder, eller 1 timme till 7 dygn.");
    }

    public string Label => Seconds < 3600 ? $"{Seconds} sek per skott"
        : Seconds % 86400 == 0 ? $"{Seconds / 86400} dygn per skott" : $"{Seconds / 3600} tim per skott";
}

/// <summary>
/// A game of eight-ball between two friends: the invitation, the balls, whose turn it is and the result. The physics are in
/// <see cref="PoolSimulator"/> and the rules in <see cref="PoolRules"/>.
/// </summary>
public sealed class PoolGame : AggregateRoot<Guid>
{
    public static readonly TimeSpan LiveInviteLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DailyInviteLifetime = TimeSpan.FromDays(3);

    /// <summary>Three missed turns in a row and the game is lost.</summary>
    public const int MaxMissedTurns = 3;

    private PoolGame() { }

    private PoolGame(UserId breaker, UserId other, UserId challenger, ShotClock clock, PoolVariant variant, int stake, DateTimeOffset now, Guid? stakeItemId) : base(Guid.NewGuid())
    {
        PlayerOneId = breaker;
        PlayerTwoId = other;
        ChallengerId = challenger;
        ShotSeconds = clock.Seconds;
        Status = PoolStatus.Invited;
        Variant = variant;
        Stake = stake;
        ChallengerItemId = stakeItemId;
        Balls = PoolBalls.Rack(variant).Serialize();
        CreatedAt = UpdatedAt = TurnStartedAt = now;
    }

    /// <summary>The player who breaks.</summary>
    public UserId PlayerOneId { get; private set; }
    public UserId PlayerTwoId { get; private set; }
    public UserId ChallengerId { get; private set; }
    public PoolStatus Status { get; private set; }
    public UserId? TurnId { get; private set; }
    public UserId? WinnerId { get; private set; }
    public PoolEnd End { get; private set; }

    public PoolVariant Variant { get; private set; }

    /// <summary>What each player puts up, in coins. The winner takes both stakes. Zero means a game for fun.</summary>
    public int Stake { get; private set; }

    /// <summary>An item each player puts up (ids of inventory items). The winner takes both. The friend picks theirs when they accept.</summary>
    public Guid? ChallengerItemId { get; private set; }
    public Guid? InviteeItemId { get; private set; }

    /// <summary>True once the items have gone to the winner (or back, if the game never started).</summary>
    public bool ItemsSettled { get; private set; }

    /// <summary>The item put up by the given player, if any.</summary>
    public Guid? ItemOf(UserId user) => user == ChallengerId ? ChallengerItemId : user == InviteeId ? InviteeItemId : null;

    /// <summary>True once the stakes have been taken from both players when the game started.</summary>
    public bool StakesTaken { get; private set; }

    /// <summary>True once the winner has been paid. Stops a game from being paid twice.</summary>
    public bool Settled { get; private set; }

    public int ShotSeconds { get; private set; }
    public ShotClock ShotClock => new(ShotSeconds);
    public DateTimeOffset TurnStartedAt { get; private set; }
    public int MissedTurnsInARow { get; private set; }

    /// <summary>The balls as text (see <see cref="PoolBalls.Serialize"/>).</summary>
    public string Balls { get; private set; } = "";

    /// <summary>Which group the breaker has. None until a ball has been potted after the break.</summary>
    public PoolGroup PlayerOneGroup { get; private set; }
    public bool TableBroken { get; private set; }
    public BallInHand BallInHand { get; private set; }

    /// <summary>How good the computer opponent is (0 easy, 1 medium, 2 hard). Only used when the computer is one of the players.</summary>
    public int BotLevel { get; private set; }
    public void SetBotLevel(int level) => BotLevel = Math.Clamp(level, 0, 2);
    public bool VersusBot => PlayerOneId == User.BotId || PlayerTwoId == User.BotId;

    /// <summary>How long the last shot takes to play, in seconds, read from the saved frames. Zero if there is none.</summary>
    public double LastShotSeconds
    {
        get
        {
            if (LastShot.Length == 0) return 0;
            using var doc = JsonDocument.Parse(LastShot);
            if (!doc.RootElement.TryGetProperty("f", out var frames)) return 0;
            var fps = doc.RootElement.TryGetProperty("fps", out var f) && f.TryGetInt32(out var n) && n > 0 ? n : 30;   // shots saved before the 60 frames a second ones
            return frames.GetArrayLength() / (double)fps;
        }
    }

    public int ShotCount { get; private set; }
    public UserId? LastShotBy { get; private set; }

    /// <summary>The last shot as frames and sound events, so a page can play it back. Empty before the first shot.</summary>
    public string LastShot { get; private set; } = "";
    public string LastShotPotted { get; private set; } = "";
    public string? LastShotFoul { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsFinished => Status == PoolStatus.Finished;
    public bool Involves(UserId user) => user == PlayerOneId || user == PlayerTwoId;
    public UserId OpponentOf(UserId user) => user == PlayerOneId ? PlayerTwoId : PlayerOneId;
    public UserId InviteeId => OpponentOf(ChallengerId);
    public PoolBalls CurrentBalls => PoolBalls.Parse(Balls);
    public DateTimeOffset InviteExpiresAt => CreatedAt + (ShotClock.IsLive ? LiveInviteLifetime : DailyInviteLifetime);
    public DateTimeOffset? TurnEndsAt => Status == PoolStatus.Active ? TurnStartedAt.AddSeconds(ShotSeconds) : null;

    /// <summary>Whether the player has to say which pocket the eight goes in on their next shot.</summary>
    public bool MustCallPocket(UserId user) => Status == PoolStatus.Active && PoolRules.MustCallPocket(Variant, CurrentBalls, GroupOf(user), TableBroken);

    public PoolGroup GroupOf(UserId user) => user == PlayerOneId ? PlayerOneGroup : PoolRules.Opposite(PlayerOneGroup);

    public const int MaxStake = 100_000;

    public static PoolGame Challenge(UserId challenger, UserId opponent, bool challengerBreaks, ShotClock clock, PoolVariant variant, int stake, DateTimeOffset now, Guid? stakeItemId = null)
    {
        if (challenger == opponent) throw new DomainException("Det är roligare med en kompis, välj någon annan.");
        ShotClock.Validate(clock);
        if (stake is < 0 or > MaxStake) throw new DomainException($"Insatsen ska vara mellan 0 och {MaxStake} mynt.");
        return challengerBreaks
            ? new PoolGame(challenger, opponent, challenger, clock, variant, stake, now, stakeItemId)
            : new PoolGame(opponent, challenger, challenger, clock, variant, stake, now, stakeItemId);
    }

    // ---- The invitation ----

    public void Accept(UserId user, DateTimeOffset now, Guid? stakeItemId = null)
    {
        if (Status != PoolStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != InviteeId) throw new DomainException("Det är den som blivit inbjuden som får tacka ja.");
        if (now > InviteExpiresAt) throw new DomainException("Inbjudan hann gå ut. Bjud in igen!");
        if (ChallengerItemId is not null && stakeItemId is null) throw new DomainException("Välj ett föremål att sätta som insats.");
        if (ChallengerItemId is null && stakeItemId is not null) throw new DomainException("Den här matchen har inget föremål som insats.");
        InviteeItemId = stakeItemId;
        Status = PoolStatus.Active;
        TurnId = PlayerOneId;
        BallInHand = BallInHand.Behind;   // the breaker may place the cue ball behind the line
        TurnStartedAt = UpdatedAt = now;
    }

    public void Decline(UserId user, DateTimeOffset now)
    {
        if (Status != PoolStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != InviteeId) throw new DomainException("Det är den som blivit inbjuden som får tacka nej.");
        Status = PoolStatus.Declined;
        UpdatedAt = now;
    }

    public void Cancel(UserId user, DateTimeOffset now)
    {
        if (Status != PoolStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != ChallengerId) throw new DomainException("Det är bara den som bjöd in som kan ta tillbaka inbjudan.");
        Status = PoolStatus.Cancelled;
        UpdatedAt = now;
    }

    public bool ExpireInviteIfOld(DateTimeOffset now)
    {
        if (Status != PoolStatus.Invited || now <= InviteExpiresAt) return false;
        Status = PoolStatus.Cancelled;
        UpdatedAt = now;
        return true;
    }

    // ---- The turn clock ----

    /// <summary>
    /// If the player to shoot has used up their time, the turn goes to the other player with the cue ball in hand,
    /// and after three misses in a row the game is lost. Returns true if something changed.
    /// </summary>
    public bool PassTurnIfLate(DateTimeOffset now)
    {
        if (Status != PoolStatus.Active || TurnId is not { } late || now <= TurnStartedAt.AddSeconds(ShotSeconds)) return false;

        MissedTurnsInARow++;
        UpdatedAt = now;
        LastShot = "";
        LastShotBy = late;
        LastShotPotted = "";
        LastShotFoul = "Tiden tog slut";
        ShotCount++;
        if (MissedTurnsInARow >= MaxMissedTurns)
        {
            Finish(OpponentOf(late), PoolEnd.Forfeit, now);
            return true;
        }
        TurnId = OpponentOf(late);
        BallInHand = BallInHand.Anywhere;
        TurnStartedAt = now;
        return true;
    }

    // ---- Shooting ----

    /// <summary>
    /// Takes a shot. The angle is in radians (0 = towards the right edge) and the power from 0 to 1. When the cue ball is in hand
    /// the player may place it first (x and y, in centimetres).
    /// </summary>
    public void Shoot(UserId user, double angle, double power, double? cueX, double? cueY, DateTimeOffset now, double spinSide = 0, double spinFollow = 0, int? calledPocket = null)
    {
        if (Status != PoolStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (!Involves(user)) throw new DomainException("Du är inte med i det här partiet.");
        if (TurnId != user) throw new DomainException("Vänta lite, det är inte din tur än.");
        if (now > TurnStartedAt.AddSeconds(ShotSeconds)) throw new DomainException("Tiden tog slut den här gången.");
        if (!double.IsFinite(angle) || !double.IsFinite(power) || power <= 0) throw new DomainException("Det skottet gick inte att spela. Testa igen.");

        var before = CurrentBalls;
        var table = before.Clone();
        if (cueX is { } px && cueY is { } py)
        {
            if (BallInHand == BallInHand.None) throw new DomainException("Vita bollen får inte flyttas just nu.");
            table.Potted[0] = false;
            if (!table.IsFreeSpot(px, py, BallInHand == BallInHand.Behind)) throw new DomainException("Vita bollen får inte ligga där, flytta den lite.");
            table.X[0] = px;
            table.Y[0] = py;
        }
        else if (table.Potted[0]) throw new DomainException("Lägg ut vita bollen först.");

        if (!double.IsFinite(spinSide) || !double.IsFinite(spinFollow)) throw new DomainException("Spinnen blev lite för vild, testa mindre.");
        var mustCall = PoolRules.MustCallPocket(Variant, table, GroupOf(user), TableBroken);
        if (mustCall && calledPocket is not (>= 0 and < 6)) throw new DomainException("Välj i vilket hål åttan ska läggas.");
        var shot = PoolSimulator.Simulate(table, angle, power, spinSide, spinFollow);
        var judgement = PoolRules.Judge(Variant, table, GroupOf(user), TableBroken, shot, mustCall ? calledPocket : null);

        ShotCount++;
        UpdatedAt = now;
        MissedTurnsInARow = 0;
        LastShotBy = user;
        LastShot = SerializeShot(table, shot);
        LastShotPotted = string.Join(',', shot.Potted);
        LastShotFoul = judgement.Foul ? judgement.FoulText : null;
        var after = shot.Final.Clone();
        if (judgement.RespotNine) after.Respot(9);   // the nine that fell on a foul goes back on the table
        Balls = after.Serialize();

        if (judgement.Rerack)
        {
            // the eight fell on the opening shot: set the balls up again and the same player breaks again
            Balls = PoolBalls.Rack(Variant).Serialize();
            BallInHand = BallInHand.Behind;
            TurnStartedAt = now;
            return;
        }

        if (judgement.AssignedGroup != PoolGroup.None)
            PlayerOneGroup = user == PlayerOneId ? judgement.AssignedGroup : PoolRules.Opposite(judgement.AssignedGroup);
        TableBroken = true;

        switch (judgement.Verdict)
        {
            case ShotVerdict.ShooterWins: Finish(user, Variant == PoolVariant.NineBall ? PoolEnd.NineBall : PoolEnd.EightBall, now); return;
            case ShotVerdict.ShooterLoses: Finish(OpponentOf(user), PoolEnd.EightBallFoul, now); return;
        }

        if (judgement.KeepsTurn)
        {
            BallInHand = BallInHand.None;
        }
        else
        {
            TurnId = OpponentOf(user);
            BallInHand = judgement.Foul ? BallInHand.Anywhere : BallInHand.None;
        }
        TurnStartedAt = now;
    }

    public void Resign(UserId user, DateTimeOffset now)
    {
        if (Status != PoolStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (!Involves(user)) throw new DomainException("Du är inte med i det här partiet.");
        Finish(OpponentOf(user), PoolEnd.Resignation, now);
    }

    /// <summary>Called when both stakes have been taken from the players.</summary>
    public void MarkStakesTaken() => StakesTaken = true;

    public void MarkItemsSettled() => ItemsSettled = true;

    /// <summary>Called when the winner has been paid.</summary>
    public void MarkSettled() => Settled = true;

    private void Finish(UserId winner, PoolEnd end, DateTimeOffset now)
    {
        Status = PoolStatus.Finished;
        WinnerId = winner;
        End = end;
        TurnId = null;
        UpdatedAt = now;
    }

    /// <summary>The shot as text for the page: the start frame and then every frame, plus the sound events.</summary>
    private static string SerializeShot(PoolBalls start, ShotSimulation shot) => JsonSerializer.Serialize(new
    {
        fps = ShotSimulation.FramesPerSecond,
        enc = "delta",   // the first frame in full, each later one as the change since the one before (still balls cost almost nothing)
        f = shot.Frames.Select((frame, n) => n == 0 ? frame : frame.Select((v, k) => v - shot.Frames[n - 1][k]).ToArray()),
        e = shot.Events.Select(ev => new[] { ev.Frame, ev.Type, ev.A, ev.B, ev.Strength }),
    });

    /// <summary>The ball numbers each player still has to pot (the eight is always last).</summary>
    public IReadOnlyList<int> RemainingFor(UserId user)
    {
        var balls = CurrentBalls;
        if (Variant == PoolVariant.NineBall) return Enumerable.Range(1, 9).Where(b => !balls.Potted[b]).ToList();   // both play the same balls
        var group = GroupOf(user);
        if (group == PoolGroup.None) return [];
        var left = PoolRules.BallsOf(group).Where(b => !balls.Potted[b]).ToList();
        return left.Count == 0 && !balls.Potted[PoolRules.EightBall] ? [PoolRules.EightBall] : left;
    }
}

public interface IPoolRepository
{
    Task<PoolGame?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PoolGame>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default);
    Task<IReadOnlyList<PoolGame>> ListOpenAsync(CancellationToken ct = default);
    Task<int> CountOpenForUserAsync(UserId user, CancellationToken ct = default);
    Task<PoolGame?> FindOpenBetweenAsync(UserId a, UserId b, CancellationToken ct = default);
    Task AddAsync(PoolGame game, CancellationToken ct = default);
}
