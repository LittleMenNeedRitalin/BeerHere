using BeerHere.Application.Fun;
using BeerHere.Application.Items;
using BeerHere.Domain.Fun;
using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class SprayDuelTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _anna, _bosse, _stranger;
    private Guid _annaAk, _bosseAk;

    private static readonly SkinData Redline = new("ak-redline", "AK-47 | Redline", "https://example.com/redline.png", SkinGrade.Classified, "#d32ce6", "Rifles");

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _anna = await _app.AddUserAsync("Anna");
        _bosse = await _app.AddUserAsync("Bosse");
        _stranger = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(_anna, _bosse);
        _annaAk = await GiveAk(_anna, 0.05);
        _bosseAk = await GiveAk(_bosse, 0.6);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private async Task<Guid> GiveAk(UserId owner, double floatValue) => await _app.RunAsync(async sp =>
    {
        var item = InventoryItem.FindSkin(owner, "bar", "Bar", Redline, floatValue, 1, _app.Clock.GetUtcNow());
        item.Open(_app.Clock.GetUtcNow());
        await sp.GetRequiredService<IInventoryRepository>().AddAsync(item);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return item.Id;
    });

    private Task<T> Duels<T>(Func<SprayDuelService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<SprayDuelService>()));
    private Task Duels(Func<SprayDuelService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<SprayDuelService>()));
    private async Task<int> Coins(UserId user) => (await _app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(user))).Coins;

    [Fact]
    public void A_magazine_gives_one_hit_per_shot_and_a_tighter_weapon_scores_better_on_average()
    {
        var random = new Random(5);
        Assert.Equal(30, SprayShooting.Shoot("ak-47", 0.1, random).Count);
        Assert.Equal(7, SprayShooting.Shoot("desert-eagle", 0.1, random).Count);

        double Average(string slug, double f) => Enumerable.Range(0, 400).Average(_ => SprayShooting.Score(SprayShooting.Shoot(slug, f, random)));
        Assert.True(Average("m4a1-s", 0.1) < Average("ak-47", 0.1));      // a tighter weapon
        Assert.True(Average("ak-47", 0.0) < Average("ak-47", 1.0));       // a cleaner skin
    }

    [Fact]
    public void Hits_survive_being_packed_and_only_the_known_weapons_can_be_used()
    {
        var hits = SprayShooting.Shoot("ak-47", 0.2, new Random(1));
        Assert.Equal(hits, SprayShooting.Unpack(SprayShooting.Pack(hits)));
        Assert.Equal("ak-47", SprayShooting.SlugOf("StatTrak™ AK-47 | Redline"));
        Assert.Equal("m4a1-s", SprayShooting.SlugOf("M4A1-S | Hyper Beast"));
        Assert.Null(SprayShooting.SlugOf("AWP | Dragon Lore"));
        Assert.Null(SprayShooting.SlugOf("★ Karambit | Fade"));
    }

    [Fact]
    public async Task A_challenge_holds_the_stake_and_an_accepted_one_pays_the_winner_both()
    {
        var start = (await Coins(_anna), await Coins(_bosse));
        var id = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 40));
        Assert.Equal(start.Item1 - 40, await Coins(_anna));          // held
        Assert.Equal(start.Item2, await Coins(_bosse));

        var view = await Duels(s => s.AcceptAsync(_bosse, id, _bosseAk));
        Assert.Equal(SprayDuelStatus.Finished, view.Status);
        Assert.Equal(30, view.ChallengerHits.Count);
        Assert.Equal(30, view.OpponentHits.Count);

        var (a, b) = (await Coins(_anna), await Coins(_bosse));
        Assert.Equal(start.Item1 + start.Item2, a + b);              // no coins appear or vanish
        if (view.Draw) Assert.Equal(start, (a, b));
        else Assert.Equal(view.WinnerId == _anna ? (start.Item1 + 40, start.Item2 - 40) : (start.Item1 - 40, start.Item2 + 40), (a, b));
    }

    [Fact]
    public async Task Declining_or_cancelling_gives_the_stake_back()
    {
        var start = await Coins(_anna);
        var declined = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 30));
        await Duels(s => s.DeclineAsync(_bosse, declined));
        Assert.Equal(start, await Coins(_anna));

        var cancelled = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 30));
        await Duels(s => s.CancelAsync(_anna, cancelled));
        Assert.Equal(start, await Coins(_anna));
        Assert.Empty(await Duels(s => s.ListAsync(_anna)));          // neither is shown any more
    }

    [Fact]
    public async Task An_unanswered_challenge_runs_out_after_a_day_and_the_coins_come_back()
    {
        var start = await Coins(_anna);
        var id = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 50));
        _app.Clock.Advance(SprayDuel.OpenFor + TimeSpan.FromMinutes(1));

        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.AcceptAsync(_bosse, id, _bosseAk)));
        Assert.Equal(start, await Coins(_anna));
    }

    [Fact]
    public async Task Only_friends_can_be_challenged_and_only_a_usable_weapon_counts_and_nobody_pays_more_than_they_have()
    {
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.ChallengeAsync(_anna, _stranger, _annaAk, 20)));      // not a friend
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.ChallengeAsync(_anna, _bosse, _bosseAk, 20)));        // somebody else's weapon
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 4)));          // too low a stake
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 999)));        // too high
        Assert.Equal(User.StartingCoins, await Coins(_anna));

        var id = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 90));
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.AcceptAsync(_anna, id, _annaAk)));                    // not hers to accept
        await Assert.ThrowsAsync<DomainException>(() => Duels(s => s.AcceptAsync(_stranger, id, _annaAk)));
        Assert.Equal(User.StartingCoins - 90, await Coins(_anna));
    }

    [Fact]
    public async Task A_duel_is_listed_for_both_and_the_weapons_to_choose_from_are_the_opened_ones()
    {
        var weapons = await Duels(s => s.MyWeaponsAsync(_anna));
        Assert.Equal(_annaAk, Assert.Single(weapons).ItemId);

        var id = await Duels(s => s.ChallengeAsync(_anna, _bosse, _annaAk, 20));
        Assert.Equal(id, Assert.Single(await Duels(s => s.ListAsync(_bosse))).Id);
        Assert.Equal(id, Assert.Single(await Duels(s => s.ListAsync(_anna))).Id);
        Assert.Empty(await Duels(s => s.ListAsync(_stranger)));
    }
}
