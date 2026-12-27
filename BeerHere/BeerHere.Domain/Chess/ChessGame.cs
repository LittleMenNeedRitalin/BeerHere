using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Chess;

public enum ChessGameStatus { Invited, Active, Finished, Declined, Cancelled }
public enum ChessResult { None, WhiteWins, BlackWins, Draw }
public enum ChessEnd { None, Checkmate, Resignation, Timeout, Stalemate, InsufficientMaterial, FiftyMoves, Repetition, Agreement }

/// <summary>
/// How much time the players get. A live game has a clock per player (minutes plus an optional bonus per move).
/// A daily game gives a fixed time for every single move, from an hour up to a week.
/// </summary>
public sealed record TimeControl(int InitialSeconds, int IncrementSeconds, bool PerMove)
{
    public const int MinLiveSeconds = 60, MaxLiveSeconds = 3 * 3600, MaxIncrementSeconds = 60;
    public const int MinPerMoveSeconds = 3600, MaxPerMoveSeconds = 7 * 24 * 3600;

    /// <summary>A live game: both people are in the app and play now.</summary>
    public bool IsLive => !PerMove;

    public static TimeControl Live(int minutes, int incrementSeconds = 0) =>
        Validate(new TimeControl(minutes * 60, incrementSeconds, false));

    public static TimeControl Daily(int hoursPerMove) =>
        Validate(new TimeControl(hoursPerMove * 3600, 0, true));

    public static TimeControl Validate(TimeControl tc)
    {
        if (tc.PerMove)
        {
            if (tc.InitialSeconds is < MinPerMoveSeconds or > MaxPerMoveSeconds || tc.IncrementSeconds != 0)
                throw new DomainException("Välj en tid per drag mellan 1 timme och 7 dygn.");
        }
        else if (tc.InitialSeconds is < MinLiveSeconds or > MaxLiveSeconds || tc.IncrementSeconds is < 0 or > MaxIncrementSeconds)
            throw new DomainException("Välj mellan 1 och 180 minuter, och 0 till 60 sekunder per drag.");
        return tc;
    }

    /// <summary>For example "5 min", "3+2 min" or "1 dygn per drag".</summary>
    public string Label
    {
        get
        {
            if (PerMove)
                return InitialSeconds % 86400 == 0 ? $"{InitialSeconds / 86400} dygn per drag" : $"{InitialSeconds / 3600} tim per drag";
            var minutes = InitialSeconds % 60 == 0 ? $"{InitialSeconds / 60}" : $"{InitialSeconds / 60.0:0.#}";
            return IncrementSeconds > 0 ? $"{minutes}+{IncrementSeconds} min" : $"{minutes} min";
        }
    }
}

/// <summary>
/// A game of chess between two friends: the invitation, the moves, the clocks and the result. The rules of the game itself
/// live in <see cref="ChessPosition"/>.
/// </summary>
public sealed class ChessGame : AggregateRoot<Guid>
{
    /// <summary>A challenge to a live game is only good for a few minutes, since the friend has to be there. A daily one waits longer.</summary>
    public static readonly TimeSpan LiveInviteLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DailyInviteLifetime = TimeSpan.FromDays(3);

    private ChessGame() { }

    private ChessGame(UserId white, UserId black, UserId challenger, TimeControl tc, DateTimeOffset now) : base(Guid.NewGuid())
    {
        WhiteId = white;
        BlackId = black;
        ChallengerId = challenger;
        InitialSeconds = tc.InitialSeconds;
        IncrementSeconds = tc.IncrementSeconds;
        PerMove = tc.PerMove;
        Status = ChessGameStatus.Invited;
        Fen = ChessPosition.StartFen;
        WhiteMs = BlackMs = tc.InitialSeconds * 1000L;
        CreatedAt = UpdatedAt = ClockAt = now;
    }

    public UserId WhiteId { get; private set; }
    public UserId BlackId { get; private set; }
    public UserId ChallengerId { get; private set; }
    public ChessGameStatus Status { get; private set; }
    public ChessResult Result { get; private set; }
    public ChessEnd End { get; private set; }

    public int InitialSeconds { get; private set; }
    public int IncrementSeconds { get; private set; }
    public bool PerMove { get; private set; }
    public TimeControl TimeControl => new(InitialSeconds, IncrementSeconds, PerMove);

    /// <summary>The position now, as text.</summary>
    public string Fen { get; private set; } = ChessPosition.StartFen;

    /// <summary>All moves so far, separated by spaces, like "e2e4 e7e5 g1f3".</summary>
    public string Moves { get; private set; } = "";

    /// <summary>Time left for each player at <see cref="ClockAt"/>. The clock of the player to move is running.</summary>
    public long WhiteMs { get; private set; }
    public long BlackMs { get; private set; }
    public DateTimeOffset ClockAt { get; private set; }

    public UserId? DrawOfferedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public ChessPosition Position => ChessPosition.FromFen(Fen);
    public IReadOnlyList<string> MoveList => Moves.Length == 0 ? [] : Moves.Split(' ');
    public bool IsFinished => Status is ChessGameStatus.Finished;
    public bool IsOpen => Status is ChessGameStatus.Invited or ChessGameStatus.Active;

    public bool Involves(UserId user) => user == WhiteId || user == BlackId;
    public UserId OpponentOf(UserId user) => user == WhiteId ? BlackId : WhiteId;
    public UserId InviteeId => OpponentOf(ChallengerId);
    public bool IsWhite(UserId user) => user == WhiteId;

    /// <summary>Whose move it is. Nobody before the game has started or after it has ended.</summary>
    public UserId? Turn => Status != ChessGameStatus.Active ? null : Position.WhiteToMove ? WhiteId : BlackId;

    public DateTimeOffset InviteExpiresAt => CreatedAt + (PerMove ? DailyInviteLifetime : LiveInviteLifetime);

    public static ChessGame Challenge(UserId challenger, UserId opponent, bool challengerIsWhite, TimeControl tc, DateTimeOffset now)
    {
        if (challenger == opponent) throw new DomainException("Det är roligare med en kompis, välj någon annan.");
        TimeControl.Validate(tc);
        return challengerIsWhite
            ? new ChessGame(challenger, opponent, challenger, tc, now)
            : new ChessGame(opponent, challenger, challenger, tc, now);
    }

    // ---- The invitation ----

    public void Accept(UserId user, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != InviteeId) throw new DomainException("Det är den som blivit inbjuden som får tacka ja.");
        if (now > InviteExpiresAt) throw new DomainException("Inbjudan hann gå ut. Bjud in igen!");
        Status = ChessGameStatus.Active;
        WhiteMs = BlackMs = InitialSeconds * 1000L;
        ClockAt = UpdatedAt = now;
    }

    public void Decline(UserId user, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != InviteeId) throw new DomainException("Det är den som blivit inbjuden som får tacka nej.");
        Status = ChessGameStatus.Declined;
        UpdatedAt = now;
    }

    public void Cancel(UserId user, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Invited) throw new DomainException("Den inbjudan finns inte kvar.");
        if (user != ChallengerId) throw new DomainException("Det är bara den som bjöd in som kan ta tillbaka inbjudan.");
        Status = ChessGameStatus.Cancelled;
        UpdatedAt = now;
    }

    /// <summary>Marks an old invitation as expired. Returns true if it was changed.</summary>
    public bool ExpireInviteIfOld(DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Invited || now <= InviteExpiresAt) return false;
        Status = ChessGameStatus.Cancelled;
        UpdatedAt = now;
        return true;
    }

    // ---- The clock ----

    /// <summary>Milliseconds left for a player right now. Only the player to move is losing time.</summary>
    public long RemainingMs(bool white, DateTimeOffset now)
    {
        var stored = white ? WhiteMs : BlackMs;
        if (Status != ChessGameStatus.Active || Position.WhiteToMove != white) return stored;
        return Math.Max(0, stored - (long)(now - ClockAt).TotalMilliseconds);
    }

    /// <summary>If the player to move has run out of time the game ends at once. Returns true if it did.</summary>
    public bool FlagIfExpired(DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Active) return false;
        var white = Position.WhiteToMove;
        if (RemainingMs(white, now) > 0) return false;
        if (white) WhiteMs = 0; else BlackMs = 0;
        Finish(white ? ChessResult.BlackWins : ChessResult.WhiteWins, ChessEnd.Timeout, now);
        return true;
    }

    // ---- Playing ----

    /// <summary>Plays a move for the player. The move is text like "e2e4" or "e7e8q".</summary>
    public void Play(UserId user, string uci, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (!Involves(user)) throw new DomainException("Du är inte med i det här partiet.");
        var position = Position;
        if (position.WhiteToMove != IsWhite(user)) throw new DomainException("Vänta lite, det är inte din tur än.");
        if (RemainingMs(IsWhite(user), now) <= 0) throw new DomainException("Tiden tog slut den här gången.");
        var move = position.ParseUci(uci) ?? throw new DomainException("Det draget går tyvärr inte. Testa ett annat.");

        var left = RemainingMs(IsWhite(user), now);
        left = PerMove ? InitialSeconds * 1000L : left + IncrementSeconds * 1000L;
        if (IsWhite(user)) WhiteMs = left; else BlackMs = left;
        ClockAt = UpdatedAt = now;
        DrawOfferedBy = null;

        var next = position.Apply(move);
        Fen = next.ToFen();
        Moves = Moves.Length == 0 ? move.Uci : Moves + " " + move.Uci;

        var mover = IsWhite(user) ? ChessResult.WhiteWins : ChessResult.BlackWins;
        switch (next.Outcome())
        {
            case Outcome.Checkmate: Finish(mover, ChessEnd.Checkmate, now); break;
            case Outcome.Stalemate: Finish(ChessResult.Draw, ChessEnd.Stalemate, now); break;
            case Outcome.InsufficientMaterial: Finish(ChessResult.Draw, ChessEnd.InsufficientMaterial, now); break;
            case Outcome.FiftyMoves: Finish(ChessResult.Draw, ChessEnd.FiftyMoves, now); break;
            default:
                if (IsThirdRepetition()) Finish(ChessResult.Draw, ChessEnd.Repetition, now);
                break;
        }
    }

    public void Resign(UserId user, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (!Involves(user)) throw new DomainException("Du är inte med i det här partiet.");
        Finish(IsWhite(user) ? ChessResult.BlackWins : ChessResult.WhiteWins, ChessEnd.Resignation, now);
    }

    public void OfferDraw(UserId user, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (!Involves(user)) throw new DomainException("Du är inte med i det här partiet.");
        if (DrawOfferedBy is not null) throw new DomainException("Det ligger redan ett remiförslag och väntar.");
        DrawOfferedBy = user;
        UpdatedAt = now;
    }

    /// <summary>The other player says yes (the game is a draw) or no (the offer is taken back).</summary>
    public void AnswerDraw(UserId user, bool accept, DateTimeOffset now)
    {
        if (Status != ChessGameStatus.Active) throw new DomainException("Partiet är inte igång just nu.");
        if (DrawOfferedBy is not { } offered || !Involves(user) || offered == user)
            throw new DomainException("Det finns inget remiförslag att svara på.");
        if (accept) Finish(ChessResult.Draw, ChessEnd.Agreement, now);
        else { DrawOfferedBy = null; UpdatedAt = now; }
    }

    private void Finish(ChessResult result, ChessEnd end, DateTimeOffset now)
    {
        Status = ChessGameStatus.Finished;
        Result = result;
        End = end;
        DrawOfferedBy = null;
        UpdatedAt = now;
    }

    private bool IsThirdRepetition()
    {
        var position = ChessPosition.Start();
        var seen = new Dictionary<string, int> { [position.RepetitionKey()] = 1 };
        foreach (var uci in MoveList)
        {
            position = position.Apply(position.ParseUci(uci)!.Value);
            var key = position.RepetitionKey();
            seen[key] = seen.GetValueOrDefault(key) + 1;
        }
        return seen[position.RepetitionKey()] >= 3;
    }

    /// <summary>The moves in written notation ("e4", "Nf3", ...), for showing the game.</summary>
    public IReadOnlyList<string> WrittenMoves()
    {
        var result = new List<string>();
        var position = ChessPosition.Start();
        foreach (var uci in MoveList)
        {
            var move = position.ParseUci(uci)!.Value;
            result.Add(position.San(move));
            position = position.Apply(move);
        }
        return result;
    }

    /// <summary>The user's result in a finished game: 1 for a win, 0 for a loss, 0.5 for a draw. Null if it is not finished.</summary>
    public double? ScoreFor(UserId user) => !IsFinished || !Involves(user) ? null : Result switch
    {
        ChessResult.Draw => 0.5,
        ChessResult.WhiteWins => IsWhite(user) ? 1 : 0,
        ChessResult.BlackWins => IsWhite(user) ? 0 : 1,
        _ => null,
    };
}
ll 
public interface IChessRepository
{
    Task<ChessGame?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>All games the user is in that are not over yet (invited or active), plus their latest finished ones.</summary>
    Task<IReadOnlyList<ChessGame>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default);

    /// <summary>Active games whose clock may have run out, and old invitations. Used by the background sweep.</summary>
    Task<IReadOnlyList<ChessGame>> ListOpenAsync(CancellationToken ct = default);

    /// <summary>How many games the user has open (invited or active), for the limit.</summary>
    Task<int> CountOpenForUserAsync(UserId user, CancellationToken ct = default);

    /// <summary>Every finished game, oldest first. The chess rating is calculated from these.</summary>
    Task<IReadOnlyList<ChessGame>> ListFinishedAsync(CancellationToken ct = default);

    /// <summary>An open invitation or game between these two people, if any.</summary>
    Task<ChessGame?> FindOpenBetweenAsync(UserId a, UserId b, CancellationToken ct = default);

    Task AddAsync(ChessGame game, CancellationToken ct = default);
}
