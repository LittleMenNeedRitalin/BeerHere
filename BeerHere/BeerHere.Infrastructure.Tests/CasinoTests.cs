using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class CasinoTests : IAsyncLifetime
{
    private static SkinInfo Make(string id, SkinGrade grade) =>
        new(id, "AK-47 | " + id, "AK-47", id, "Rifles", grade, SkinGrades.Name(grade), "#eb4b4b", 0, 1, "https://community.akamai.steamstatic.com/economy/image/" + id);

    private TestApp _app = null!;
    private UserId _anna;

    public async Task InitializeAsync()
    {
        // one single grade in the catalog, so every symbol is that grade and a spin always wins
        _app = await TestApp.CreateAsync(s => s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Make("plain", SkinGrade.MilSpec))));
        _anna = await _app.AddUserAsync("Anna");
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Casino<T>(Func<CasinoService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<CasinoService>()));
    private async Task<InventoryView> Inventory() => await _app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(_anna));

    [Fact]
    public void Three_of_a_kind_gives_that_grade_a_pair_one_lower_and_the_rest_nothing()
    {
        Assert.Equal(SkinGrade.Covert, CasinoService.Prize([SkinGrade.Covert, SkinGrade.Covert, SkinGrade.Covert]));
        Assert.Equal(SkinGrade.Consumer, CasinoService.Prize([SkinGrade.Industrial, SkinGrade.Restricted, SkinGrade.Industrial]));   // a pair of the lowest grades pays one lower
        Assert.Null(CasinoService.Prize([SkinGrade.Classified, SkinGrade.Restricted, SkinGrade.Classified]));                       // a pair of a high grade pays nothing
        Assert.Null(CasinoService.Prize([SkinGrade.MilSpec, SkinGrade.Restricted, SkinGrade.MilSpec]));
        Assert.Equal(SkinGrade.Consumer, CasinoService.Prize([SkinGrade.Consumer, SkinGrade.Covert, SkinGrade.Consumer]));   // nothing is lower than the lowest
        Assert.Null(CasinoService.Prize([SkinGrade.Consumer, SkinGrade.Covert, SkinGrade.Classified]));
    }

    [Fact]
    public void A_grade_is_only_drawn_among_the_ones_that_have_skins()
    {
        var random = new Random(7);
        for (var i = 0; i < 200; i++)
            Assert.Contains(CasinoService.RollGrade(random, [SkinGrade.Restricted, SkinGrade.Covert]), new[] { SkinGrade.Restricted, SkinGrade.Covert });
    }

    [Fact]
    public async Task A_crate_costs_coins_and_lands_closed_in_the_inventory()
    {
        var before = (await Inventory()).Coins;
        var crate = await Casino(s => s.BuyCrateAsync(_anna));

        Assert.Equal(before - CasinoService.CratePrice, crate.Coins);
        var view = await Inventory();
        Assert.Equal(crate.Coins, view.Coins);
        var item = Assert.Single(view.Items);
        Assert.Equal(crate.ItemId, item.Id);
        Assert.False(item.IsOpen);   // opened with the reel
    }

    [Fact]
    public async Task Too_few_coins_buys_nothing_and_takes_nothing()
    {
        await Casino(s => s.BuyCrateAsync(_anna));                                   // 100 - 60 = 40
        await Assert.ThrowsAsync<DomainException>(() => Casino(s => s.BuyCrateAsync(_anna)));

        var view = await Inventory();
        Assert.Equal(User.StartingCoins - CasinoService.CratePrice, view.Coins);
        Assert.Single(view.Items);
    }

    [Fact]
    public async Task A_spin_costs_coins_and_a_win_gives_a_closed_skin()
    {
        var spin = await Casino(s => s.SpinAsync(_anna));

        Assert.Equal(User.StartingCoins - CasinoService.SpinPrice, spin.Coins);
        Assert.NotNull(spin.WonGradeName);                       // the only grade there is, three of a kind
        Assert.All(spin.Symbols, g => Assert.Equal(SkinGrade.MilSpec, g));
        var item = Assert.Single((await Inventory()).Items);
        Assert.False(item.IsOpen);
    }

    [Fact]
    public async Task Quick_taps_cannot_spend_the_same_coins_twice()
    {
        // 100 coins pay for one crate (60) and not for two, however many are asked for at the same moment
        var tries = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            try { await Casino(s => s.BuyCrateAsync(_anna)); return true; }
            catch (DomainException) { return false; }
        }));

        Assert.Equal(1, tries.Count(x => x));
        var view = await Inventory();
        Assert.Single(view.Items);
        Assert.Equal(User.StartingCoins - CasinoService.CratePrice, view.Coins);
    }
}
