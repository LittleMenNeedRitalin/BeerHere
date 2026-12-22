using System.Collections.Concurrent;
using BeerHere.Application.Chess;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Trivia;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Trivia;

public sealed record TriviaLobbyPlayer(UserSummary User, bool Joined, bool IsHost);

public sealed record TriviaSeatView(UserSummary User, int Seat, int Position, int Wedges, int WedgeCount, bool IsTurn, bool IsMe);

/// <summary>The question on the table. The right answer is not part of it: it is only shown once somebody has answered.</summary>
public sealed record TriviaQuestionView(int Category, string Text, IReadOnlyList<string> Options, bool Final);

public sealed record TriviaLogLine(int Seat, string Name, string Text);

public sealed record TriviaLastView(int Seat, int Category, string Question, string Chosen, string Right, bool WasRight, bool GotWedge, bool Final);

public sealed record TriviaTableView(
    Guid Id, TriviaTableStatus Status, UserSummary Host, bool IAmHost, bool IJoined, IReadOnlyList<TriviaLobbyPlayer> Lobby,
    TriviaPhase? Phase, IReadOnlyList<TriviaSeatView> Seats, int MySeat, int Turn, int Dice, int Forward, int Back,
    TriviaQuestionView? Question, TriviaLastView? Last, int? WinnerSeat, int Chooser, IReadOnlyList<TriviaLogLine> Log, int Level = -1);

/// <summary>Trivia online: a host asks friends to a table and everybody plays from their own phone. The game is saved after every move.</summary>
public sealed class TriviaService(
    ITriviaTableRepository tables,
    IUserRepository users,
    IFriendshipRepository friendships,
    NotificationService notifications,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>How many of the latest games two people had together whose questions are the last to come back.</summary>
    public const int RecentGames = 10;

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private static string Link(Guid id) => "/trivia/" + id;

    private static async Task<T> OneMoveAtATimeAsync<T>(Guid tableId, Func<Task<T>> action, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(tableId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await action(); }
        finally { gate.Release(); }
    }

    public async Task<Guid> CreateAsync(UserId me, IReadOnlyCollection<UserId> friendIds, CancellationToken ct = default)
    {
        var friends = await friendships.ListFriendIdsAsync(me, ct);
        if (friendIds.Any(f => !friends.Contains(f))) throw new DomainException("Du kan bara bjuda in dina vänner.");
        var table = TriviaTable.Open(me, friendIds, clock.GetUtcNow());
        await tables.AddAsync(table, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var host = await users.GetAsync(me, ct);
        await notifications.NotifyManyAsync(table.Invited.Where(u => u != me), NotificationKind.System, $"{host?.DisplayName} bjuder in till Trivia 🥧",
            "Samla alla sex bitar. Svara om du vill vara med.", Link(table.Id), ct);
        return table.Id;
    }

    private async Task<TriviaTable> GetTableAsync(Guid id, CancellationToken ct) =>
        await tables.GetAsync(id, ct) ?? throw new DomainException("Vi hittar inte bordet.");

    public Task JoinAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        table.Join(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        return true;
    }, ct);

    public Task LeaveAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        if (!table.Involves(me)) throw new DomainException("Du är inte med i det här bordet.");
        table.Leave(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        return true;
    }, ct);

    /// <param name="level">0 easy, 1 medium, 2 hard, -1 mixed.</param>
    public Task StartAsync(UserId me, Guid id, int level = -1, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        // Two people who have played together never get the same questions again: everything asked at any earlier table
        // that had at least two of them is left out, however long ago it was.
        // When a category runs out of unseen questions, the ones from the last ten games together are the last to come back.
        var players = table.Joined.ToHashSet();
        var shared = new Dictionary<Guid, TriviaTable>();
        foreach (var player in players)
            foreach (var old in await tables.ListForUserAsync(player, 2000, ct))
                if (old.Id != table.Id && old.GameJson is not null && old.Joined.Count(players.Contains) >= 2) shared[old.Id] = old;
        var seen = shared.Values.SelectMany(t => t.SeenQuestions()).ToHashSet();
        var recent = shared.Values.OrderByDescending(t => t.UpdatedAt).Take(RecentGames).SelectMany(t => t.SeenQuestions()).ToHashSet();
        table.Start(me, Random.Shared, clock.GetUtcNow(), level, seen, recent);
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
                await NotifyAsync(table, table.Joined.Where(u => u != me), "Trivia börjar 🥧", "Kasta tärningen när det är din tur.", ct);
        return true;
    }, ct);

    public Task CancelAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        table.Cancel(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        return true;
    }, ct);

    // ---- The moves ----

    public Task RollAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Roll(seat, Random.Shared), ct);

    public Task StepAsync(UserId me, Guid id, bool forward, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Move(seat, forward, Random.Shared), ct);

    public Task PickCategoryAsync(UserId me, Guid id, TriviaCategory category, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) => g.PickCategory(seat, category, Random.Shared), ct);

    public Task AnswerAsync(UserId me, Guid id, int choice, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Answer(seat, choice), ct);

    private Task MoveAsync(UserId me, Guid id, Action<TriviaGame, int> move, CancellationToken ct) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        if (table.Status != TriviaTableStatus.Playing) throw new DomainException("Spelet pågår inte.");
        var game = table.Game();
        var seat = game.SeatOf(me.Value);
        if (seat < 0) throw new DomainException("Du är inte med i det här spelet.");

        var (turn, phase) = (game.Turn, game.Phase);
        move(game, seat);
        table.Save(game, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);

        // somebody who is not looking is told when it is their turn, when they are to pick the last question, or when it is over
        if (game.Phase == TriviaPhase.Finished)
        {
            var winner = (await users.GetAsync(new UserId(game.Players[game.WinnerSeat!.Value]), ct))?.DisplayName;
            await NotifyAsync(table, table.Joined.Where(u => u != me), "Trivia är avgjort 🥧", $"{winner} vann.", ct);
        }
        else if (game.Phase == TriviaPhase.FinalPick)
            await NotifyAsync(table, [new UserId(game.Players[game.Chooser])], "Välj sista frågan 🥧", "Någon har alla sex bitar. Välj en kategori åt hen.", ct);
        else if (game.Turn != turn)
            await NotifyAsync(table, [new UserId(game.Players[game.Turn])], "Din tur i Trivia 🥧", "Kasta tärningen.", ct);
        return true;
    }, ct);

    private async Task NotifyAsync(TriviaTable table, IEnumerable<UserId> to, string title, string body, CancellationToken ct)
    {
        var away = to.Where(u => !hub.IsViewing(u)).ToList();   // somebody already looking at the table does not need a message
        if (away.Count > 0) await notifications.NotifyManyAsync(away, NotificationKind.System, title, body, Link(table.Id), ct, TimeSpan.FromSeconds(20));
    }

    // ---- What the page shows ----

    public async Task<TriviaTableView> GetAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var table = await GetTableAsync(id, ct);
        if (!table.Involves(me)) throw new DomainException("Du är inte med i det här bordet.");
        var now = clock.GetUtcNow();
        if (table.IsExpired(now)) { table.Cancel(table.HostId, now); await unitOfWork.SaveChangesAsync(ct); }

        var people = (await users.GetManyAsync(table.Invited.ToList(), ct)).ToDictionary(u => u.Id);
        UserSummary Who(UserId u) => people.TryGetValue(u, out var p) ? UserSummary.From(p, now) : UserSummary.Unknown(u);

        var lobby = table.Invited.Select(u => new TriviaLobbyPlayer(Who(u), table.Joined.Contains(u), u == table.HostId)).ToList();
        if (table.GameJson is null)
            return new TriviaTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, table.Joined.Contains(me), lobby, null, [], -1, 0, 0, 0, 0, null, null, null, 0, []);

        var game = table.Game();
        var mySeat = game.SeatOf(me.Value);
        var seats = Enumerable.Range(0, game.Count).Select(s => new TriviaSeatView(
            Who(new UserId(game.Players[s])), s, game.Positions[s], game.Wedges[s], game.WedgeCount(s),
            game.Phase != TriviaPhase.Finished && s == game.Turn, s == mySeat)).ToList();

        var (fwd, back) = game.Phase == TriviaPhase.Move ? game.Targets(game.Turn) : (0, 0);
        var question = game.Phase == TriviaPhase.Question ? new TriviaQuestionView(game.Category, game.QuestionText, game.Options, game.Final) : null;
        var last = game.Last is { } l ? new TriviaLastView(l.Seat, l.Category, l.Question, l.Chosen, l.Right, l.WasRight, l.GotWedge, l.Final) : null;
        var log = game.Log.Select(l => l.Split('|', 2)).Select(p => new TriviaLogLine(int.Parse(p[0]), seats[int.Parse(p[0])].User.DisplayName, p[1])).ToList();
        return new TriviaTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, true, lobby, game.Phase, seats, mySeat, game.Turn, game.Dice, fwd, back,
            question, last, game.WinnerSeat, game.Chooser, log, game.Level);
    }

    /// <summary>The user's tables that are still going, and the invitations they have not answered.</summary>
    public async Task<IReadOnlyList<TriviaTableView>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var mine = (await tables.ListForUserAsync(me, 20, ct)).Where(t => t.Status is TriviaTableStatus.Lobby or TriviaTableStatus.Playing && !t.IsExpired(now)).ToList();
        var views = new List<TriviaTableView>();
        foreach (var t in mine) views.Add(await GetAsync(me, t.Id, ct));
        return views;
    }
}
