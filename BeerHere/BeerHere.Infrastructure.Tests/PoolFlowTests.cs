using BeerHere.Application.Notifications;
using BeerHere.Application.Pool;
using BeerHere.Domain.Pool;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class PoolFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private readonly List<IDisposable> _online = [];

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync()
    {
        foreach (var d in _online) d.Dispose();
        await _app.DisposeAsync();
    }

    private Task GoOnlineAsync(UserId user) => _app.RunAsync(sp =>
    {
        _online.Add(sp.GetRequiredService<IRealtimeHub>().Subscribe(user, _ => Task.CompletedTask));
        return Task.CompletedTask;
    });

    private Task<T> Pool<T>(Func<PoolService, Task<T>> action) => _app.RunAsync(sp => action(sp.GetRequiredService<PoolService>()));
    private Task Pool(Func<PoolService, Task> action) => _app.RunAsync(sp => action(sp.GetRequiredService<PoolService>()));

    private async Task<(UserId Anna, UserId Bosse)> FriendsAsync()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        return (anna, bosse);
    }

    private async Task<int> Coins(UserId who) => (await Pool(s => s.ListAsync(who))).Coins;

    /// <summary>Anna challenges Bosse (live, Anna breaks) and Bosse accepts.</summary>
    private async Task<Guid> StartedAsync(UserId anna, UserId bosse, PoolVariant variant = PoolVariant.EightBall, int stake = 0, int seconds = 60)
    {
        await GoOnlineAsync(bosse);
        var id = await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(seconds), variant, stake, BreakChoice.Me));
        await Pool(s => s.AcceptAsync(bosse, id));
        return id;
    }

    [Fact]
    public async Task A_live_game_needs_the_friend_to_be_online_but_a_daily_game_does_not()
    {
        var (anna, bosse) = await FriendsAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me)));
        Assert.Contains("online", ex.Message);

        await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.NineBall, 10, BreakChoice.Me));
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Title.Contains("utmanar dig på biljard") && n.Body.Contains("9-ball") && n.Body.Contains("insats 10 mynt"));
    }

    [Fact]
    public async Task Only_friends_can_be_challenged_and_one_game_at_a_time_per_pair()
    {
        var (anna, bosse) = await FriendsAsync();
        var stranger = await _app.AddUserAsync("Stina");

        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(anna, stranger, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me)));
        await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me));
        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(bosse, anna, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me)));
    }

    [Fact]
    public async Task Everyone_starts_with_coins_and_cannot_bet_more_than_they_have()
    {
        var (anna, bosse) = await FriendsAsync();
        Assert.Equal(User.StartingCoins, await Coins(anna));

        var ex = await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 101, BreakChoice.Me)));
        Assert.Contains("100", ex.Message);
        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, -5, BreakChoice.Me)));
    }

    [Fact]
    public async Task The_stakes_are_held_when_the_game_starts_and_the_winner_takes_both()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, stake: 30);

        Assert.Equal(70, await Coins(anna));      // held while the game is on
        Assert.Equal(70, await Coins(bosse));

        await Pool(s => s.ResignAsync(bosse, id));  // Bosse gives up, Anna wins

        Assert.Equal(130, await Coins(anna));
        Assert.Equal(70, await Coins(bosse));
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title == "Biljard mot Bosse: du vann (uppgivet)" && n.Body == "Du vann 60 mynt.");
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Body == "Du förlorade 30 mynt.");

        // looking at the finished game again must not pay again
        await Pool(s => s.GetAsync(anna, id));
        await Pool(s => s.SweepAsync());
        Assert.Equal(130, await Coins(anna));
    }

    [Fact]
    public async Task A_game_for_fun_moves_no_coins()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, stake: 0);
        await Pool(s => s.ResignAsync(anna, id));

        Assert.Equal(100, await Coins(anna));
        Assert.Equal(100, await Coins(bosse));
    }

    [Fact]
    public async Task Nobody_can_accept_a_game_they_can_no_longer_afford()
    {
        var (anna, bosse) = await FriendsAsync();
        await GoOnlineAsync(bosse);
        var first = await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 100, BreakChoice.Me));
        await Pool(s => s.AcceptAsync(bosse, first));                       // both put up everything: 0 left
        var stina = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(anna, stina);

        var ex = await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ChallengeAsync(anna, stina, ShotClock.Daily(24), PoolVariant.EightBall, 1, BreakChoice.Me)));
        Assert.Contains("0", ex.Message);
    }

    [Fact]
    public async Task A_declined_or_withdrawn_challenge_costs_nothing()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 50, BreakChoice.Me));
        Assert.Equal(100, await Coins(anna));
        await Pool(s => s.DeclineAsync(bosse, id));

        var second = await Pool(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 50, BreakChoice.Me));
        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.CancelAsync(bosse, second)));
        await Pool(s => s.CancelAsync(anna, second));
        Assert.Equal(100, await Coins(anna));
        Assert.Equal(100, await Coins(bosse));
    }

    [Fact]
    public async Task A_break_is_played_saved_and_shown_to_both_players()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse);

        var start = await Pool(s => s.GetAsync(anna, id));
        Assert.True(start.MyTurn);
        Assert.Equal(BallInHand.Behind, start.BallInHand);
        Assert.False((await Pool(s => s.GetAsync(bosse, id))).MyTurn);

        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ShootAsync(bosse, id, 0, 0.8, null, null)));   // not Bosse's turn
        await Pool(s => s.ShootAsync(anna, id, 0, 1, null, null));

        var view = await Pool(s => s.GetAsync(bosse, id));
        Assert.Equal(1, view.ShotCount);
        Assert.Contains("\"f\":", view.LastShot);                // the frames, for playing it back
        Assert.Equal(anna, view.LastShotBy);
        Assert.Equal(16, view.BallX.Count);
        Assert.NotEqual(PoolBalls.Rack().Serialize(), PoolBalls.Parse(string.Join(';', Enumerable.Range(0, 16).Select(i => view.BallPotted[i] ? "p" : $"{view.BallX[i]},{view.BallY[i]}"))).Serialize());
    }

    [Fact]
    public async Task Nine_ball_uses_only_the_first_nine_balls()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, PoolVariant.NineBall);

        var view = await Pool(s => s.GetAsync(anna, id));
        Assert.Equal(PoolVariant.NineBall, view.Variant);
        Assert.Equal(Enumerable.Range(1, 9), view.Me.BallsLeft);
        Assert.Equal(10, Enumerable.Range(0, 16).Count(i => !view.BallPotted[i]));
    }

    [Fact]
    public async Task Running_out_of_time_passes_the_turn_and_three_misses_lose_the_game_and_the_stake()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, stake: 20, seconds: 30);

        _app.Clock.Advance(TimeSpan.FromSeconds(31));
        await Pool(s => s.SweepAsync());                                    // Anna misses her break
        var view = await Pool(s => s.GetAsync(bosse, id));
        Assert.True(view.MyTurn);
        Assert.Equal(BallInHand.Anywhere, view.BallInHand);
        Assert.Equal("Tiden tog slut", view.LastShotFoul);

        _app.Clock.Advance(TimeSpan.FromSeconds(31));
        await Pool(s => s.SweepAsync());                                    // Bosse misses
        _app.Clock.Advance(TimeSpan.FromSeconds(31));
        await Pool(s => s.SweepAsync());                                    // Anna misses again: three in a row

        var done = await Pool(s => s.GetAsync(bosse, id));
        Assert.Equal(PoolStatus.Finished, done.Status);
        Assert.Equal("du vann (tiden tog slut)", done.ResultText);
        Assert.Equal(120, await Coins(bosse));
        Assert.Equal(80, await Coins(anna));
    }

    [Fact]
    public async Task A_shot_after_the_time_is_gone_is_refused_and_looking_settles_the_clock()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, seconds: 30);

        _app.Clock.Advance(TimeSpan.FromSeconds(45));
        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ShootAsync(anna, id, 0, 1, null, null)));
        Assert.True((await Pool(s => s.GetAsync(bosse, id))).MyTurn);       // the turn went to Bosse
    }

    [Fact]
    public async Task Outsiders_cannot_watch_or_play()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse);
        var outsider = await _app.AddUserAsync("Olle");

        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.GetAsync(outsider, id)));
        await Assert.ThrowsAsync<DomainException>(() => Pool(s => s.ShootAsync(outsider, id, 0, 1, null, null)));
    }

    [Fact]
    public async Task The_overview_sorts_games_and_shows_the_coins()
    {
        var (anna, bosse) = await FriendsAsync();
        var id = await StartedAsync(anna, bosse, stake: 10);

        var mine = await Pool(s => s.ListAsync(anna));
        Assert.Equal(90, mine.Coins);
        var game = Assert.Single(mine.Playing);
        Assert.True(game.MyTurn);
        Assert.Equal(10, game.Stake);
        Assert.Empty(mine.Finished);

        await Pool(s => s.ResignAsync(anna, id));
        var after = await Pool(s => s.ListAsync(anna));
        Assert.Equal("du förlorade (uppgivet)", Assert.Single(after.Finished).ResultText);
    }
}
