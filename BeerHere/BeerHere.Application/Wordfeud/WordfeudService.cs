using System.Collections.Concurrent;
using BeerHere.Application.Chess;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Domain.Wordfeud;

namespace BeerHere.Application.Wordfeud;

public sealed record WordfeudMoveView(bool Mine, WordfeudMoveKind Kind, int Score, IReadOnlyList<string> Words, int Tiles);

/// <summary>What would happen if the tiles were laid now: the words and the score, or what is wrong with them.</summary>
public sealed record WordfeudPreview(bool Ok, string? Problem, IReadOnlyList<WordfeudWordScore> Words, int Score, bool Bingo);

public sealed record WordfeudView(
    Guid Id, WordfeudMatchStatus Status, UserSummary Opponent, bool MyTurn, string Cells, string MyRack, int MyScore, int OpponentScore, int TilesInBag,
    IReadOnlyList<int> LastPlaced, IReadOnlyList<WordfeudMoveView> History, bool Finished, bool IWon, bool Draw, string? EndReason, bool CanSwap, bool CanDecline);

public sealed record WordfeudListItem(Guid Id, UserSummary Opponent, bool MyTurn, int MyScore, int OpponentScore, bool Finished, bool IWon, bool Draw, bool IChallenged, bool Fresh, DateTimeOffset UpdatedAt);

/// <summary>Word-building between two friends (like Wordfeud): the whole game is kept after every move, and the other is told when it is their turn.</summary>
public sealed class WordfeudService(
    IWordfeudMatchRepository matches,
    IUserRepository users,
    IFriendshipRepository friendships,
    NotificationService notifications,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    IWordList words,
    TimeProvider clock)
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private static string Link(Guid id) => "/ordspel/" + id;

    private async Task<T> OneMoveAtATimeAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await action(); }
        finally { gate.Release(); }
    }

    private async Task<WordfeudMatch> GetMatchAsync(UserId me, Guid id, CancellationToken ct)
    {
        var match = await matches.GetAsync(id, ct) ?? throw new DomainException("Vi hittar inte partiet.");
        if (!match.Involves(me)) throw new DomainException("Du är inte med i det här partiet.");
        return match;
    }

    public async Task<Guid> ChallengeAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        if (!(await friendships.ListFriendIdsAsync(me, ct)).Contains(friend)) throw new DomainException("Du kan bara spela mot dina vänner.");
        var match = WordfeudMatch.Open(me, friend, Random.Shared, clock.GetUtcNow());
        await matches.AddAsync(match, ct);
        await unitOfWork.SaveChangesAsync(ct);
        var name = (await users.GetAsync(me, ct))?.DisplayName;
        var yourTurn = match.Game().Turn == 1;
        await notifications.NotifyAsync(friend, NotificationKind.System, $"{name} utmanar dig i Ordspel 🔤",
            yourTurn ? "Du börjar. Lägg ett ord över stjärnan." : "Din vän börjar. Du får ett meddelande när det är din tur.", Link(match.Id), ct);
        return match.Id;
    }

    public Task DeclineAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var match = await GetMatchAsync(me, id, ct);
        match.Decline(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        return true;
    }, ct);

    // ---- The moves ----

    public Task<WordfeudPlay> PlayAsync(UserId me, Guid id, IReadOnlyList<WordfeudPlacement> placements, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) => g.Play(seat, placements, words), ct);

    public Task PassAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync<object?>(me, id, (g, seat) => { g.Pass(seat); return null; }, ct);
    public Task SwapAsync(UserId me, Guid id, string letters, CancellationToken ct = default) => MoveAsync<object?>(me, id, (g, seat) => { g.Swap(seat, letters); return null; }, ct);
    public Task ResignAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync<object?>(me, id, (g, seat) => { g.Resign(seat); return null; }, ct);

    private Task<T> MoveAsync<T>(UserId me, Guid id, Func<WordfeudGame, int, T> move, CancellationToken ct) => OneMoveAtATimeAsync(id, async () =>
    {
        var match = await GetMatchAsync(me, id, ct);
        if (match.Status != WordfeudMatchStatus.Playing) throw new DomainException("Partiet pågår inte.");
        var game = match.Game();
        var seat = game.SeatOf(me.Value);
        var result = move(game, seat);
        match.Save(game, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);

        var other = match.Opponent(me);
        if (!hub.IsViewing(other))
        {
            var name = (await users.GetAsync(me, ct))?.DisplayName;
            var last = game.History[^1];
            if (game.Finished) await notifications.NotifyAsync(other, NotificationKind.System, "Ordspelet är avgjort 🔤", game.Winner is null ? "Det blev oavgjort." : game.Winner == game.SeatOf(other.Value) ? "Du vann!" : $"{name} vann.", Link(id), ct, TimeSpan.FromSeconds(20));
            else await notifications.NotifyAsync(other, NotificationKind.System, "Din tur i Ordspel 🔤",
                last.Kind == WordfeudMoveKind.Play ? $"{name} la {last.Words.FirstOrDefault()?.ToUpperInvariant()} för {last.Score} poäng." : $"{name} {(last.Kind == WordfeudMoveKind.Swap ? "bytte brickor" : "passade")}.", Link(id), ct, TimeSpan.FromSeconds(20));
        }
        return result;
    }, ct);

    /// <summary>Shows what the tiles would score, without playing them. Mistakes come back as a text, not as an error.</summary>
    public async Task<WordfeudPreview> PreviewAsync(UserId me, Guid id, IReadOnlyList<WordfeudPlacement> placements, CancellationToken ct = default)
    {
        var match = await GetMatchAsync(me, id, ct);
        var game = match.Game();
        try
        {
            var play = game.Evaluate(game.SeatOf(me.Value), placements, words);
            return new WordfeudPreview(true, null, play.Words, play.Score, play.Bingo);
        }
        catch (DomainException ex) { return new WordfeudPreview(false, ex.Message, [], 0, false); }
    }

    /// <summary>Mixes up the order of my tiles (the board and the turn stay as they are).</summary>
    public Task ShuffleAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var match = await GetMatchAsync(me, id, ct);
        if (match.Status != WordfeudMatchStatus.Playing) return false;
        var game = match.Game();
        game.ShuffleRack(game.SeatOf(me.Value));
        match.Save(game, match.UpdatedAt);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }, ct);

    // ---- What the page shows ----

    public async Task<WordfeudView> GetAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var match = await GetMatchAsync(me, id, ct);
        var now = clock.GetUtcNow();
        if (match.IsIdle(now))
        {
            var g = match.Game();
            g.Resign(g.Turn);   // the one who kept the other waiting too long loses
            match.Save(g, now);
            await unitOfWork.SaveChangesAsync(ct);
        }
        var game = match.Game();
        var seat = game.SeatOf(me.Value);
        var other = match.Opponent(me);
        var opponent = await users.GetAsync(other, ct);
        var finished = game.Finished;
        return new WordfeudView(match.Id, match.Status, opponent is null ? UserSummary.Unknown(other) : UserSummary.From(opponent, now),
            !finished && match.Status == WordfeudMatchStatus.Playing && game.Turn == seat, game.Cells, game.Racks[seat], game.Scores[seat], game.Scores[1 - seat], game.Bag.Length,
            game.LastPlaced, game.History.Select(m => new WordfeudMoveView(m.Seat == seat, m.Kind, m.Score, m.Words, m.Tiles)).ToList(),
            finished, finished && game.Winner == seat, finished && game.Winner is null, game.EndReason,
            !finished && game.Turn == seat && game.Bag.Length >= WordfeudBoard.RackSize, match.Status == WordfeudMatchStatus.Playing && me == match.PlayerB && game.History.Count == 0);
    }

    /// <summary>My games: the ones going on first (the ones waiting for me at the top), then the latest that are over.</summary>
    public async Task<IReadOnlyList<WordfeudListItem>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var mine = (await matches.ListForUserAsync(me, 30, ct)).Where(m => m.Status != WordfeudMatchStatus.Cancelled).ToList();
        var people = (await users.GetManyAsync(mine.Select(m => m.Opponent(me)).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        var items = new List<WordfeudListItem>();
        foreach (var m in mine)
        {
            var game = m.Game();
            var seat = game.SeatOf(me.Value);
            var other = m.Opponent(me);
            var opp = people.TryGetValue(other, out var p) ? UserSummary.From(p, now) : UserSummary.Unknown(other);
            var idle = m.IsIdle(now);
            var finished = game.Finished || idle;
            var winner = idle ? 1 - game.Turn : game.Winner;
            items.Add(new WordfeudListItem(m.Id, opp, !finished && game.Turn == seat, game.Scores[seat], game.Scores[1 - seat], finished, finished && winner == seat, finished && winner is null,
                m.PlayerA == me, game.History.Count == 0, m.UpdatedAt));
        }
        return items.OrderBy(i => i.Finished).ThenByDescending(i => i.MyTurn).ThenByDescending(i => i.UpdatedAt).Take(20).ToList();
    }
}
