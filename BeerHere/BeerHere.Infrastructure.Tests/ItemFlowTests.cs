using BeerHere.Application.Items;
using BeerHere.Application.Notifications;
using BeerHere.Application.Pool;
using BeerHere.Domain.Items;
using BeerHere.Domain.Pool;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class ItemFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private readonly List<IDisposable> _online = [];

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync()
    {
        foreach (var d in _online) d.Dispose();
        await _app.DisposeAsync();
    }

    private Task<T> Inv<T>(Func<InventoryService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));
    private Task Inv(Func<InventoryService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));
    private Task<T> Trade<T>(Func<ItemTradeService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ItemTradeService>()));
    private Task Trade(Func<ItemTradeService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ItemTradeService>()));
    private Task<T> PoolSvc<T>(Func<PoolService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PoolService>()));
    private Task PoolSvc(Func<PoolService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PoolService>()));

    private async Task<(UserId Anna, UserId Bosse)> FriendsAsync()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        return (anna, bosse);
    }

    private Task GoOnlineAsync(UserId user) => _app.RunAsync(sp =>
    {
        _online.Add(sp.GetRequiredService<IRealtimeHub>().Subscribe(user, _ => Task.CompletedTask));
        return Task.CompletedTask;
    });

    /// <summary>Puts an item of the given kind in someone's inventory, opened (or not) and with the given float.</summary>
    private Task<Guid> GiveAsync(UserId owner, string kind, double value, bool open = true, string bar = "osm:node/7") => _app.RunAsync(async sp =>
    {
        var item = InventoryItem.Find(owner, new BarItem(bar, "Pelikan", BarItems.Find(kind)!), value, _app.Clock.GetUtcNow());
        if (open) item.Open(_app.Clock.GetUtcNow());
        await sp.GetRequiredService<IInventoryRepository>().AddAsync(item);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return item.Id;
    });

    private async Task<InventoryEntry> Entry(UserId owner, Guid id) => (await Inv(s => s.GetAsync(owner))).Items.Single(i => i.Id == id);
    private async Task<int> Count(UserId owner) => (await Inv(s => s.GetAsync(owner))).Items.Count;

    // ---- Using items ----

    [Fact]
    public async Task A_cue_and_a_cloth_can_be_chosen_and_show_up_in_the_loadout()
    {
        var (anna, _) = await FriendsAsync();
        var plain = (await Inv(s => s.LoadoutsAsync([anna])))[anna];
        Assert.Equal(ItemLooks.DefaultCue, plain.Cue);

        var cue = await GiveAsync(anna, "ko", 0.02, bar: "osm:node/11");
        var cloth = await GiveAsync(anna, "duk", 0.6, bar: "osm:node/12");
        await Inv(s => s.EquipAsync(anna, cue));
        await Inv(s => s.EquipAsync(anna, cloth));

        var chosen = (await Inv(s => s.LoadoutsAsync([anna])))[anna];
        Assert.Equal(ItemLooks.Cue("osm:node/11", 0.02), chosen.Cue);
        Assert.Equal(ItemLooks.Felt("osm:node/12", 0.6), chosen.Felt);
        Assert.Equal("Pelikans biljardkö", chosen.CueName);
        Assert.True((await Entry(anna, cue)).IsEquipped);

        await Inv(s => s.UnequipAsync(anna, "ko"));
        Assert.Equal(ItemLooks.DefaultCue, (await Inv(s => s.LoadoutsAsync([anna])))[anna].Cue);
        Assert.Equal(chosen.Felt, (await Inv(s => s.LoadoutsAsync([anna])))[anna].Felt);   // the cloth stays
    }

    [Fact]
    public async Task Only_opened_cues_and_cloths_can_be_chosen_and_nothing_that_is_someone_elses()
    {
        var (anna, bosse) = await FriendsAsync();
        var closed = await GiveAsync(anna, "ko", 0.1, open: false);
        var glass = await GiveAsync(anna, "glas", 0.1);
        var mine = await GiveAsync(anna, "ko", 0.1);

        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.EquipAsync(anna, closed)));
        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.EquipAsync(anna, glass)));      // a glass is not for the table
        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.EquipAsync(bosse, mine)));
    }

    [Fact]
    public async Task Selling_the_chosen_cue_goes_back_to_the_plain_one()
    {
        var (anna, _) = await FriendsAsync();
        var cue = await GiveAsync(anna, "ko", 0.02);
        await Inv(s => s.EquipAsync(anna, cue));
        await Inv(s => s.SellAsync(anna, cue));

        Assert.Equal(ItemLooks.DefaultCue, (await Inv(s => s.LoadoutsAsync([anna])))[anna].Cue);
    }

    [Fact]
    public async Task Both_players_cues_and_my_cloth_are_in_the_pool_game()
    {
        var (anna, bosse) = await FriendsAsync();
        var cue = await GiveAsync(bosse, "ko", 0.01, bar: "osm:node/21");
        var cloth = await GiveAsync(anna, "duk", 0.05, bar: "osm:node/22");
        await Inv(s => s.EquipAsync(bosse, cue));
        await Inv(s => s.EquipAsync(anna, cloth));

        await GoOnlineAsync(bosse);
        var id = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me));
        await PoolSvc(s => s.AcceptAsync(bosse, id));

        var view = await PoolSvc(s => s.GetAsync(anna, id));
        Assert.Equal(ItemLooks.Cue("osm:node/21", 0.01), view.Opponent.Cue);   // Anna sees Bosse's cue
        Assert.Equal(ItemLooks.DefaultCue, view.Me.Cue);
        Assert.Equal(ItemLooks.Felt("osm:node/22", 0.05), view.MyFelt);        // and plays on her own cloth
        Assert.Equal(ItemLooks.DefaultFelt, (await PoolSvc(s => s.GetAsync(bosse, id))).MyFelt);
    }

    // ---- Trading ----

    [Fact]
    public async Task A_trade_swaps_the_items_when_the_friend_says_yes()
    {
        var (anna, bosse) = await FriendsAsync();
        var mine = await GiveAsync(anna, "glas", 0.5);
        var theirs = await GiveAsync(bosse, "kork", 0.02);

        var id = await Trade(s => s.OfferAsync(anna, bosse, [mine], [theirs]));
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Link == "/trades" && n.Title.Contains("byta"));
        Assert.Equal(mine, (await Entry(anna, mine)).Id);                         // nothing has moved yet
        Assert.Equal(1, (await Trade(s => s.ListAsync(bosse))).Incoming.Count);
        Assert.Equal(1, (await Trade(s => s.ListAsync(anna))).Outgoing.Count);

        await Trade(s => s.AcceptAsync(bosse, id));

        Assert.Equal(theirs, (await Entry(anna, theirs)).Id);
        Assert.Equal(mine, (await Entry(bosse, mine)).Id);
        Assert.Equal(1, await Count(anna));
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title.Contains("tackade ja"));
        Assert.Equal(1, (await Trade(s => s.ListAsync(anna))).Finished.Count);
    }

    [Fact]
    public async Task A_gift_needs_nothing_back_and_a_chosen_cue_does_not_follow_the_item()
    {
        var (anna, bosse) = await FriendsAsync();
        var cue = await GiveAsync(anna, "ko", 0.01);
        await Inv(s => s.EquipAsync(anna, cue));

        var id = await Trade(s => s.OfferAsync(anna, bosse, [cue], []));
        await Trade(s => s.AcceptAsync(bosse, id));

        Assert.Equal(1, await Count(bosse));
        Assert.Equal(0, await Count(anna));
        Assert.Equal(ItemLooks.DefaultCue, (await Inv(s => s.LoadoutsAsync([anna])))[anna].Cue);
        Assert.False((await Entry(bosse, cue)).IsEquipped);
    }

    [Fact]
    public async Task Only_friends_only_opened_items_and_only_ones_you_own_can_be_offered()
    {
        var (anna, bosse) = await FriendsAsync();
        var stranger = await _app.AddUserAsync("Stina");
        var mine = await GiveAsync(anna, "glas", 0.5);
        var closed = await GiveAsync(anna, "kork", 0.5, open: false);
        var theirs = await GiveAsync(bosse, "kork", 0.5);

        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.OfferAsync(anna, stranger, [mine], [])));
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.OfferAsync(anna, bosse, [closed], [])));
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.OfferAsync(anna, bosse, [theirs], [])));        // that is Bosse's
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.OfferAsync(anna, bosse, [mine], [mine])));     // and not mine to ask for
    }

    [Fact]
    public async Task A_trade_fails_if_an_item_has_been_sold_in_the_meantime()
    {
        var (anna, bosse) = await FriendsAsync();
        var mine = await GiveAsync(anna, "glas", 0.5);
        var id = await Trade(s => s.OfferAsync(anna, bosse, [mine], []));

        await Inv(s => s.SellAsync(anna, mine));

        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.AcceptAsync(bosse, id)));
        Assert.Equal(0, await Count(bosse));
    }

    [Fact]
    public async Task Declined_withdrawn_and_old_offers_move_nothing()
    {
        var (anna, bosse) = await FriendsAsync();
        var mine = await GiveAsync(anna, "glas", 0.5);

        var first = await Trade(s => s.OfferAsync(anna, bosse, [mine], []));
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.CancelAsync(bosse, first)));   // only the sender
        await Trade(s => s.DeclineAsync(bosse, first));

        var second = await Trade(s => s.OfferAsync(anna, bosse, [mine], []));
        await Trade(s => s.CancelAsync(anna, second));

        var third = await Trade(s => s.OfferAsync(anna, bosse, [mine], []));
        _app.Clock.Advance(ItemTrade.Lifetime + TimeSpan.FromHours(1));
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.AcceptAsync(bosse, third)));
        Assert.Empty((await Trade(s => s.ListAsync(bosse))).Incoming);

        Assert.Equal(1, await Count(anna));
        Assert.Equal(0, await Count(bosse));
    }

    // ---- Items as a stake ----

    [Fact]
    public async Task An_item_put_up_is_locked_and_the_winner_takes_both()
    {
        var (anna, bosse) = await FriendsAsync();
        var hers = await GiveAsync(anna, "ko", 0.03);
        var his = await GiveAsync(bosse, "glas", 0.7);
        await GoOnlineAsync(bosse);

        var id = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me, hers));
        Assert.True((await Entry(anna, hers)).IsLocked);
        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.SellAsync(anna, hers)));                 // cannot be sold meanwhile
        await Assert.ThrowsAsync<DomainException>(() => Trade(s => s.OfferAsync(anna, bosse, [hers], [])));  // nor traded

        var wants = await PoolSvc(s => s.GetAsync(bosse, id));
        Assert.True(wants.WantsStakeItem);
        Assert.Equal("Pelikans biljardkö", wants.TheirStakeItem!.Name);                                    // Bosse can see what is at stake
        await Assert.ThrowsAsync<DomainException>(() => PoolSvc(s => s.AcceptAsync(bosse, id)));            // an item is needed

        await PoolSvc(s => s.AcceptAsync(bosse, id, his));
        Assert.True((await Entry(bosse, his)).IsLocked);

        await PoolSvc(s => s.ResignAsync(anna, id));                                                        // Bosse wins

        Assert.Equal(2, await Count(bosse));
        Assert.Equal(0, await Count(anna));
        Assert.False((await Entry(bosse, hers)).IsLocked);
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Body.Contains("du fick föremålen"));
        Assert.Contains(await _app.InboxAsync(anna), n => n.Body.Contains("du förlorade ditt föremål"));

        await PoolSvc(s => s.SweepAsync());                                                                // nothing happens twice
        Assert.Equal(2, await Count(bosse));
    }

    [Fact]
    public async Task A_declined_or_withdrawn_challenge_gives_the_item_back()
    {
        var (anna, bosse) = await FriendsAsync();
        var hers = await GiveAsync(anna, "ko", 0.03);

        var first = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, hers));
        await PoolSvc(s => s.DeclineAsync(bosse, first));
        Assert.False((await Entry(anna, hers)).IsLocked);

        var second = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, hers));
        await PoolSvc(s => s.CancelAsync(anna, second));
        Assert.False((await Entry(anna, hers)).IsLocked);

        var third = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, hers));
        _app.Clock.Advance(TimeSpan.FromDays(4));
        await PoolSvc(s => s.SweepAsync());                                                                // the invitation expires
        Assert.False((await Entry(anna, hers)).IsLocked);
        Assert.Equal(1, await Count(anna));
        Assert.Equal(0, await Count(bosse));
    }

    [Fact]
    public async Task Only_your_own_opened_free_items_can_be_put_up()
    {
        var (anna, bosse) = await FriendsAsync();
        var closed = await GiveAsync(anna, "ko", 0.1, open: false);
        var his = await GiveAsync(bosse, "glas", 0.1);
        var hers = await GiveAsync(anna, "ko", 0.1);

        await Assert.ThrowsAsync<DomainException>(() => PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, closed)));
        await Assert.ThrowsAsync<DomainException>(() => PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, his)));

        var id = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 0, BreakChoice.Me, hers));
        await Assert.ThrowsAsync<DomainException>(() => PoolSvc(s => s.AcceptAsync(bosse, id, hers)));     // Bosse cannot use Anna's item
        await PoolSvc(s => s.AcceptAsync(bosse, id, his));
    }

    [Fact]
    public async Task A_challenge_without_an_item_does_not_take_one_and_coins_and_an_item_can_be_combined()
    {
        var (anna, bosse) = await FriendsAsync();
        var hers = await GiveAsync(anna, "ko", 0.03);
        var his = await GiveAsync(bosse, "glas", 0.7);

        var plain = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 10, BreakChoice.Me));
        await Assert.ThrowsAsync<DomainException>(() => PoolSvc(s => s.AcceptAsync(bosse, plain, his)));   // nobody put up an item
        await PoolSvc(s => s.CancelAsync(anna, plain));

        var both = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Daily(24), PoolVariant.EightBall, 10, BreakChoice.Me, hers));
        await PoolSvc(s => s.AcceptAsync(bosse, both, his));
        await PoolSvc(s => s.ResignAsync(bosse, both));                                                     // Anna wins both

        Assert.Equal(110, (await PoolSvc(s => s.ListAsync(anna))).Coins);
        Assert.Equal(2, await Count(anna));
    }

    // ---- Drops ----

    [Fact]
    public async Task A_hot_bar_says_so_in_the_notification_when_you_find_something()
    {
        var (anna, _) = await FriendsAsync();
        var now = _app.Clock.GetUtcNow();
        var hotBar = Enumerable.Range(0, 2000).Select(i => $"osm:node/{i}").First(b => BarDrops.LevelFor(b, now) == 2);

        await Inv(s => s.FindAtCheckInAsync(anna, hotBar, "Het Bar"));

        Assert.Contains(await _app.InboxAsync(anna), n => n.Link == "/inventory" && n.Body.Contains("Het dropp"));
        Assert.Equal(1, await Count(anna));
    }
}
