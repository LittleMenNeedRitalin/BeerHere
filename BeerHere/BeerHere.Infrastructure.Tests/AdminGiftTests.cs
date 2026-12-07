using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class AdminGiftTests : IAsyncLifetime
{
    private static SkinInfo Make(string id, string name, string category, SkinGrade grade, double min = 0, double max = 1) =>
        new(id, name, "W", "P", category, grade, SkinGrades.Name(grade), "#eb4b4b", min, max, "https://community.akamai.steamstatic.com/economy/image/" + id);

    private static readonly SkinInfo AkCaseHardened = Make("ak-ch", "AK-47 | Case Hardened", "Rifles", SkinGrade.Classified, 0, 1);
    private static readonly SkinInfo Karambit = Make("karambit-ch", "★ Karambit | Case Hardened", "Knives", SkinGrade.RareSpecial);
    private static readonly SkinInfo Gloves = Make("gloves-1", "★ Sport Gloves | Pandora's Box", "Gloves", SkinGrade.RareSpecial, 0.06, 0.8);
    private static readonly SkinInfo FireSerpent = Make("ak-fs", "AK-47 | Fire Serpent", "Rifles", SkinGrade.Covert, 0, 0.8);
    private static readonly SkinInfo SandDune = Make("p250-sd", "P250 | Sand Dune", "Pistols", SkinGrade.Consumer, 0, 0.5);

    private TestApp _app = null!;
    private UserId _abbe, _bantman, _stranger;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync(s => s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(AkCaseHardened, Karambit, Gloves, FireSerpent, SandDune)));
        _abbe = await _app.AddUserAsync("Abbe");
        _bantman = await _app.AddUserAsync("Bantman");
        _stranger = await _app.AddUserAsync("Stina");
        await _app.RunAsync(async sp =>
        {
            var account = await sp.GetRequiredService<IUserRepository>().GetAsync(_abbe);
            account!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Gift<T>(Func<AdminGiftService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<AdminGiftService>()));
    private Task<T> Inv<T>(Func<InventoryService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));

    [Fact]
    public async Task Only_the_super_admin_can_search_or_give()
    {
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.SearchSkinsAsync(_stranger, "ak")));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.SearchUsersAsync(_stranger, "ban")));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_stranger, _bantman, "ak-ch", 0.05, 661, false, null)));
        Assert.Empty((await Inv(s => s.GetAsync(_bantman))).Items);
    }

    [Fact]
    public async Task The_scar_goes_straight_into_the_friends_inventory_closed_and_he_gets_a_notification()
    {
        var result = await Gift(s => s.GiveSkinAsync(_abbe, _bantman, "ak-ch", 0.048, 661, opened: false, message: "Tack för allt!"));

        Assert.Equal(("Bantman", "AK-47 | Case Hardened", 0.048, 661, false), (result.Recipient, result.Skin, result.Float, result.PatternSeed, result.Opened));

        var item = Assert.Single((await Inv(s => s.GetAsync(_bantman))).Items);
        Assert.False(item.IsOpen);                         // he opens it with the reel
        Assert.Equal("Okänt föremål", item.Name);
        Assert.Equal("Gåva från Abbe", item.BarName);

        var note = Assert.Single(await _app.InboxAsync(_bantman));
        Assert.Equal("Abbe skickade dig ett vapen 🎁", note.Title);
        Assert.Contains("AK-47 | Case Hardened", note.Body);
        Assert.Contains("#661", note.Body);
        Assert.Contains("Tack för allt!", note.Body);
        Assert.Equal("/inventory", note.Link);

        var opened = await Inv(s => s.OpenAsync(_bantman, item.Id));
        Assert.Equal(661, opened.PatternSeed);
        Assert.Equal(0.048, opened.Float);
        Assert.Equal(Wear.FactoryNew, opened.Wear);
        Assert.Equal("/skins/ak-ch.png", opened.ImageUrl);
        Assert.Empty((await Inv(s => s.GetAsync(_abbe))).Items);   // nothing is taken from the giver, who has no inventory change
    }

    [Fact]
    public async Task A_gift_can_be_given_already_opened()
    {
        await Gift(s => s.GiveSkinAsync(_abbe, _bantman, "karambit-ch", 0.01, 387, opened: true, message: null));
        var item = Assert.Single((await Inv(s => s.GetAsync(_bantman))).Items);
        Assert.True(item.IsOpen);
        Assert.Equal("★ Karambit | Case Hardened", item.Name);
        Assert.Equal(3600 * 8, item.Value);            // pattern 387 on a Karambit Case Hardened is a blue gem
    }

    [Fact]
    public async Task The_float_is_kept_inside_the_skins_own_range()
    {
        await Gift(s => s.GiveSkinAsync(_abbe, _bantman, "gloves-1", 0.0, 1, true, null));     // below the minimum of 0.06
        await Gift(s => s.GiveSkinAsync(_abbe, _bantman, "gloves-1", 1.0, 2, true, null));     // above the maximum of 0.8

        var floats = (await Inv(s => s.GetAsync(_bantman))).Items.Select(i => i.Float!.Value).Order().ToList();
        Assert.Equal([0.06, 0.8], floats);
    }

    [Fact]
    public async Task A_gift_with_something_wrong_in_it_is_refused_and_nothing_is_sent()
    {
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, _bantman, "no-such-skin", 0.1, 1, false, null)));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, _bantman, "ak-ch", 0.1, 1000, false, null)));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, _bantman, "ak-ch", 0.1, -1, false, null)));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, _bantman, "ak-ch", double.NaN, 1, false, null)));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, _bantman, "ak-ch", 0.1, 1, false, new string('x', 161))));
        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.GiveSkinAsync(_abbe, UserId.New(), "ak-ch", 0.1, 1, false, null)));

        Assert.Empty((await Inv(s => s.GetAsync(_bantman))).Items);
        Assert.Empty(await _app.InboxAsync(_bantman));
    }

    [Fact]
    public async Task The_list_shows_the_rare_skins_with_gold_first_and_can_be_narrowed()
    {
        var rare = await Gift(s => s.SearchSkinsAsync(_abbe, ""));                                  // the default: red and gold, no typing needed
        Assert.Equal(["★ Karambit | Case Hardened", "★ Sport Gloves | Pandora's Box", "AK-47 | Fire Serpent"], rare.Skins.Select(x => x.Name));
        Assert.Equal(3, rare.Total);

        var knives = await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.Rare, "Knives"));
        Assert.Equal(["★ Karambit | Case Hardened"], knives.Skins.Select(x => x.Name));

        Assert.Equal(["★ Karambit | Case Hardened", "★ Sport Gloves | Pandora's Box"], (await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.Gold))).Skins.Select(x => x.Name));
        Assert.Equal(["AK-47 | Fire Serpent"], (await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.Red))).Skins.Select(x => x.Name));
        Assert.Equal(["AK-47 | Case Hardened"], (await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.Pink))).Skins.Select(x => x.Name));
        Assert.Equal(5, (await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.All))).Total);
    }

    [Fact]
    public async Task All_the_words_of_the_search_must_be_in_the_name_and_a_page_says_how_many_there_are()
    {
        var ak = await Gift(s => s.SearchSkinsAsync(_abbe, "ak case hardened", GiftGrade.All));
        Assert.Equal(["AK-47 | Case Hardened"], ak.Skins.Select(x => x.Name));

        Assert.Empty((await Gift(s => s.SearchSkinsAsync(_abbe, "karambit fade", GiftGrade.All))).Skins);

        var page = await Gift(s => s.SearchSkinsAsync(_abbe, "", GiftGrade.All, null, take: 2));
        Assert.Equal(2, page.Skins.Count);
        Assert.Equal(5, page.Total);
    }

    [Fact]
    public async Task Users_are_found_by_name_but_not_by_a_single_letter()
    {
        Assert.Equal(["Bantman"], (await Gift(s => s.SearchUsersAsync(_abbe, "bantm"))).Select(u => u.DisplayName));
        Assert.Empty(await Gift(s => s.SearchUsersAsync(_abbe, "b")));
    }

    [Fact]
    public async Task A_surprise_is_a_really_good_closed_skin_and_the_notification_does_not_give_it_away()
    {
        for (var i = 0; i < 20; i++) await Gift(s => s.SurpriseAsync(_abbe, _bantman, null, new Random(i)));

        var items = (await Inv(s => s.GetAsync(_bantman))).Items;
        Assert.Equal(20, items.Count);
        Assert.All(items, x => Assert.False(x.IsOpen));
        // the pool is the red and gold ones, so never the pink AK or the cheap pistol
        var given = await Gift(s => s.SurpriseAsync(_abbe, _bantman, "Grattis!", new Random(1)));
        Assert.DoesNotContain(given.Skin, new[] { "AK-47 | Case Hardened", "P250 | Sand Dune" });

        var note = (await _app.InboxAsync(_bantman)).First();
        Assert.Contains("överraskning", note.Title);
        Assert.DoesNotContain(given.Skin, note.Body);
        Assert.Contains("Grattis!", note.Body);

        await Assert.ThrowsAsync<DomainException>(() => Gift(s => s.SurpriseAsync(_stranger, _bantman, null)));
    }
}
