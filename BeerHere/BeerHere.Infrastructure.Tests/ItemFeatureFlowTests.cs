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

public sealed class ItemFeatureFlowTests : IAsyncLifetime
{
    private static SkinInfo Make(string id, string name, SkinGrade grade, string category = "Rifles", double min = 0, double max = 1) =>
        new(id, name, "W", "P", category, grade, SkinGrades.Name(grade), "#fff", min, max, "https://community.akamai.steamstatic.com/economy/image/" + id);

    private static readonly SkinInfo Common = Make("c-1", "P250 | Sand Dune", SkinGrade.Consumer);
    private static readonly SkinInfo Industrial = Make("i-1", "MP9 | Hot Rod", SkinGrade.Industrial);
    private static readonly SkinInfo Narrow = Make("c-2", "SG 553 | Narrow", SkinGrade.Consumer, "Rifles", 0.2, 0.4);
    private static readonly SkinInfo Red = Make("r-1", "AK-47 | Fire Serpent", SkinGrade.Covert, "Rifles", 0, 0.8);
    private static readonly SkinInfo Knife = Make("k-1", "★ Karambit | Case Hardened", SkinGrade.RareSpecial, "Knives", 0, 1);
    private static readonly SkinInfo Scar = Make("ak-ch", "AK-47 | Case Hardened", SkinGrade.Classified);

    private TestApp _app = null!;
    private readonly List<IDisposable> _online = [];

    public async Task InitializeAsync() =>
        _app = await TestApp.CreateAsync(s => s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Common, Industrial, Narrow, Red, Knife, Scar)));

    public async Task DisposeAsync()
    {
        foreach (var d in _online) d.Dispose();
        await _app.DisposeAsync();
    }

    private Task<T> Inv<T>(Func<InventoryService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));
    private Task Inv(Func<InventoryService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));

    private Task GoOnlineAsync(UserId user) => _app.RunAsync(sp =>
    {
        _online.Add(sp.GetRequiredService<IRealtimeHub>().Subscribe(user, _ => Task.CompletedTask));
        return Task.CompletedTask;
    });
    private Task<T> Show<T>(Func<ShowcaseService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ShowcaseService>()));
    private Task Show(Func<ShowcaseService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ShowcaseService>()));
    private Task<T> Up<T>(Func<TradeUpService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<TradeUpService>()));
    private Task<T> PoolSvc<T>(Func<PoolService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PoolService>()));
    private Task PoolSvc(Func<PoolService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PoolService>()));

    private async Task<(UserId Anna, UserId Bosse)> FriendsAsync()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        return (anna, bosse);
    }

    private Task<Guid> GiveSkinAsync(UserId owner, SkinInfo skin, double value, int seed = 5, bool open = true) => _app.RunAsync(async sp =>
    {
        var item = InventoryItem.FindSkin(owner, "bar", "Bar", skin.ToData(), value, seed, _app.Clock.GetUtcNow());
        if (open) item.Open(_app.Clock.GetUtcNow());
        await sp.GetRequiredService<IInventoryRepository>().AddAsync(item);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return item.Id;
    });

    private Task<Guid> GiveCueAsync(UserId owner) => _app.RunAsync(async sp =>
    {
        var item = InventoryItem.Find(owner, new BarItem("osm:node/1", "Pelikan", BarItems.Find("ko")!), 0.02, _app.Clock.GetUtcNow());
        item.Open(_app.Clock.GetUtcNow());
        await sp.GetRequiredService<IInventoryRepository>().AddAsync(item);
        await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return item.Id;
    });

    private async Task<InventoryEntry> Entry(UserId owner, Guid id) => (await Inv(s => s.GetAsync(owner))).Items.Single(i => i.Id == id);
    private async Task<int> Count(UserId owner) => (await Inv(s => s.GetAsync(owner))).Items.Count;

    // ---- Blue gems ----

    [Fact]
    public async Task The_scar_is_marked_as_a_blue_gem_and_is_worth_much_more()
    {
        var (anna, _) = await FriendsAsync();
        var scar = await GiveSkinAsync(anna, Scar, 0.05, seed: 661);
        var plain = await GiveSkinAsync(anna, Scar, 0.05, seed: 3);

        var blue = await Entry(anna, scar);
        var other = await Entry(anna, plain);
        Assert.Equal("Blue Gem 💎", blue.PatternLabel);
        Assert.Null(other.PatternLabel);
        Assert.Equal(other.Value * 8, blue.Value);
        Assert.Equal("Blue Gem 💎", InspectModel.From(blue)!.PatternLabel);
    }

    // ---- StatTrak ----

    [Fact]
    public async Task A_won_pool_game_counts_on_the_winners_equipped_cue_and_only_there()
    {
        var (anna, bosse) = await FriendsAsync();
        var annasCue = await GiveCueAsync(anna);
        var bossesCue = await GiveCueAsync(bosse);
        await Inv(s => s.EquipAsync(anna, annasCue));
        await Inv(s => s.EquipAsync(bosse, bossesCue));
        Assert.Equal(0, (await Entry(anna, annasCue)).StatTrak);        // it starts at zero

        await GoOnlineAsync(bosse);
        var game = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me));
        await PoolSvc(s => s.AcceptAsync(bosse, game));
        await PoolSvc(s => s.ResignAsync(bosse, game));                 // Anna wins

        Assert.Equal(1, (await Entry(anna, annasCue)).StatTrak);
        Assert.Equal(0, (await Entry(bosse, bossesCue)).StatTrak);

        await PoolSvc(s => s.SweepAsync());                              // nothing is counted twice
        await PoolSvc(s => s.GetAsync(anna, game));
        Assert.Equal(1, (await Entry(anna, annasCue)).StatTrak);
    }

    [Fact]
    public async Task Winning_without_a_chosen_cue_counts_nothing_and_other_items_have_no_counter()
    {
        var (anna, bosse) = await FriendsAsync();
        var glass = await _app.RunAsync(async sp =>
        {
            var item = InventoryItem.Find(anna, new BarItem("b", "Bar", BarItems.Find("glas")!), 0.5, _app.Clock.GetUtcNow());
            item.Open(_app.Clock.GetUtcNow());
            await sp.GetRequiredService<IInventoryRepository>().AddAsync(item);
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            return item.Id;
        });
        Assert.Null((await Entry(anna, glass)).StatTrak);

        await GoOnlineAsync(bosse);
        var game = await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me));
        await PoolSvc(s => s.AcceptAsync(bosse, game));
        await PoolSvc(s => s.ResignAsync(bosse, game));
        Assert.Null((await Entry(anna, glass)).StatTrak);
    }

    // ---- Showcase ----

    [Fact]
    public async Task Three_opened_items_can_be_pinned_and_friends_can_look_at_them()
    {
        var (anna, bosse) = await FriendsAsync();
        var a = await GiveSkinAsync(anna, Knife, 0.01);
        var b = await GiveSkinAsync(anna, Scar, 0.05, 661);
        var c = await GiveSkinAsync(anna, Common, 0.5);
        var d = await GiveSkinAsync(anna, Industrial, 0.5);
        var closed = await GiveSkinAsync(anna, Red, 0.1, open: false);

        await Assert.ThrowsAsync<DomainException>(() => Show(s => s.PinAsync(anna, closed)));        // only opened items
        await Assert.ThrowsAsync<DomainException>(() => Show(s => s.PinAsync(bosse, a)));            // and only your own
        await Show(s => s.PinAsync(anna, a));
        await Show(s => s.PinAsync(anna, a));                                                        // pinning twice changes nothing
        await Show(s => s.PinAsync(anna, b));
        await Show(s => s.PinAsync(anna, c));
        await Assert.ThrowsAsync<DomainException>(() => Show(s => s.PinAsync(anna, d)));             // it holds three

        Assert.True((await Entry(anna, a)).IsPinned);
        var mine = await Show(s => s.GetAsync(anna, anna));
        Assert.True(mine.Mine);
        Assert.Equal(3, mine.Items.Count);

        var seen = await Show(s => s.GetAsync(bosse, anna));
        Assert.False(seen.Mine);
        Assert.Equal(["★ Karambit | Case Hardened", "AK-47 | Case Hardened", "P250 | Sand Dune"], seen.Items.Select(i => i.Name));
        Assert.Equal("Blue Gem 💎", seen.Items[1].PatternLabel);

        await Show(s => s.UnpinAsync(anna, a));
        await Show(s => s.PinAsync(anna, d));
        Assert.Equal(3, (await Show(s => s.GetAsync(bosse, anna))).Items.Count);
    }

    [Fact]
    public async Task Only_friends_see_the_showcase_and_a_sold_item_disappears_from_it()
    {
        var (anna, bosse) = await FriendsAsync();
        var stranger = await _app.AddUserAsync("Stina");
        var a = await GiveSkinAsync(anna, Knife, 0.01);
        await Show(s => s.PinAsync(anna, a));

        await Assert.ThrowsAsync<DomainException>(() => Show(s => s.GetAsync(stranger, anna)));

        await Inv(s => s.SellAsync(anna, a));
        Assert.Empty((await Show(s => s.GetAsync(bosse, anna))).Items);
        Assert.Empty((await Show(s => s.GetAsync(anna, anna))).Items);
    }

    [Fact]
    public async Task The_float_list_shows_everyones_cleanest_item_cleanest_first_and_only_among_friends()
    {
        var (anna, bosse) = await FriendsAsync();
        var stranger = await _app.AddUserAsync("Stina");
        var nobody = await _app.AddUserAsync("Nisse");
        await _app.BefriendAsync(anna, nobody);                       // a friend with nothing opened
        await GiveSkinAsync(anna, Knife, 0.0420);
        await GiveSkinAsync(anna, Common, 0.6);
        await GiveSkinAsync(bosse, Scar, 0.0099);
        await GiveSkinAsync(bosse, Common, 0.9);
        await GiveSkinAsync(stranger, Knife, 0.0001);                 // not a friend: left out
        await GiveSkinAsync(nobody, Red, 0.1, open: false);

        var list = await Show(s => s.FloatListAsync(anna));

        Assert.Equal(["Bosse", "Anna"], list.Select(r => r.Person.DisplayName));
        Assert.Equal([0.0099, 0.0420], list.Select(r => r.Best.Float));
        Assert.Equal([2, 2], list.Select(r => r.OpenedItems));
        Assert.True(list[1].IsMe);
    }

    // ---- Trade-up ----

    private async Task<List<Guid>> GiveManyAsync(UserId owner, SkinInfo skin, int count, double value = 0.5)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++) ids.Add(await GiveSkinAsync(owner, skin, value));
        return ids;
    }

    [Fact]
    public async Task Ten_skins_of_one_grade_become_one_closed_skin_of_the_next_grade()
    {
        var (anna, _) = await FriendsAsync();
        var inputs = await GiveManyAsync(anna, Common, 10);

        var options = await Up(s => s.OptionsAsync(anna));
        Assert.Equal((10, 10, SkinGrade.Industrial), (options.Single(o => o.Grade == SkinGrade.Consumer).Have, options.Single(o => o.Grade == SkinGrade.Consumer).Need,
            options.Single(o => o.Grade == SkinGrade.Consumer).Result));

        var newId = await Up(s => s.ContractAsync(anna, inputs, new Random(1)));

        var inventory = await Inv(s => s.GetAsync(anna));
        var only = Assert.Single(inventory.Items);
        Assert.Equal(newId, only.Id);
        Assert.False(only.IsOpen);                                     // opened with the reel
        Assert.Equal("Trade-up", only.BarName);

        var opened = await Inv(s => s.OpenAsync(anna, newId));
        Assert.Equal("MP9 | Hot Rod", opened.Name);                    // the only skin of the next grade in this catalog
        Assert.Equal("Industrial Grade", opened.GradeName);
    }

    [Fact]
    public async Task The_new_floats_follow_the_floats_that_went_in_measured_in_each_skins_own_range()
    {
        var (anna, _) = await FriendsAsync();
        // five clean ones (the bottom of their range) and five at the top of a narrow range 0.2 to 0.4: the average is half way
        var inputs = (await GiveManyAsync(anna, Common, 5, 0.0)).Concat(await GiveManyAsync(anna, Narrow, 5, 0.4)).ToList();

        var newId = await Up(s => s.ContractAsync(anna, inputs, new Random(3)));
        var opened = await Inv(s => s.OpenAsync(anna, newId));

        Assert.Equal(0.5, opened.Float!.Value, 3);                      // 0.5 of Industrial's range 0 to 1
    }

    [Fact]
    public async Task A_contract_needs_the_exact_number_of_skins_of_one_grade_that_are_yours_opened_and_free()
    {
        var (anna, bosse) = await FriendsAsync();
        var ten = await GiveManyAsync(anna, Common, 10);
        var other = await GiveSkinAsync(anna, Industrial, 0.5);
        var closed = await GiveSkinAsync(anna, Common, 0.5, open: false);
        var his = await GiveSkinAsync(bosse, Common, 0.5);
        var knife = await GiveSkinAsync(anna, Knife, 0.5);

        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, ten.Take(9).ToList())));                 // too few
        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, ten.Take(9).Append(other).ToList())));   // two grades
        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, ten.Take(9).Append(closed).ToList())));  // not opened
        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, ten.Take(9).Append(his).ToList())));     // not yours
        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, ten.Take(9).Append(ten[0]).ToList())));  // the same one twice
        await Assert.ThrowsAsync<DomainException>(() => Up(s => s.ContractAsync(anna, [knife])));                              // gold cannot be scrapped
        Assert.Equal(13, await Count(anna));                                                                                  // nothing was taken
    }

    [Fact]
    public async Task Five_red_skins_can_become_a_knife_or_gloves()
    {
        var (anna, _) = await FriendsAsync();
        var inputs = await GiveManyAsync(anna, Red, 5, 0.2);

        var newId = await Up(s => s.ContractAsync(anna, inputs, new Random(2)));
        var opened = await Inv(s => s.OpenAsync(anna, newId));

        Assert.Equal("★ Karambit | Case Hardened", opened.Name);
        Assert.Equal("Rare Special ★", opened.GradeName);
        Assert.Equal(TradeUpService.NeedForCovert, 5);
    }

    [Fact]
    public async Task Scrapped_skins_leave_the_showcase_and_a_skin_in_a_game_stays_out_of_contracts()
    {
        var (anna, bosse) = await FriendsAsync();
        var inputs = await GiveManyAsync(anna, Common, 10);
        await Show(s => s.PinAsync(anna, inputs[0]));

        await Up(s => s.ContractAsync(anna, inputs, new Random(1)));
        Assert.Empty((await Show(s => s.GetAsync(anna, anna))).Items);

        var staked = await GiveSkinAsync(anna, Industrial, 0.5);
        await GoOnlineAsync(bosse);
        await PoolSvc(s => s.ChallengeAsync(anna, bosse, ShotClock.Live(60), PoolVariant.EightBall, 0, BreakChoice.Me, staked));
        var candidates = await Up(s => s.CandidatesAsync(anna));
        Assert.DoesNotContain(candidates, c => c.Id == staked);
    }
}
