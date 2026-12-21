using System.Collections.Concurrent;
using BeerHere.Application.Chess;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Hitster;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Hitster;

public sealed record HitsterLobbyPlayer(UserSummary User, bool Joined, bool IsHost);

/// <summary>A song that has been shown (its year is known to everyone).</summary>
public sealed record HitsterSongView(string Artist, string Title, int Year);

public sealed record HitsterSeatView(UserSummary User, int Seat, int Tokens, IReadOnlyList<HitsterSongView> Timeline, bool IsTurn, bool IsDj, bool IsMe, bool Answered);

public sealed record HitsterChallengeView(int Seat, int Slot);

public sealed record HitsterResultView(HitsterSongView Song, int ActiveSeat, int PlacedSlot, bool ActiveCorrect, int? WinnerSeat, bool BonusToken, IReadOnlyList<HitsterChallengeView> Challenges);

/// <summary>What the person who plays the music needs: the Spotify track, or (when it has none) what to search for.</summary>
public sealed record HitsterDjTrack(string? SpotifyId, string? SearchFor);

public sealed record HitsterTableView(
    Guid Id, HitsterTableStatus Status, UserSummary Host, bool IAmHost, bool IJoined, IReadOnlyList<HitsterLobbyPlayer> Lobby,
    HitsterPhase? Phase, IReadOnlyList<HitsterSeatView> Seats, int MySeat, int TurnSeat, int DjSeat, bool IAmDj, int? PlacedSlot,
    IReadOnlyList<HitsterChallengeView> Challenges, bool CanPlace, bool CanSkip, bool CanBuy, bool CanChallenge, bool CanClose, int DeckLeft,
    HitsterResultView? Last, int? WinnerSeat, HitsterDjTrack? DjTrack, int LinkedSongs, int AllSongs);

/// <summary>Merging the built-in list of songs with what the admin has added.</summary>
public static class HitsterLibrary
{
    public static IReadOnlyList<HitsterCard> Cards(IReadOnlyList<HitsterTrack> tracks)
    {
        var byKey = tracks.ToDictionary(t => t.Key);
        var cards = HitsterCatalog.All.Select(s => new HitsterCard(s.Key, s.Artist, s.Title, s.Year, byKey.TryGetValue(s.Key, out var t) ? t.SpotifyId : null)).ToList();
        cards.AddRange(tracks.Where(t => t.Custom).Select(t => new HitsterCard(t.Key, t.Artist, t.Title, t.Year, t.SpotifyId)));
        return cards;
    }
}

/// <summary>Hitster online: a host asks friends to a game, and each plays from their own phone while one phone plays the music. The game is saved after every move.</summary>
public sealed class HitsterService(
    IHitsterTableRepository tables,
    IHitsterTrackRepository tracks,
    IUserRepository users,
    IFriendshipRepository friendships,
    NotificationService notifications,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>The most songs in one game: ten per player is the most that can be won, and some are lost or skipped.</summary>
    public const int MaxDeck = 160;

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private static string Link(Guid id) => "/hitster/" + id;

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
        var table = HitsterTable.Open(me, friendIds, clock.GetUtcNow());
        await tables.AddAsync(table, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var host = await users.GetAsync(me, ct);
        await notifications.NotifyManyAsync(table.Invited.Where(u => u != me), NotificationKind.System, $"{host?.DisplayName} bjuder in till Hitster 🎧",
            "Bygg en tidslinje av låtar. Först till tio vinner. Svara om du vill vara med.", Link(table.Id), ct);
        return table.Id;
    }

    private async Task<HitsterTable> GetTableAsync(Guid id, CancellationToken ct) =>
        await tables.GetAsync(id, ct) ?? throw new DomainException("Vi hittar inte spelet.");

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
        if (!table.Involves(me)) throw new DomainException("Du är inte med i det här spelet.");
        table.Leave(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        return true;
    }, ct);

    /// <summary>The songs a game can use: the ones with a Spotify link, or all of them (then the person who plays the music searches for each by hand).</summary>
    private async Task<IReadOnlyList<HitsterCard>> PoolAsync(bool includeUnlinked, CancellationToken ct)
    {
        var all = HitsterLibrary.Cards(await tracks.ListAsync(ct));
        return includeUnlinked ? all : all.Where(c => c.SpotifyId is not null).ToList();
    }

    public Task StartAsync(UserId me, Guid id, bool includeUnlinked, CancellationToken ct = default) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        var pool = await PoolAsync(includeUnlinked, ct);
        var players = table.Joined.Count;
        var needed = players * (HitsterGame.CardsToWin - 1) + 5;
        if (pool.Count < needed)
            throw new DomainException(includeUnlinked
                ? "Det finns för få låtar för så många spelare."
                : $"Det finns bara {pool.Count} låtar med länk, och {needed} behövs. Välj att spela alla låtar, eller be en admin lägga till länkar.");
        var deck = pool.OrderBy(_ => Random.Shared.Next()).Take(MaxDeck).ToList();
        table.Start(me, deck, Random.Shared, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);
        await NotifyAsync(table, table.Joined.Where(u => u != me), "Hitster börjar 🎧", "Placera låten på din tidslinje.", ct);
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

    public Task PlaceAsync(UserId me, Guid id, int slot, string? artistGuess, string? titleGuess, CancellationToken ct = default) =>
        MoveAsync(me, id, (g, seat) =>
        {
            var current = g.Current!;
            var bonus = HitsterGuess.Matches(artistGuess, current.Artist) && HitsterGuess.Matches(titleGuess, current.Title);   // both have to be named for the token
            g.Place(seat, slot, bonus);
        }, ct);

    public Task SkipAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Skip(seat), ct);
    public Task BuyAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Buy(seat), ct);
    public Task ChallengeAsync(UserId me, Guid id, int slot, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Challenge(seat, slot), ct);
    public Task PassAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.Pass(seat), ct);
    public Task CloseChallengesAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.CloseChallenges(seat), ct);
    public Task NextAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, _) => g.Next(), ct);
    public Task TakeMusicAsync(UserId me, Guid id, CancellationToken ct = default) => MoveAsync(me, id, (g, seat) => g.SetDj(seat), ct);

    private Task MoveAsync(UserId me, Guid id, Action<HitsterGame, int> move, CancellationToken ct) => OneMoveAtATimeAsync(id, async () =>
    {
        var table = await GetTableAsync(id, ct);
        if (table.Status != HitsterTableStatus.Playing) throw new DomainException("Spelet pågår inte.");
        var game = table.Game();
        var seat = game.SeatOf(me.Value);
        if (seat < 0) throw new DomainException("Du är inte med i det här spelet.");

        var (phase, turn) = (game.Phase, game.Turn);
        move(game, seat);
        table.Save(game, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(id);

        // somebody who is not looking is told when they can challenge, when it is their turn, and when the game is over
        if (game.Phase == HitsterPhase.Challenge && phase != HitsterPhase.Challenge)
            await NotifyAsync(table, Enumerable.Range(0, game.Count).Where(s => game.CanChallenge(s)).Select(s => new UserId(game.Players[s])), "Utmana i Hitster 🎧", "Är låten rätt placerad?", ct);
        else if (game.Phase == HitsterPhase.Place && game.Turn != turn)
            await NotifyAsync(table, [new UserId(game.Players[game.Turn])], "Din tur i Hitster 🎧", "Placera låten på din tidslinje.", ct);
        else if (game.Phase == HitsterPhase.Finished && phase != HitsterPhase.Finished && game.WinnerSeat is { } ws)
        {
            var winner = (await users.GetAsync(new UserId(game.Players[ws]), ct))?.DisplayName;
            await NotifyAsync(table, table.Joined.Where(u => u != me), "Hitster är avgjort 🎧", $"{winner} vann.", ct);
        }
        return true;
    }, ct);

    private async Task NotifyAsync(HitsterTable table, IEnumerable<UserId> to, string title, string body, CancellationToken ct)
    {
        var away = to.Where(u => !hub.IsViewing(u)).ToList();   // somebody already looking at the game does not need a message
        if (away.Count > 0) await notifications.NotifyManyAsync(away, NotificationKind.System, title, body, Link(table.Id), ct, TimeSpan.FromSeconds(20));
    }

    // ---- What the page shows ----

    public async Task<HitsterTableView> GetAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var table = await GetTableAsync(id, ct);
        if (!table.Involves(me)) throw new DomainException("Du är inte med i det här spelet.");
        var now = clock.GetUtcNow();
        if (table.IsExpired(now)) { table.Cancel(table.HostId, now); await unitOfWork.SaveChangesAsync(ct); }

        var people = (await users.GetManyAsync(table.Invited.ToList(), ct)).ToDictionary(u => u.Id);
        UserSummary Who(UserId u) => people.TryGetValue(u, out var p) ? UserSummary.From(p, now) : UserSummary.Unknown(u);

        var all = HitsterLibrary.Cards(await tracks.ListAsync(ct));
        var linked = all.Count(c => c.SpotifyId is not null);
        var lobby = table.Invited.Select(u => new HitsterLobbyPlayer(Who(u), table.Joined.Contains(u), u == table.HostId)).ToList();
        if (table.GameJson is null)
            return new HitsterTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, table.Joined.Contains(me), lobby, null, [], -1, -1, -1, false, null, [], false, false, false, false, false, 0, null, null, null, linked, all.Count);

        var game = table.Game();
        var mySeat = game.SeatOf(me.Value);
        static HitsterSongView Show(HitsterCard c) => new(c.Artist, c.Title, c.Year);
        var seats = Enumerable.Range(0, game.Count).Select(s => new HitsterSeatView(
            Who(new UserId(game.Players[s])), s, game.Tokens[s], game.Timelines[s].Select(Show).ToList(),
            game.Phase != HitsterPhase.Finished && s == game.Turn, s == game.DjSeat, s == mySeat, game.Decided(s))).ToList();

        var challenges = game.Challenges.Select(c => new HitsterChallengeView(c.Seat, c.Slot)).ToList();
        HitsterResultView? last = game.Last is { } l
            ? new HitsterResultView(Show(l.Card), l.ActiveSeat, l.PlacedSlot, l.ActiveCorrect, l.WinnerSeat, l.BonusToken, l.Challenges.Select(c => new HitsterChallengeView(c.Seat, c.Slot)).ToList())
            : null;

        // only the one who plays the music gets to know which song it is (the year and the name stay hidden from the others until it is shown)
        HitsterDjTrack? dj = mySeat == game.DjSeat && game.Current is { } cur && game.Phase is not HitsterPhase.Finished
            ? new HitsterDjTrack(cur.SpotifyId, cur.SpotifyId is null ? $"{cur.Artist} {cur.Title}" : null)
            : null;

        var myTurn = game.Phase == HitsterPhase.Place && mySeat == game.Turn;
        return new HitsterTableView(table.Id, table.Status, Who(table.HostId), table.HostId == me, true, lobby, game.Phase, seats, mySeat, game.Turn, game.DjSeat, mySeat == game.DjSeat,
            game.PlacedSlot, challenges, myTurn, myTurn && mySeat >= 0 && game.Tokens[mySeat] >= 1, myTurn && game.Tokens[mySeat] >= HitsterGame.BuyCost && game.Deck.Count > 0,
            mySeat >= 0 && game.CanChallenge(mySeat), game.Phase == HitsterPhase.Challenge && mySeat >= 0 && (mySeat == game.Turn || mySeat == game.DjSeat), game.Deck.Count,
            last, game.WinnerSeat, dj, linked, all.Count);
    }

    /// <summary>The user's games that are still going, and the invitations they have not answered.</summary>
    public async Task<IReadOnlyList<HitsterTableView>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var mine = (await tables.ListForUserAsync(me, 20, ct)).Where(t => t.Status is HitsterTableStatus.Lobby or HitsterTableStatus.Playing && !t.IsExpired(now)).ToList();
        var views = new List<HitsterTableView>();
        foreach (var t in mine) views.Add(await GetAsync(me, t.Id, ct));
        return views;
    }
}
