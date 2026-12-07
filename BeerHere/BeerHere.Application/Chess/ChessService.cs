using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Chess;

public enum ColorChoice { White, Black, Random }

/// <summary>Tells open game pages that a game has changed, so the board updates at once (implemented in-process).</summary>
public interface IGameEvents
{
    void Publish(Guid gameId);
    IDisposable Subscribe(Guid gameId, Func<Task> onChanged);
}

public sealed record ChessPlayer(UserSummary User, bool IsWhite, bool IsMe, bool Online, long RemainingMs, ChessStanding Standing);

/// <summary>One row of the friends' chess ranking.</summary>
public sealed record ChessStandingRow(UserSummary User, bool IsMe, bool Online, ChessStanding Standing);

/// <summary>One game as one of the two players sees it.</summary>
public sealed record ChessGameView(
    Guid Id,
    ChessGameStatus Status,
    ChessResult Result,
    string Fen,
    IReadOnlyList<string> Moves,
    string? LastMove,
    bool IAmWhite,
    bool MyTurn,
    bool InCheck,
    IReadOnlyList<string> LegalMoves,
    ChessPlayer White,
    ChessPlayer Black,
    TimeControl TimeControl,
    bool IAmChallenger,
    DateTimeOffset InviteExpiresAt,
    bool DrawOfferedByMe,
    bool DrawOfferedToMe,
    string? ResultText,
    DateTimeOffset ServerNow)
{
    public ChessPlayer Me => IAmWhite ? White : Black;
    public ChessPlayer Opponent => IAmWhite ? Black : White;
}

public sealed record ChessListItem(
    Guid Id, UserSummary Opponent, bool Online, bool IAmWhite, ChessGameStatus Status, string TimeLabel, bool IsLive,
    bool MyTurn, bool IAmChallenger, string? ResultText, DateTimeOffset UpdatedAt);

public sealed record ChessOverview(
    IReadOnlyList<ChessListItem> Invitations,
    IReadOnlyList<ChessListItem> Sent,
    IReadOnlyList<ChessListItem> Playing,
    IReadOnlyList<ChessListItem> Finished);

public sealed class ChessService(
    IChessRepository games,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    NotificationService notifications,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxOpenGames = 20;
    public const int FinishedShown = 15;

    // ---- Challenge ----

    /// <summary>
    /// Challenges a friend. A live game needs the friend to be online right now; a daily game can go to anyone.
    /// </summary>
    public async Task<Guid> ChallengeAsync(UserId me, UserId friend, TimeControl timeControl, ColorChoice color, CancellationToken ct = default)
    {
        TimeControl.Validate(timeControl);
        if (me == friend) throw new DomainException("Det är roligare med en kompis, välj någon annan.");
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is not { Status: FriendshipStatus.Accepted }
            || await safety.IsBlockedEitherWayAsync(me, friend, ct))
            throw new DomainException("Du kan bjuda in dina vänner. Lägg till personen först.");
        if (timeControl.IsLive && !hub.IsOnline(friend))
            throw new DomainException("Vännen är inte online just nu. Välj dagsschack, så kan vännen svara när det passar.");
        if (await games.FindOpenBetweenAsync(me, friend, ct) is not null)
            throw new DomainException("Ni har redan ett parti eller en inbjudan på gång.");
        if (await games.CountOpenForUserAsync(me, ct) >= MaxOpenGames || await games.CountOpenForUserAsync(friend, ct) >= MaxOpenGames)
            throw new DomainException("Du har många partier igång. Avsluta något först.");

        var white = color switch { ColorChoice.White => true, ColorChoice.Black => false, _ => Random.Shared.Next(2) == 0 };
        var now = clock.GetUtcNow();
        var game = ChessGame.Challenge(me, friend, white, timeControl, now);
        await games.AddAsync(game, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var name = await NameAsync(me, ct);
        await notifications.NotifyAsync(friend, NotificationKind.System, $"{name} utmanar dig i schack ♟️",
            timeControl.IsLive ? $"{timeControl.Label}. Svara nu." : timeControl.Label, $"/chess/{game.Id}", ct);
        return game.Id;
    }

    public async Task AcceptAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        var now = clock.GetUtcNow();
        if (game.ExpireInviteIfOld(now))
        {
            await unitOfWork.SaveChangesAsync(ct);
            events.Publish(game.Id);
            throw new DomainException("Inbjudan hann gå ut. Bjud in igen!");
        }
        game.Accept(me, now);
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
        await notifications.NotifyAsync(game.ChallengerId, NotificationKind.System, $"{await NameAsync(me, ct)} tackade ja ♟️",
            game.IsWhite(game.ChallengerId) ? "Du spelar vit. Det är din tur." : "Du spelar svart.", $"/chess/{game.Id}", ct);
    }

    public async Task DeclineAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Decline(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
    }

    public async Task CancelAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Cancel(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
    }

    // ---- Playing ----

    public async Task PlayAsync(UserId me, Guid gameId, string uci, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        var now = clock.GetUtcNow();
        if (game.FlagIfExpired(now))
        {
            await FinishedAsync(game, ct);
            throw new DomainException("Tiden tog slut, så partiet är över.");
        }

        game.Play(me, uci, now);
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);

        if (game.IsFinished) { await NotifyFinishedAsync(game, ct); return; }

        // Someone playing live sees the move at once. A daily game, or an opponent who is away, gets a notification.
        var opponent = game.OpponentOf(me);
        if (game.PerMove || !hub.IsOnline(opponent))
            await notifications.NotifyAsync(opponent, NotificationKind.System, $"Din tur i schack ♟️",
                $"{await NameAsync(me, ct)} spelade {game.WrittenMoves()[^1]}.", $"/chess/{game.Id}", ct);
    }

    public async Task ResignAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Resign(me, clock.GetUtcNow());
        await FinishedAsync(game, ct);
    }

    public async Task OfferDrawAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.OfferDraw(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
        if (!hub.IsOnline(game.OpponentOf(me)))
            await notifications.NotifyAsync(game.OpponentOf(me), NotificationKind.System, "Remi? ♟️",
                $"{await NameAsync(me, ct)} föreslår remi.", $"/chess/{game.Id}", ct);
    }

    public async Task AnswerDrawAsync(UserId me, Guid gameId, bool accept, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.AnswerDraw(me, accept, clock.GetUtcNow());
        if (game.IsFinished) await FinishedAsync(game, ct);
        else { await unitOfWork.SaveChangesAsync(ct); events.Publish(game.Id); }
    }

    // ---- Reading ----

    /// <summary>
    /// The game as the viewer sees it. Looking at a game also settles a clock that has run out, so a player whose time is gone
    /// loses even if the opponent never touches the board.
    /// </summary>
    public async Task<ChessGameView> GetAsync(UserId viewer, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(viewer, gameId, ct);
        var now = clock.GetUtcNow();
        var changed = game.ExpireInviteIfOld(now) || game.FlagIfExpired(now);
        if (changed)
        {
            if (game.IsFinished) await FinishedAsync(game, ct);
            else { await unitOfWork.SaveChangesAsync(ct); events.Publish(game.Id); }
        }
        return await ViewAsync(game, viewer, now, ct);
    }

    public async Task<ChessOverview> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var all = await games.ListForUserAsync(me, FinishedShown, ct);
        var settled = false;
        foreach (var g in all)
        {
            if (g.ExpireInviteIfOld(now)) { settled = true; events.Publish(g.Id); }
            else if (g.FlagIfExpired(now)) { settled = true; events.Publish(g.Id); await NotifyFinishedAsync(g, ct); }
        }
        if (settled) await unitOfWork.SaveChangesAsync(ct);

        var opponents = (await users.GetManyAsync(all.Select(g => g.OpponentOf(me)).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        ChessListItem Item(ChessGame g) => new(g.Id, UserSummary.From(opponents[g.OpponentOf(me)], now), hub.IsOnline(g.OpponentOf(me)),
            g.IsWhite(me), g.Status, g.TimeControl.Label, g.TimeControl.IsLive, g.Turn == me, g.ChallengerId == me,
            g.IsFinished ? ResultText(g, me) : null, g.UpdatedAt);

        var visible = all.Where(g => opponents.ContainsKey(g.OpponentOf(me))).ToList();
        return new ChessOverview(
            visible.Where(g => g.Status == ChessGameStatus.Invited && g.ChallengerId != me).Select(Item).ToList(),
            visible.Where(g => g.Status == ChessGameStatus.Invited && g.ChallengerId == me).Select(Item).ToList(),
            visible.Where(g => g.Status == ChessGameStatus.Active).Select(Item).OrderByDescending(i => i.MyTurn).ThenByDescending(i => i.UpdatedAt).ToList(),
            visible.Where(g => g.Status == ChessGameStatus.Finished).Select(Item).OrderByDescending(i => i.UpdatedAt).ToList());
    }

    /// <summary>The user's friends who can be challenged (not blocked), with whoever is online first.</summary>
    public async Task<IReadOnlyList<(UserSummary Friend, bool Online)>> ListFriendsAsync(UserId me, CancellationToken ct = default)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Where(f => !blocked.Contains(f)).ToList();
        var now = clock.GetUtcNow();
        return (await users.GetManyAsync(ids, ct))
            .Select(u => (Friend: UserSummary.From(u, now), Online: hub.IsOnline(u.Id)))
            .OrderByDescending(x => x.Online).ThenBy(x => x.Friend.DisplayName).ToList();
    }

    /// <summary>The viewer and their friends ranked by chess rating. People who have not played yet come last.</summary>
    public async Task<IReadOnlyList<ChessStandingRow>> GetStandingsAsync(UserId me, CancellationToken ct = default)
    {
        var table = ChessRating.Calculate(await games.ListFinishedAsync(ct));
        var friends = await ListFriendsAsync(me, ct);
        var now = clock.GetUtcNow();
        var self = await users.GetAsync(me, ct);

        var rows = friends.Select(x => new ChessStandingRow(x.Friend, false, x.Online, table.GetValueOrDefault(x.Friend.Id, ChessRating.Unrated(x.Friend.Id)))).ToList();
        if (self is not null) rows.Add(new ChessStandingRow(UserSummary.From(self, now), true, true, table.GetValueOrDefault(me, ChessRating.Unrated(me))));
        return rows.OrderByDescending(r => r.Standing.Games > 0).ThenByDescending(r => r.Standing.Rating).ThenBy(r => r.User.DisplayName).ToList();
    }

    /// <summary>Games waiting for the viewer: invitations and games where it is their turn. For a badge.</summary>
    public async Task<int> CountWaitingAsync(UserId me, CancellationToken ct = default)
    {
        var overview = await ListAsync(me, ct);
        return overview.Invitations.Count + overview.Playing.Count(g => g.MyTurn);
    }

    // ---- Background sweep ----

    /// <summary>Called every minute: ends games where a clock has run out and clears old invitations, even if nobody is watching.</summary>
    public async Task SweepAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        foreach (var game in await games.ListOpenAsync(ct))
        {
            if (game.ExpireInviteIfOld(now)) { await unitOfWork.SaveChangesAsync(ct); events.Publish(game.Id); }
            else if (game.FlagIfExpired(now)) await FinishedAsync(game, ct);
        }
    }

    // ---- Helpers ----

    private async Task<ChessGame> LoadAsync(UserId me, Guid gameId, CancellationToken ct)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new DomainException("Det partiet hittar vi inte.");
        if (!game.Involves(me)) throw new DomainException("Du är inte med i det här partiet.");
        return game;
    }

    private async Task FinishedAsync(ChessGame game, CancellationToken ct)
    {
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
        await NotifyFinishedAsync(game, ct);
    }

    private async Task NotifyFinishedAsync(ChessGame game, CancellationToken ct)
    {
        foreach (var player in new[] { game.WhiteId, game.BlackId })
        {
            var other = await NameAsync(game.OpponentOf(player), ct);
            await notifications.NotifyAsync(player, NotificationKind.System, $"Schack mot {other}: {ResultText(game, player)}",
                game.WrittenMoves().Count == 0 ? "" : $"{game.WrittenMoves().Count} drag.", $"/chess/{game.Id}", ct);
        }
    }

    private async Task<string> NameAsync(UserId id, CancellationToken ct) => (await users.GetAsync(id, ct))?.DisplayName ?? "Någon";

    /// <summary>For example "du vann (schackmatt)" or "remi (patt)".</summary>
    public static string ResultText(ChessGame game, UserId viewer)
    {
        var how = game.End switch
        {
            ChessEnd.Checkmate => "schackmatt",
            ChessEnd.Resignation => "uppgivet",
            ChessEnd.Timeout => "tiden tog slut",
            ChessEnd.Stalemate => "patt",
            ChessEnd.InsufficientMaterial => "för lite material",
            ChessEnd.FiftyMoves => "femtiodragsregeln",
            ChessEnd.Repetition => "samma ställning tre gånger",
            ChessEnd.Agreement => "överenskommet",
            _ => "",
        };
        var score = game.ScoreFor(viewer);
        var what = score switch { 1 => "du vann", 0 => "du förlorade", _ => "remi" };
        return how.Length == 0 ? what : $"{what} ({how})";
    }

    private async Task<ChessGameView> ViewAsync(ChessGame game, UserId viewer, DateTimeOffset now, CancellationToken ct)
    {
        var people = (await users.GetManyAsync([game.WhiteId, game.BlackId], ct)).ToDictionary(u => u.Id);
        var standings = ChessRating.Calculate(await games.ListFinishedAsync(ct));
        ChessPlayer Player(UserId id) => new(
            people.TryGetValue(id, out var u) ? UserSummary.From(u, now) : new UserSummary(id, "Okänd"),
            game.IsWhite(id), id == viewer, id == viewer || hub.IsOnline(id), game.RemainingMs(game.IsWhite(id), now),
            standings.GetValueOrDefault(id, ChessRating.Unrated(id)));

        var position = game.Position;
        var moves = game.MoveList;
        var myTurn = game.Turn == viewer;
        var legal = myTurn ? position.LegalMoves().Select(m => m.Uci).ToList() : [];
        return new ChessGameView(game.Id, game.Status, game.Result, game.Fen, game.WrittenMoves(), moves.Count == 0 ? null : moves[^1],
            game.IsWhite(viewer), myTurn, game.Status == ChessGameStatus.Active && position.InCheck(), legal,
            Player(game.WhiteId), Player(game.BlackId), game.TimeControl, game.ChallengerId == viewer, game.InviteExpiresAt,
            game.DrawOfferedBy == viewer, game.DrawOfferedBy is { } by && by != viewer,
            game.IsFinished ? ResultText(game, viewer) : null, now);
    }
}
