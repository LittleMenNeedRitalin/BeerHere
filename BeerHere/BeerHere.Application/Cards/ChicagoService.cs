using System.Collections.Concurrent;
using BeerHere.Application.Chess;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Cards;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Cards;

public sealed record ChicagoLobbyPlayer(UserSummary User, bool Joined, bool IsHost);

/// <summary>One seat at the table, as seen by whoever looks. The cards of others are only counted, and what they chose to announce is hidden until the tricks begin.</summary>
public sealed record ChicagoSeatView(
    UserSummary User, int Seat, int Score, int Cards, bool Exchanged, bool Decided, bool? Chicago, int TricksWon, bool IsDealer, bool IsTurn, string? Played, bool IsMe, string? OpenCard = null);

public sealed record ChicagoLogLine(string Name, int Points, string Text);

public sealed record ChicagoLastTrick(int WinnerSeat, IReadOnlyList<string?> Cards);

public sealed record ChicagoTableView(
    Guid Id, ChicagoTableStatus Status, UserSummary Host, bool IAmHost, bool IAmInvited, bool IJoined, IReadOnlyList<ChicagoLobbyPlayer> Lobby,
    ChicagoPhase? Phase, int Round, int ExchangeNo, int TrickNo, int DeckLeft, IReadOnlyList<ChicagoSeatView> Seats, int MySeat,
    IReadOnlyList<string> MyHand, IReadOnlyList<string> Legal, bool MyTurn, bool CanExchange, bool CanAnnounce,
    ChicagoLastTrick? LastTrick, IReadOnlyList<ChicagoLogLine> RoundLog, int? WinnerSeat, bool BuyStop = false, bool CanSayChicago = true);

/// <summary>Chicago online: a host asks friends to a table, and each plays from their own phone. The game is saved after every move.</summary>
public sealed class ChicagoService(
    IChicagoTableRepository tables,
    IUserRepository users,
    IFriendshipRepository friendships,
    NotificationService notifications,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private static string Link(Guid id) => "/chicago/" + id;

    private async Task<T> OneMoveAtATimeAsync<T>(Guid tableId, Func<Task<T>> action, CancellationToken ct)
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
        var table = ChicagoTable.Open(me, friendIds, clock.GetUtcNow());
        await tables.AddAsync(table, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var host = await users.GetAsync(me, ct);
        await notifications.NotifyManyAsync(table.Invited.Where(u => u != me), NotificationKind.System, $"{host?.DisplayName} bjuder in till Chicago 🃏",
            "Först till 52 poäng. Svara om du vill vara med.", Link(table.Id), ct);
        return table.Id;
    }

    private async Task<ChicagoTable> GetTableAsync(Guid id, CancellationToken ct) =>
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

    public Task StartAsync(UserId me, Guid id, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        table.Start(me, Random.Shared, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        await NotifyAsync(table, table.Joined.Where(u => u != me), "Chicago börjar 🃏", "Byt kort och säg Chicago om du vågar.", ct);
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

    public Task ExchangeAsync(UserId me, Guid id, IReadOnlyCollection<string> discards, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) => g.Exchange(seat, discards, Random.Shared), ct);

    public Task AnnounceAsync(UserId me, Guid id, bool chicago, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) => g.Announce(seat, chicago), ct);

    public Task PlayAsync(UserId me, Guid id, string card, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) => g.Play(seat, card), ct);

    public Task NextRoundAsync(UserId me, Guid id, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, _) => g.NextRound(Random.Shared), ct);

    private Task MoveAsync(UserId me, Guid id, Action<ChicagoGame, int> move, CancellationToken ct) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        if (table.Status != ChicagoTableStatus.Playing) throw new DomainException("Spelet pågår inte.");
        var game = table.Game();
        var seat = game.SeatOf(me.Value);
        if (seat < 0) throw new DomainException("Du är inte med i det här spelet.");

        var (phase, round, turn) = (game.Phase, game.Round, game.Turn);
        move(game, seat);
        table.Save(game, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);

        // somebody who is not looking is told when it is their turn, a new round begins, or the game is over
        if (game.Phase == ChicagoPhase.Play && (game.Turn != turn || phase != ChicagoPhase.Play))
            await NotifyAsync(table, [new UserId(game.Players[game.Turn])], "Din tur i Chicago 🃏", "Spela ett kort.", ct);
        else if (game.Phase == ChicagoPhase.Exchange && round != game.Round)
            await NotifyAsync(table, table.Joined.Where(u => u != me), "Ny runda i Chicago 🃏", "Byt kort.", ct);
        else if (game.Phase == ChicagoPhase.Finished)
        {
            var winner = (await users.GetAsync(new UserId(game.Players[game.WinnerSeat!.Value]), ct))?.DisplayName;
            await NotifyAsync(table, table.Joined.Where(u => u != me), "Chicago är avgjort 🃏", $"{winner} vann.", ct);
        }
        return true;
    }, ct);

    private async Task NotifyAsync(ChicagoTable table, IEnumerable<UserId> to, string title, string body, CancellationToken ct)
    {
        var away = to.Where(u => !hub.IsViewing(u)).ToList();   // somebody already looking at the table does not need a message
        if (away.Count > 0) await notifications.NotifyManyAsync(away, NotificationKind.System, title, body, Link(table.Id), ct, TimeSpan.FromSeconds(20));
    }

    // ---- What the page shows ----

    public async Task<ChicagoTableView> GetAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var table = await GetTableAsync(id, ct);
        if (!table.Involves(me)) throw new DomainException("Du är inte med i det här bordet.");
        var now = clock.GetUtcNow();
        if (table.IsExpired(now)) { table.Cancel(table.HostId, now); await unitOfWork.SaveChangesAsync(ct); }

        var people = (await users.GetManyAsync(table.Invited.ToList(), ct)).ToDictionary(u => u.Id);
        UserSummary Who(UserId u) => people.TryGetValue(u, out var p) ? UserSummary.From(p, now) : UserSummary.Unknown(u);

        var lobby = table.Invited.Select(u => new ChicagoLobbyPlayer(Who(u), table.Joined.Contains(u), u == table.HostId)).ToList();
        if (table.GameJson is null)
            return new ChicagoTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, true, table.Joined.Contains(me), lobby, null, 0, 1, 0, 0, [], -1, [], [], false, false, false, null, [], null);

        var game = table.Game();
        var mySeat = game.SeatOf(me.Value);
        var seats = Enumerable.Range(0, game.Count).Select(s => new ChicagoSeatView(
            Who(new UserId(game.Players[s])), s, game.Scores[s], game.Hands[s].Count, game.Exchanged[s], game.Announced[s] != -1,
            game.Phase is ChicagoPhase.Play or ChicagoPhase.RoundOver or ChicagoPhase.Finished ? game.Announced[s] == 1 : null,   // what was announced is a secret until the tricks begin
            game.TricksWon[s], s == game.Dealer, game.Phase == ChicagoPhase.Play && s == game.Turn, game.Trick[s], s == mySeat,
            game.Phase is ChicagoPhase.Exchange or ChicagoPhase.Announce && s < game.OpenCards.Count ? game.OpenCards[s] : null)).ToList();

        var log = game.RoundLog.Select(l => l.Split('|')).Select(p => new ChicagoLogLine(seats[int.Parse(p[0][1..])].User.DisplayName, int.Parse(p[1]), p[2])).ToList();
        ChicagoLastTrick? last = null;
        if (game.LastTrick is { } lt) { var parts = lt.Split(':'); last = new ChicagoLastTrick(int.Parse(parts[0]), parts[1].Split(',').Select(c => c.Length == 0 ? null : c).ToList()); }

        return new ChicagoTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, true, true, lobby, game.Phase, game.Round, game.ExchangeNo, game.TrickNo, game.Deck.Count, seats, mySeat,
            mySeat >= 0 ? game.Hands[mySeat] : [], mySeat >= 0 ? game.LegalCards(mySeat) : [], game.Phase == ChicagoPhase.Play && mySeat == game.Turn,
            game.Phase == ChicagoPhase.Exchange && mySeat >= 0 && !game.Exchanged[mySeat], game.Phase == ChicagoPhase.Announce && mySeat >= 0 && game.Announced[mySeat] == -1,
            last, log, game.WinnerSeat, mySeat >= 0 && game.IsBuyStop(mySeat), mySeat >= 0 && game.MayAnnounceChicago(mySeat));
    }

    /// <summary>The user's tables that are still going, and the invitations they have not answered.</summary>
    public async Task<IReadOnlyList<ChicagoTableView>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var mine = (await tables.ListForUserAsync(me, 20, ct)).Where(t => t.Status is ChicagoTableStatus.Lobby or ChicagoTableStatus.Playing && !t.IsExpired(now)).ToList();
        var views = new List<ChicagoTableView>();
        foreach (var t in mine) views.Add(await GetAsync(me, t.Id, ct));
        return views;
    }
}
