using System.Net;
using System.Text;
using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Items;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

/// <summary>A handler that answers from a function and counts the requests, so no test goes to the real network.</summary>
internal sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!.ToString());
        return Task.FromResult(answer(request));
    }
}

internal sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

public sealed class SkinCatalogTests : IDisposable
{
    private const string SampleList = """
    [
      {"id":"skin-karambit","name":"★ Karambit | Case Hardened","weapon":{"name":"Karambit"},"category":{"name":"Knives"},"pattern":{"name":"Case Hardened"},
       "min_float":0,"max_float":1,"rarity":{"name":"Covert","color":"#eb4b4b"},"image":"https://community.akamai.steamstatic.com/economy/image/karambit"},
      {"id":"skin-karambit-2","name":"★ Karambit | Case Hardened","weapon":{"name":"Karambit"},"category":{"name":"Knives"},"pattern":{"name":"Case Hardened"},
       "min_float":0,"max_float":1,"rarity":{"name":"Covert","color":"#eb4b4b"},"image":"https://community.akamai.steamstatic.com/economy/image/karambit2"},
      {"id":"skin-gloves","name":"★ Hand Wraps | Spruce DDPAT","weapon":{"name":"Hand Wraps"},"category":{"name":"Gloves"},"pattern":{"name":"Spruce DDPAT"},
       "min_float":0.06,"max_float":0.8,"rarity":{"name":"Extraordinary","color":"#eb4b4b"},"image":"https://community.akamai.steamstatic.com/economy/image/gloves"},
      {"id":"skin-ak","name":"AK-47 | Redline","weapon":{"name":"AK-47"},"category":{"name":"Rifles"},"pattern":{"name":"Redline"},
       "min_float":0.1,"max_float":0.7,"rarity":{"name":"Classified","color":"#d32ce6"},"image":"https://community.akamai.steamstatic.com/economy/image/ak"},
      {"id":"skin-p250","name":"P250 | Sand Dune","weapon":{"name":"P250"},"category":{"name":"Pistols"},"pattern":{"name":"Sand Dune"},
       "min_float":0,"max_float":0.5,"rarity":{"name":"Consumer Grade","color":"#b0c3d9"},"image":"https://community.akamai.steamstatic.com/economy/image/p250"},
      {"id":"skin-nopic","name":"No Picture | Skin","weapon":{"name":"X"},"category":{"name":"Rifles"},"pattern":{"name":"Y"},"rarity":{"name":"Restricted"}},
      {"id":"bad id!","name":"Bad | Id","rarity":{"name":"Restricted"},"image":"https://community.akamai.steamstatic.com/economy/image/bad"}
    ]
    """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "beerhere-skins-" + Guid.NewGuid().ToString("N"));
    private readonly TestClock _clock = new();

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;   // the saved file is stamped with the real time, so the clock starts there
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private CsSkinCatalog Catalog(ScriptedHandler handler) => new(new SingleClientFactory(handler),
        Options.Create(new SkinOptions { CacheDirectory = _dir, Url = "https://lists.example/skins.json" }), _clock, NullLogger<CsSkinCatalog>.Instance);

    private static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    private static HttpResponseMessage Png(int size = 500) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[size]) };

    [Fact]
    public async Task The_list_is_read_with_grades_floats_and_pictures_and_odd_entries_are_left_out()
    {
        var catalog = Catalog(new ScriptedHandler(_ => Ok(SampleList)));
        var list = await catalog.ListAsync();

        Assert.Equal(["skin-ak", "skin-gloves", "skin-karambit", "skin-p250"], list.Select(s => s.Id).Order());   // no duplicate name, no missing picture, no unsafe id
        var knife = list.Single(s => s.Id == "skin-karambit");
        Assert.Equal(SkinGrade.RareSpecial, knife.Grade);                       // a knife is a rare special item, though the list says Covert
        Assert.Equal("Karambit", knife.Weapon);
        Assert.Equal("Case Hardened", knife.Pattern);
        Assert.Equal("Knives", knife.Category);
        Assert.Equal(SkinGrade.RareSpecial, list.Single(s => s.Id == "skin-gloves").Grade);
        Assert.Equal(SkinGrade.Classified, list.Single(s => s.Id == "skin-ak").Grade);
        Assert.Equal(SkinGrade.Consumer, list.Single(s => s.Id == "skin-p250").Grade);
        Assert.Equal((0.06, 0.8), (list.Single(s => s.Id == "skin-gloves").MinFloat, list.Single(s => s.Id == "skin-gloves").MaxFloat));
        Assert.Equal("#d32ce6", list.Single(s => s.Id == "skin-ak").Color);
    }

    [Fact]
    public async Task The_list_is_fetched_once_and_kept_on_disk_for_next_time()
    {
        var first = new ScriptedHandler(_ => Ok(SampleList));
        await Catalog(first).ListAsync();
        Assert.Single(first.Requests);

        // a new start of the app: it reads the file and does not ask again
        var second = new ScriptedHandler(_ => throw new InvalidOperationException("no network wanted"));
        var list = await Catalog(second).ListAsync();
        Assert.Equal(4, list.Count);
        Assert.Empty(second.Requests);
    }

    [Fact]
    public async Task If_the_site_is_down_an_old_list_is_used_and_it_is_not_asked_again_at_once()
    {
        await Catalog(new ScriptedHandler(_ => Ok(SampleList))).ListAsync();
        _clock.Advance(TimeSpan.FromDays(8));   // the saved list is old

        var down = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var catalog = Catalog(down);
        Assert.Equal(4, (await catalog.ListAsync()).Count);   // the old one is better than none
        Assert.Single(down.Requests);
    }

    [Fact]
    public async Task Without_a_list_and_without_a_network_there_are_no_skins_and_the_site_is_not_hammered()
    {
        var down = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var catalog = Catalog(down);

        Assert.Empty(await catalog.ListAsync());
        Assert.Empty(await catalog.ListAsync());
        Assert.Single(down.Requests);                         // the second call did not try again

        _clock.Advance(TimeSpan.FromMinutes(6));
        await catalog.ListAsync();
        Assert.Equal(2, down.Requests.Count);                 // but a little later it does
    }

    [Fact]
    public async Task A_picture_is_fetched_small_once_and_kept()
    {
        var handler = new ScriptedHandler(r => r.RequestUri!.AbsoluteUri.EndsWith("skins.json") ? Ok(SampleList) : Png(900));
        var catalog = Catalog(handler);

        var picture = await catalog.GetPictureAsync("skin-ak");
        Assert.NotNull(picture);
        Assert.Equal("image/png", picture!.ContentType);
        Assert.Equal(900, picture.Data.Length);
        Assert.Contains(handler.Requests, r => r == "https://community.akamai.steamstatic.com/economy/image/ak/256fx256f");

        var before = handler.Requests.Count;
        Assert.NotNull(await catalog.GetPictureAsync("skin-ak"));
        Assert.Equal(before, handler.Requests.Count);          // the second time it comes from the disk
    }

    [Theory]
    [InlineData("not-in-the-list")]
    [InlineData("../../etc/passwd")]
    [InlineData("bad id!")]
    [InlineData("")]
    public async Task Only_skins_in_the_list_have_pictures_so_nothing_can_be_made_to_fetch_a_strange_address(string id)
    {
        var handler = new ScriptedHandler(_ => Ok(SampleList));
        var catalog = Catalog(handler);
        await catalog.ListAsync();
        var before = handler.Requests.Count;

        Assert.Null(await catalog.GetPictureAsync(id));
        Assert.Equal(before, handler.Requests.Count);
    }

    [Fact]
    public async Task Pictures_are_only_fetched_from_the_games_own_picture_servers()
    {
        var evil = SampleList.Replace("https://community.akamai.steamstatic.com/economy/image/ak", "https://evil.example/ak");
        var handler = new ScriptedHandler(_ => Ok(evil));
        var catalog = Catalog(handler);

        Assert.Null(await catalog.GetPictureAsync("skin-ak"));
        Assert.DoesNotContain(handler.Requests, r => r.Contains("evil.example"));
    }
}

public class BarSkinTests
{
    private static SkinInfo Skin(string id, SkinGrade grade, double min = 0, double max = 1) =>
        new(id, id, "W", "P", "Rifles", grade, SkinGrades.Name(grade), "#fff", min, max, "https://community.akamai.steamstatic.com/economy/image/" + id);

    private static readonly List<SkinInfo> Catalog =
        Enum.GetValues<SkinGrade>().SelectMany(g => Enumerable.Range(0, 5).Select(i => Skin($"{g}-{i}", g))).ToList();

    [Fact]
    public void A_bar_always_has_the_same_skin()
    {
        for (var i = 0; i < 30; i++)
            Assert.Equal(BarSkins.For(Catalog, $"osm:node/{i}"), BarSkins.For(Catalog, $"osm:node/{i}"));
        Assert.Null(BarSkins.For([], "osm:node/1"));
    }

    [Fact]
    public void About_a_third_of_the_bars_have_a_red_or_gold_skin_and_the_rest_have_the_commoner_ones()
    {
        var counts = Enumerable.Range(0, 20_000).Select(i => BarSkins.For(Catalog, $"osm:node/{i}")!.Grade).GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count() / 20_000.0 * 100);

        Assert.InRange(counts[SkinGrade.RareSpecial], 17.5, 22);     // gold: knives and gloves, about 20 %
        Assert.InRange(counts[SkinGrade.Covert], 14, 18);            // red, about 16 %
        Assert.InRange(counts[SkinGrade.Consumer], 16, 20);          // the plainest, about 18 %
        Assert.InRange(counts[SkinGrade.RareSpecial] + counts[SkinGrade.Covert], 32, 40);   // a third or more are red or gold
        Assert.True(counts.GetValueOrDefault(SkinGrade.Contraband) < 0.5);
    }

    [Fact]
    public void The_famous_knives_are_on_enough_bars_to_be_found_without_taking_over()
    {
        var stars = Enumerable.Range(0, 300).Select(i => Skin($"star-{i}", SkinGrade.RareSpecial)).ToList();
        var knife = new SkinInfo("karambit-ch", "★ Karambit | Case Hardened", "Karambit", "Case Hardened", "Knives", SkinGrade.RareSpecial, "Covert", "#eb4b4b", 0, 1, "https://x/y");
        var catalog = Catalog.Concat(stars).Append(knife).ToList();

        var picked = Enumerable.Range(0, 30_000).Select(i => BarSkins.For(catalog, $"osm:node/{i}")!).ToList();
        var starBars = picked.Where(p => p.Grade == SkinGrade.RareSpecial).ToList();

        Assert.True(picked.Count(p => p.Id == "karambit-ch") > 500);                                      // it exists, so it can be found
        Assert.InRange(starBars.Count(p => p.Id == "karambit-ch") / (double)starBars.Count, 0.20, 0.33);  // about a quarter of the gold bars (a third of the knife bars) have the famous knife
        Assert.InRange(starBars.Count / 30_000.0 * 100, 17.5, 22);                                      // and the share of gold bars is about 20 %
        Assert.Equal(BarSkins.For(catalog, "osm:node/77"), BarSkins.For(catalog, "osm:node/77"));
    }

    [Fact]
    public void A_quarter_of_the_other_gold_items_are_gloves_and_the_rest_are_knives()
    {
        var knives = Enumerable.Range(0, 120).Select(i => Skin($"knife-{i}", SkinGrade.RareSpecial) with { Category = "Knives" });
        var gloves = Enumerable.Range(0, 30).Select(i => Skin($"glove-{i}", SkinGrade.RareSpecial) with { Category = "Gloves" });
        var catalog = Catalog.Where(s => s.Grade != SkinGrade.RareSpecial).Concat(knives).Concat(gloves).ToList();

        var gold = Enumerable.Range(0, 40_000).Select(i => BarSkins.For(catalog, $"osm:node/{i}")!).Where(s => s.Grade == SkinGrade.RareSpecial).ToList();
        Assert.InRange(gold.Count(s => s.Category == "Gloves") / (double)gold.Count, 0.20, 0.30);
        Assert.InRange(gold.Count(s => s.Category == "Knives") / (double)gold.Count, 0.70, 0.80);
    }

    [Fact]
    public void A_missing_grade_falls_back_to_a_more_common_one()
    {
        var onlyCommon = new List<SkinInfo> { Skin("a", SkinGrade.Consumer), Skin("b", SkinGrade.Industrial) };
        for (var i = 0; i < 300; i++) Assert.NotNull(BarSkins.For(onlyCommon, $"osm:node/{i}"));
    }

    [Fact]
    public void A_rarer_skin_is_found_less_often_and_a_hot_week_helps_but_never_to_certainty()
    {
        Assert.True(SkinGrades.FindChance(SkinGrade.Consumer) > SkinGrades.FindChance(SkinGrade.Covert));
        Assert.True(SkinGrades.FindChance(SkinGrade.Covert) > SkinGrades.FindChance(SkinGrade.RareSpecial));
        Assert.Equal(14, SkinGrades.FindChance(SkinGrade.RareSpecial));
        Assert.Equal(35, SkinGrades.FindChance(SkinGrade.RareSpecial, 2));
        Assert.True(SkinGrades.FindChance(SkinGrade.Consumer, 2) <= 95);
    }

    [Fact]
    public void A_cleaner_and_rarer_skin_is_worth_more()
    {
        Assert.True(SkinGrades.Value(SkinGrade.RareSpecial, Wear.FieldTested) > SkinGrades.Value(SkinGrade.Covert, Wear.FieldTested));
        Assert.True(SkinGrades.Value(SkinGrade.Classified, Wear.FactoryNew) > SkinGrades.Value(SkinGrade.Classified, Wear.BattleScarred));
        Assert.Equal(3600, SkinGrades.Value(SkinGrade.RareSpecial, Wear.FactoryNew));
        Assert.Equal(1, SkinGrades.Value(SkinGrade.Consumer, Wear.BattleScarred) / 2);
    }
}

internal sealed class FakeSkinCatalog(params SkinInfo[] skins) : ISkinCatalog
{
    public Task<IReadOnlyList<SkinInfo>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SkinInfo>>(skins);
    public Task<SkinInfo?> FindAsync(string id, CancellationToken ct = default) => Task.FromResult(skins.FirstOrDefault(s => s.Id == id));
    public Task<SkinPicture?> GetPictureAsync(string id, CancellationToken ct = default) => Task.FromResult<SkinPicture?>(null);
}

public sealed class SkinFlowTests : IAsyncLifetime
{
    private static readonly SkinInfo Karambit = new("skin-karambit", "★ Karambit | Case Hardened", "Karambit", "Case Hardened", "Knives",
        SkinGrade.RareSpecial, "Covert", "#eb4b4b", 0.0, 1.0, "https://community.akamai.steamstatic.com/economy/image/karambit");
    private static readonly SkinInfo Gloves = new("skin-gloves", "★ Hand Wraps | Spruce DDPAT", "Hand Wraps", "Spruce DDPAT", "Gloves",
        SkinGrade.RareSpecial, "Extraordinary", "#eb4b4b", 0.06, 0.8, "https://community.akamai.steamstatic.com/economy/image/gloves");

    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync(s => s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Karambit)));
    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Inv<T>(Func<InventoryService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<InventoryService>()));

    [Fact]
    public async Task The_karambit_can_be_found_with_a_float_over_its_whole_range_and_stays_closed_until_opened()
    {
        var anna = await _app.AddUserAsync("Anna");

        var item = await Inv(s => s.FindSkinAsync(anna, "osm:node/1", "Pelikan", chanceRoll: 0, floatRoll: 0.0123, patternSeed: 387));
        Assert.NotNull(item);

        var closed = (await Inv(s => s.GetAsync(anna))).Items.Single();
        Assert.False(closed.IsOpen);
        Assert.Equal("Okänt föremål", closed.Name);
        Assert.Null(closed.ImageUrl);                  // the picture would give it away
        Assert.Null(closed.PatternSeed);
        Assert.Null(closed.Float);

        var opened = await Inv(s => s.OpenAsync(anna, item!.Id));
        Assert.Equal("★ Karambit | Case Hardened", opened.Name);
        Assert.Equal("/skins/skin-karambit.png", opened.ImageUrl);
        Assert.Equal(387, opened.PatternSeed);
        Assert.Equal("Rare Special ★", opened.GradeName);
        Assert.Equal("#eb4b4b", opened.Color);
        Assert.Equal(0.0123, opened.Float);
        Assert.Equal(Wear.FactoryNew, opened.Wear);
        Assert.Equal(3600 * 8, opened.Value);          // a ★ in Factory New, and pattern 387 is the blue gem
        Assert.True(opened.IsSkin);
        Assert.Equal("🔪", opened.Emoji);
    }

    [Theory]
    [InlineData(0.0, 0.06)]
    [InlineData(1.0, 0.8)]
    [InlineData(0.5, 0.43)]
    public async Task A_skins_float_is_spread_over_its_own_range(double roll, double expected)
    {
        var app = await TestApp.CreateAsync(s => s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Gloves)));
        try
        {
            var anna = await app.AddUserAsync("Anna");
            var item = await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().FindSkinAsync(anna, "osm:node/1", "Bar", 0, roll, 1));
            Assert.Equal(expected, item!.Float, 6);
        }
        finally { await app.DisposeAsync(); }
    }

    [Fact]
    public async Task A_chance_roll_above_the_chance_finds_nothing_and_a_hot_bar_has_better_odds()
    {
        var anna = await _app.AddUserAsync("Anna");
        Assert.Null(await Inv(s => s.FindSkinAsync(anna, "osm:node/1", "Bar", chanceRoll: 99.9, floatRoll: 0.5, patternSeed: 1)));    // a ★ is found 14 % of the time

        var now = _app.Clock.GetUtcNow();
        var normal = Enumerable.Range(0, 5000).Select(i => $"osm:node/{i}").First(b => BarDrops.LevelFor(b, now) == 0);
        var hot = Enumerable.Range(0, 5000).Select(i => $"osm:node/{i}").First(b => BarDrops.LevelFor(b, now) == 2);
        Assert.Equal(14, (await Inv(s => s.BarSkinAsync(normal)))!.ChancePercent);
        Assert.Equal(35, (await Inv(s => s.BarSkinAsync(hot)))!.ChancePercent);

        Assert.Null(await Inv(s => s.FindSkinAsync(anna, normal, "Bar", chanceRoll: 20, floatRoll: 0.5, patternSeed: 1)));           // 20 is over 14
        Assert.NotNull(await Inv(s => s.FindSkinAsync(anna, hot, "Bar", chanceRoll: 20, floatRoll: 0.5, patternSeed: 1)));           // but under 35
    }

    [Fact]
    public async Task The_bar_sheet_knows_the_skin_and_its_picture()
    {
        var view = await Inv(s => s.BarSkinAsync("osm:node/1"));
        Assert.Equal("★ Karambit | Case Hardened", view!.Name);
        Assert.Equal("/skins/skin-karambit.png", view.ImageUrl);
        Assert.Equal("Rare Special ★", view.GradeName);
    }

    [Fact]
    public async Task A_skin_can_be_sold_for_its_value_and_the_reel_is_filled_with_skins()
    {
        var anna = await _app.AddUserAsync("Anna");
        var item = await Inv(s => s.FindSkinAsync(anna, "osm:node/1", "Bar", 0, 0.9, 5));
        await Inv(s => s.OpenAsync(anna, item!.Id));
        var coins = (await Inv(s => s.GetAsync(anna))).Coins;

        var price = await Inv(s => s.SellAsync(anna, item!.Id));
        Assert.Equal(SkinGrades.Value(SkinGrade.RareSpecial, Wear.BattleScarred), price);
        Assert.Equal(coins + price, (await Inv(s => s.GetAsync(anna))).Coins);

        var reel = await Inv(s => s.ReelAsync(30));
        Assert.Equal(30, reel.Count);
        Assert.All(reel, c => Assert.Equal("/skins/skin-karambit.png", c.ImageUrl));
    }

    [Fact]
    public async Task Without_a_catalog_nothing_breaks_and_no_skin_is_found()
    {
        var app = await TestApp.CreateAsync();   // the test default: no skins
        try
        {
            var anna = await app.AddUserAsync("Anna");
            var service = app.RunAsync(sp => sp.GetRequiredService<InventoryService>().FindSkinAsync(anna, "osm:node/1", "Bar", 0, 0, 1));
            Assert.Null(await service);
            Assert.Null(await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().BarSkinAsync("osm:node/1")));
            Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().ReelAsync(10)));
        }
        finally { await app.DisposeAsync(); }
    }
}
