using BeerHere.Application.Chess;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Chess;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class ChessFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private readonly List<IDisposable> _online = [];

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync()
    {
        foreach (var d in _online) d.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>Pretends the person has the app open (a live connection exists), which a live game requires.</summary>
    private Task GoOnlineAsync(UserId user) => _app.RunAsync(sp =>
    {
        _online.Add(sp.GetRequiredService<IRealtimeHub>().Subscribe(user, _ => Task.CompletedTask));
        return Task.CompletedTask;
    });

    private Task<T> Chess<T>(Func<ChessService, Task<T>> action) => _app.RunAsync(sp => action(sp.GetRequiredService<ChessService>()));
    private Task Chess(Func<ChessService, Task> action) => _app.RunAsync(sp => action(sp.GetRequiredService<ChessService>()));

    private async Task<(UserId Anna, UserId Bosse)> FriendsAsync()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        return (anna, bosse);
    }

    private async Task<Guid> StartedLiveGameAsync(UserId anna, UserId bosse, int minutes = 5)
    {
        await GoOnlineAsync(bosse);
        var id = await Chess(s => s.ChallengeAsync(anna, bosse, TimeControl.Live(minutes), ColorChoice.White));
        await Chess(s => s.AcceptAsync(bosse, id));
        return id;
    }

    [Fact]
    public async Task A_live_game_needs_the_friend_to_be_online_but_a_daily_game_does_not()
    {
        var (anna, bosse) = await FriendsAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.ChallengeAsync(anna, bosse, TimeControl.Live(5), ColorChoice.White)));
        Assert.Contains("online", ex.Message);

        await Chess(s => s.ChallengeAsync(anna, bosse, TimeControl.Daily(24), ColorChoice.White));
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Title.Contains("utmanar dig i schack") && n.Body.Contains("1 dygn per drag"));
    }

    [Fact]
    public async Task Only_friends_can_be_challenged_and_only_one_game_at_a_time_per_pair()
    {
        var (anna, bosse) = await FriendsAsync();
        var stranger = await _app.AddUserAsync("Stina");

        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.ChallengeAsync(anna, stranger, TimeControl.Daily(24), ColorChoice.White)));

        await Chess(s => s.ChallengeAsync(anna, bosse, TimeControl.Daily(24), ColorChoice.White));
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.ChallengeAsync(bosse, anna, TimeControl.Daily(24), ColorChoice.Black)));
    }

    [Fact]
    public async Task A_game_is_played_to_checkmate_and_both_players_are_told()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedLiveGameAsync(anna, bosse);

        await Chess(s => s.PlayAsync(anna, id, "f2f3"));
        await Chess(s => s.PlayAsync(bosse, id, "e7e5"));
        await Chess(s => s.PlayAsync(anna, id, "g2g4"));
        await Chess(s => s.PlayAsync(bosse, id, "d8h4"));

        var view = await Chess(s => s.GetAsync(anna, id));
        Assert.Equal(ChessGameStatus.Finished, view.Status);
        Assert.Equal("du förlorade (schackmatt)", view.ResultText);
        Assert.Equal(["f3", "e5", "g4", "Qh4#"], view.Moves);

        Assert.Contains(await _app.InboxAsync(bosse), n => n.Title == "Schack mot Anna: du vann (schackmatt)");
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title == "Schack mot Bosse: du förlorade (schackmatt)");
    }

    [Fact]
    public async Task Moves_must_come_in_turn_from_the_right_player_and_be_legal()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedLiveGameAsync(anna, bosse);
        var outsider = await _app.AddUserAsync("Olle");

        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.PlayAsync(bosse, id, "e7e5")));    // white starts
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.PlayAsync(anna, id, "e2e5")));     // illegal
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.PlayAsync(outsider, id, "e2e4")));  // not in the game
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.GetAsync(outsider, id)));          // and cannot watch it

        await Chess(s => s.PlayAsync(anna, id, "e2e4"));
        var view = await Chess(s => s.GetAsync(bosse, id));
        Assert.True(view.MyTurn);
        Assert.Contains("e7e5", view.LegalMoves);
        Assert.Equal("e2e4", view.LastMove);
        Assert.Empty((await Chess(s => s.GetAsync(anna, id))).LegalMoves);   // nothing to play for the one waiting
    }

    [Fact]
    public async Task Running_out_of_time_loses_even_if_nobody_touches_the_board()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedLiveGameAsync(anna, bosse, minutes: 1);

        _app.Clock.Advance(TimeSpan.FromMinutes(2));
        await Chess(s => s.SweepAsync());                                  // the background check

        var view = await Chess(s => s.GetAsync(bosse, id));
        Assert.Equal(ChessGameStatus.Finished, view.Status);
        Assert.Equal("du vann (tiden tog slut)", view.ResultText);          // white (Anna) ran out
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title.Contains("tiden tog slut"));
    }

    [Fact]
    public async Task Looking_at_a_game_settles_an_expired_clock_and_a_late_move_is_refused()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedLiveGameAsync(anna, bosse, minutes: 1);

        _app.Clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.PlayAsync(anna, id, "e2e4")));
        Assert.Equal(ChessGameStatus.Finished, (await Chess(s => s.GetAsync(anna, id))).Status);
    }

    [Fact]
    public async Task An_old_invitation_to_a_live_game_expires_and_cannot_be_accepted()
    {
        var (anna, bosse) = await FriendsAsync();
        await GoOnlineAsync(bosse);
        var id = await Chess(s => s.ChallengeAsync(anna, bosse, TimeControl.Live(5), ColorChoice.White));

        _app.Clock.Advance(TimeSpan.FromMinutes(6));
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.AcceptAsync(bosse, id)));
        Assert.Empty((await Chess(s => s.ListAsync(bosse))).Invitations);
    }

    [Fact]
    public async Task Resigning_and_draws_work_and_the_overview_sorts_games()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedLiveGameAsync(anna, bosse);

        var overview = await Chess(s => s.ListAsync(anna));
        Assert.Single(overview.Playing);
        Assert.True(overview.Playing[0].MyTurn);                           // Anna is white
        Assert.Empty(overview.Finished);

        await Chess(s => s.OfferDrawAsync(anna, id));
        Assert.True((await Chess(s => s.GetAsync(bosse, id))).DrawOfferedToMe);
        await Chess(s => s.AnswerDrawAsync(bosse, id, accept: false));
        Assert.False((await Chess(s => s.GetAsync(bosse, id))).DrawOfferedToMe);

        await Chess(s => s.ResignAsync(bosse, id));
        overview = await Chess(s => s.ListAsync(anna));
        Assert.Empty(overview.Playing);
        Assert.Equal("du vann (uppgivet)", Assert.Single(overview.Finished).ResultText);
    }

    [Fact]
    public async Task Invitations_can_be_declined_and_taken_back()
    {
        var (anna, bosse) = await FriendsAsync();
        var daily = TimeControl.Daily(24);

        var first = await Chess(s => s.ChallengeAsync(anna, bosse, daily, ColorChoice.Random));
        Assert.Single((await Chess(s => s.ListAsync(bosse))).Invitations);
        Assert.Single((await Chess(s => s.ListAsync(anna))).Sent);
        await Chess(s => s.DeclineAsync(bosse, first));

        var second = await Chess(s => s.ChallengeAsync(anna, bosse, daily, ColorChoice.White));
        await Assert.ThrowsAsync<DomainException>(() => Chess(s => s.CancelAsync(bosse, second)));   // only the one who challenged
        await Chess(s => s.CancelAsync(anna, second));
        Assert.Empty((await Chess(s => s.ListAsync(bosse))).Invitations);
    }

    [Fact]
    public async Task Playing_chess_gives_elo_and_winning_gives_more()
    {
        var (anna, bosse) = await FriendsAsync();
        async Task<int> Elo(UserId who) => (await _app.RunAsync(sp => sp.GetRequiredService<BeerHere.Application.Stamps.StampService>()
            .GetSummariesAsync(anna, [anna, bosse])))[who].Rating;

        var before = (Anna: await Elo(anna), Bosse: await Elo(bosse));
        var id = await StartedLiveGameAsync(anna, bosse);
        await Chess(s => s.ResignAsync(anna, id));

        Assert.Equal(before.Anna + 3 * 2, await Elo(anna));            // a finished game
        Assert.Equal(before.Bosse + (3 + 5) * 2, await Elo(bosse));    // a finished game and a win
    }

    [Fact]
    public async Task The_friends_ranking_uses_chess_elo_and_puts_players_before_beginners()
    {
        var (anna, bosse) = await FriendsAsync();
        var stina = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(anna, stina);

        var id = await StartedLiveGameAsync(anna, bosse);
        var t = new[] { (anna, "e2e4"), (bosse, "e7e5"), (anna, "g1f3"), (bosse, "b8c6") };
        foreach (var (who, uci) in t) await Chess(s => s.PlayAsync(who, id, uci));
        await Chess(s => s.ResignAsync(bosse, id));                       // Anna wins a game that counts

        var rows = await Chess(s => s.GetStandingsAsync(anna));
        Assert.Equal(3, rows.Count);
        Assert.Equal(anna, rows[0].User.Id);
        Assert.Equal(1216, rows[0].Standing.Rating);
        Assert.Equal(bosse, rows[1].User.Id);
        Assert.Equal(1184, rows[1].Standing.Rating);
        Assert.Equal(0, rows[2].Standing.Games);                          // Stina has not played yet
        Assert.True(rows[0].IsMe);

        var view = await Chess(s => s.GetAsync(bosse, id));
        Assert.Equal(1216, view.Opponent.Standing.Rating);                // shown beside the name in the game
    }
}
