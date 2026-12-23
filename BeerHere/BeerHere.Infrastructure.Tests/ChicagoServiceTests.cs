using BeerHere.Application.Cards;
using BeerHere.Domain.Cards;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class ChicagoServiceTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _anna, _bosse, _cilla, _stranger;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _anna = await _app.AddUserAsync("Anna");
        _bosse = await _app.AddUserAsync("Bosse");
        _cilla = await _app.AddUserAsync("Cilla");
        _stranger = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(_anna, _bosse);
        await _app.BefriendAsync(_anna, _cilla);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Chicago<T>(Func<ChicagoService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ChicagoService>()));
    private Task Chicago(Func<ChicagoService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ChicagoService>()));

    /// <summary>Everyone keeps their cards in all three exchanges.</summary>
    private async Task ExchangeAll(Guid id)
    {
        for (var round = 0; round < ChicagoGame.Exchanges; round++)
            foreach (var who in new[] { _anna, _bosse, _cilla }) await Chicago(s => s.ExchangeAsync(who, id, []));
    }

    private Task GiveScore(Guid id, UserId who, int points) => _app.RunAsync(async sp =>
    {
        var table = (await sp.GetRequiredService<IChicagoTableRepository>().GetAsync(id))!;
        var game = table.Game();
        game.Scores[game.SeatOf(who.Value)] += points;
        table.Save(game, DateTimeOffset.UtcNow);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return 0;
    });

    private async Task<Guid> StartedTable()
    {
        var id = await Chicago(s => s.CreateAsync(_anna, [_bosse, _cilla]));
        await Chicago(s => s.JoinAsync(_bosse, id));
        await Chicago(s => s.JoinAsync(_cilla, id));
        await Chicago(s => s.StartAsync(_anna, id));
        return id;
    }

    [Fact]
    public async Task Only_friends_can_be_asked_and_only_the_asked_can_answer()
    {
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.CreateAsync(_anna, [_stranger])));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.CreateAsync(_anna, [])));

        var id = await Chicago(s => s.CreateAsync(_anna, [_bosse]));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.JoinAsync(_stranger, id)));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.GetAsync(_stranger, id)));
        Assert.Single(await Chicago(s => s.ListAsync(_bosse)));
        Assert.Empty(await Chicago(s => s.ListAsync(_cilla)));
    }

    [Fact]
    public async Task The_host_starts_with_at_least_one_guest_who_said_yes_and_those_who_said_no_are_left_out()
    {
        var id = await Chicago(s => s.CreateAsync(_anna, [_bosse, _cilla]));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.StartAsync(_anna, id)));      // nobody has said yes
        await Chicago(s => s.JoinAsync(_bosse, id));
        await Chicago(s => s.LeaveAsync(_cilla, id));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.StartAsync(_bosse, id)));     // not the host

        await Chicago(s => s.StartAsync(_anna, id));
        var view = await Chicago(s => s.GetAsync(_anna, id));
        Assert.Equal(ChicagoTableStatus.Playing, view.Status);
        Assert.Equal(2, view.Seats.Count);
        Assert.Equal(ChicagoPhase.Exchange, view.Phase);
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.GetAsync(_cilla, id)));       // she left
    }

    [Fact]
    public async Task Everyone_sees_their_own_cards_only_and_who_announced_stays_hidden_until_the_tricks()
    {
        var id = await StartedTable();
        var anna = await Chicago(s => s.GetAsync(_anna, id));
        var bosse = await Chicago(s => s.GetAsync(_bosse, id));

        Assert.Equal(5, anna.MyHand.Count);
        Assert.Equal(5, bosse.MyHand.Count);
        Assert.Empty(anna.MyHand.Intersect(bosse.MyHand));
        Assert.All(anna.Seats, s => Assert.Equal(5, s.Cards));
        Assert.True(anna.CanExchange);

        await Chicago(s => s.ExchangeAsync(_anna, id, anna.MyHand.Take(2).ToList()));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.ExchangeAsync(_anna, id, [])));                   // only once in each exchange
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.ExchangeAsync(_bosse, id, anna.MyHand.Take(1).ToList())));   // somebody else's cards
        await Chicago(s => s.ExchangeAsync(_bosse, id, []));
        await Chicago(s => s.ExchangeAsync(_cilla, id, []));
        Assert.Equal(2, (await Chicago(s => s.GetAsync(_anna, id))).ExchangeNo);                                            // the second of three
        foreach (var who in new[] { _anna, _bosse, _cilla }) await Chicago(s => s.ExchangeAsync(who, id, []));
        foreach (var who in new[] { _anna, _bosse, _cilla }) await Chicago(s => s.ExchangeAsync(who, id, []));

        await GiveScore(id, _anna, ChicagoGame.ChicagoMinScore);
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.AnnounceAsync(_bosse, id, true)));      // not enough points for Chicago
        await Chicago(s => s.AnnounceAsync(_anna, id, true));
        var during = await Chicago(s => s.GetAsync(_bosse, id));
        Assert.Equal(ChicagoPhase.Announce, during.Phase);
        Assert.All(during.Seats, s => Assert.Null(s.Chicago));                                                              // a secret for now
        Assert.Single(during.Seats, s => s.Decided);                                                                        // it is known who has decided, not what

        await Chicago(s => s.AnnounceAsync(_bosse, id, false));
        await Chicago(s => s.AnnounceAsync(_cilla, id, false));
        var playing = await Chicago(s => s.GetAsync(_bosse, id));
        Assert.Equal(ChicagoPhase.Play, playing.Phase);
        Assert.Single(playing.Seats, s => s.Chicago == true);                                                               // out in the open
    }

    [Fact]
    public async Task A_whole_round_can_be_played_through_the_service_and_scores_are_kept()
    {
        var id = await StartedTable();
        await ExchangeAll(id);
        foreach (var who in new[] { _anna, _bosse, _cilla }) await Chicago(s => s.AnnounceAsync(who, id, false));

        var people = new Dictionary<int, UserId>();
        foreach (var u in new[] { _anna, _bosse, _cilla }) people[(await Chicago(s => s.GetAsync(u, id))).MySeat] = u;

        for (var guard = 0; guard < 40; guard++)
        {
            var view = await Chicago(s => s.GetAsync(_anna, id));
            if (view.Phase is not ChicagoPhase.Play) break;
            var turn = view.Seats.Single(s => s.IsTurn).Seat;
            var mine = await Chicago(s => s.GetAsync(people[turn], id));
            Assert.True(mine.MyTurn);
            await Chicago(s => s.PlayAsync(people[turn], id, mine.Legal[0]));
        }

        var end = await Chicago(s => s.GetAsync(_anna, id));
        Assert.True(end.Phase is ChicagoPhase.RoundOver or ChicagoPhase.Finished);
        Assert.Equal(5, end.Seats.Sum(s => s.TricksWon));
        Assert.True(end.Seats.Sum(s => s.Score) >= 5);
        Assert.Contains(end.RoundLog, l => l.Text == "sista sticket");
        Assert.NotNull(end.LastTrick);

        if (end.Phase == ChicagoPhase.RoundOver)
        {
            await Chicago(s => s.NextRoundAsync(_bosse, id));
            var next = await Chicago(s => s.GetAsync(_cilla, id));
            Assert.Equal(ChicagoPhase.Exchange, next.Phase);
            Assert.Equal(2, next.Round);
        }
    }

    [Fact]
    public async Task Only_the_one_whose_turn_it_is_can_play_and_the_host_can_close_the_table()
    {
        var id = await StartedTable();
        await ExchangeAll(id);
        foreach (var who in new[] { _anna, _bosse, _cilla }) await Chicago(s => s.AnnounceAsync(who, id, false));

        var all = new[] { _anna, _bosse, _cilla };
        var views = new List<(UserId User, ChicagoTableView View)>();
        foreach (var u in all) views.Add((u, await Chicago(s => s.GetAsync(u, id))));
        var notTurn = views.First(v => !v.View.MyTurn);
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.PlayAsync(notTurn.User, id, notTurn.View.MyHand[0])));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.PlayAsync(_stranger, id, "S2")));

        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.CancelAsync(_bosse, id)));
        await Chicago(s => s.CancelAsync(_anna, id));
        await Assert.ThrowsAsync<DomainException>(() => Chicago(s => s.PlayAsync(views.First(v => v.View.MyTurn).User, id, views.First(v => v.View.MyTurn).View.Legal[0])));
    }
}
