using System.Net;
using System.Text;
using BeerHere.Application;
using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;
using BeerHere.Infrastructure.Bars;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Tests;

public sealed class BarTileCacheTests : IAsyncLifetime
{
    // Tile 1977:301 covers lat 59.31–59.34, lon 18.06–18.12.
    private static readonly GeoBounds InsideOneTile = new(59.315, 18.07, 59.325, 18.09);

    private const string Overpass = """
        {"elements":[
          {"type":"node","id":1,"lat":59.32,"lon":18.08,"tags":{"amenity":"pub","name":"Pub Anchor"}},
          {"type":"node","id":2,"lat":59.335,"lon":18.10,"tags":{"amenity":"bar","name":"Elsewhere In Tile"}},
          {"type":"node","id":3,"lat":59.50,"lon":18.50,"tags":{"amenity":"pub","name":"Far Away"}}
        ]}
        """;

    private sealed class Handler : HttpMessageHandler
    {
        public int Calls;
        public bool Fail;
        public TimeSpan Delay = TimeSpan.Zero;
        public string Body = Overpass;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            return Fail
                ? new HttpResponseMessage(HttpStatusCode.BadGateway)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
        }
    }

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beerhere-tiles-{Guid.NewGuid():N}.db");
    private readonly Handler _handler = new();
    private ServiceProvider _sp = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task<IBarFinder> BuildAsync(TimeSpan? tileMaxAge = null, bool withExtraPlaces = false)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={_dbPath};Pooling=False",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new TestHostEnvironment());
        services.AddApplication();
        services.AddInfrastructure(config);
        services.Configure<OsmOptions>(o =>
        {
            o.OverpassUrls = ["https://overpass.test/api"];
            o.SeedAreas = [];
            if (!withExtraPlaces) o.ExtraPlaces = [];   // most tests are about the tile cache; hand-added places have their own test
            if (tileMaxAge is { } age) o.TileMaxAge = age;
        });
        services.AddHttpClient<OsmBarFinder>().ConfigurePrimaryHttpMessageHandler(() => _handler);
        _sp = services.BuildServiceProvider();

        using (var scope = _sp.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

        return _sp.CreateScope().ServiceProvider.GetRequiredService<IBarFinder>();
    }

    public async Task DisposeAsync()
    {
        if (_sp is not null) await _sp.DisposeAsync();
        foreach (var f in new[] { _dbPath, _dbPath + "-shm", _dbPath + "-wal" })
            if (File.Exists(f)) File.Delete(f);
    }


    [Fact]
    public async Task Near_me_is_answered_from_the_cache_and_asks_the_map_only_once_for_the_tile()
    {
        var finder = await BuildAsync();

        var first = await finder.SearchNearbyAsync(new GeoPosition(59.32, 18.081), 500, new BarSearchOptions());
        var second = await finder.SearchNearbyAsync(new GeoPosition(59.3205, 18.0805), 300, new BarSearchOptions());
        var third = await finder.SearchNearbyAsync(new GeoPosition(59.335, 18.10), 400, new BarSearchOptions());

        Assert.Equal(["Pub Anchor"], first.Select(b => b.Name));
        Assert.Equal(["Pub Anchor"], second.Select(b => b.Name));
        Assert.Equal(["Elsewhere In Tile"], third.Select(b => b.Name));
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task A_stout_tag_from_the_map_survives_the_cache()
    {
        _handler.Body = """{"elements":[{"type":"node","id":7,"lat":59.32,"lon":18.08,"tags":{"amenity":"restaurant","name":"Southside","drink:guinness":"yes"}}]}""";
        var finder = await BuildAsync();

        var first = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());
        var again = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());

        Assert.True(Assert.Single(first).ServesStout);
        Assert.True(Assert.Single(again).ServesStout);
        Assert.True(first[0].BeerFocused);
    }

    [Fact]
    public async Task Moving_the_map_over_a_tile_that_was_just_read_costs_no_database_query()
    {
        var finder = await BuildAsync();
        Assert.Equal(1, (await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions())).Count);

        // wipe the stored places behind the cache's back: what is in memory is still served
        using (var scope = _sp.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().CachedBars.ExecuteDeleteAsync();

        Assert.Equal(1, (await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions())).Count);
    }

    [Fact]
    public async Task Hand_added_places_like_Lykke_are_shown_with_the_found_ones()
    {
        var finder = await BuildAsync(withExtraPlaces: true);
        var aroundNytorget = new GeoBounds(59.310, 18.075, 59.320, 18.090);

        var all = await finder.SearchInBoundsAsync(aroundNytorget, new BarSearchOptions());
        var lykke = Assert.Single(all, b => b.Name == "Lykke");
        Assert.Equal(BarKind.Cafe, lykke.Kind);
        Assert.True(lykke.BeerFocused);

        // also in the "only beer" view, and not outside its area
        Assert.Contains(await finder.SearchInBoundsAsync(aroundNytorget, new BarSearchOptions(BeerFocusedOnly: true)), b => b.Name == "Lykke");
        Assert.DoesNotContain(await finder.SearchInBoundsAsync(new GeoBounds(59.40, 18.0, 59.41, 18.01), new BarSearchOptions()), b => b.Name == "Lykke");
    }
    [Fact]
    public async Task First_view_downloads_the_tile_and_later_views_use_the_database()
    {
        var finder = await BuildAsync();

        var first = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());
        var second = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());

        Assert.Equal("Pub Anchor", Assert.Single(first).Name);
        Assert.Equal(first.Select(b => b.ExternalId), second.Select(b => b.ExternalId));
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task A_view_is_filtered_to_its_own_rectangle_but_the_whole_tile_is_cached()
    {
        var finder = await BuildAsync();

        await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());
        var other = await finder.SearchInBoundsAsync(new GeoBounds(59.33, 18.09, 59.339, 18.11), new BarSearchOptions());

        Assert.Equal("Elsewhere In Tile", Assert.Single(other).Name);
        Assert.Equal(1, _handler.Calls); // same tile: no new download
    }

    [Fact]
    public async Task Concurrent_requests_share_one_download()
    {
        _handler.Delay = TimeSpan.FromMilliseconds(300);
        var finder = await BuildAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions())));

        Assert.All(results, r => Assert.Single(r));
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task Download_failure_without_cached_data_is_reported()
    {
        _handler.Fail = true;
        var finder = await BuildAsync();
        await Assert.ThrowsAsync<BarSearchUnavailableException>(() =>
            finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions()));
    }

    [Fact]
    public async Task Failed_refresh_of_an_old_tile_still_serves_the_old_data()
    {
        var finder = await BuildAsync(tileMaxAge: TimeSpan.Zero); // every tile counts as stale

        await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());
        _handler.Fail = true;
        var bars = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());

        Assert.Equal("Pub Anchor", Assert.Single(bars).Name);
        await WaitForAsync(() => _handler.Calls == 2); // it did try to refresh, in the background
        await Task.Delay(300);   // let the failed attempt finish before the database file is deleted
    }

    [Fact]
    public async Task An_old_tile_is_shown_at_once_and_renewed_in_the_background()
    {
        var finder = await BuildAsync(tileMaxAge: TimeSpan.Zero);
        await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());   // the first view has to wait for the download

        _handler.Delay = TimeSpan.FromSeconds(3);
        _handler.Body = Overpass.Replace("Pub Anchor", "Pub Renewed");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var old = await finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions());
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"waited {watch.Elapsed} for a refresh");
        Assert.Equal("Pub Anchor", Assert.Single(old).Name);                         // the old data now
        await WaitForAsync(() => _handler.Calls == 2, TimeSpan.FromSeconds(10));
        await WaitForAsync(() => finder.SearchInBoundsAsync(InsideOneTile, new BarSearchOptions()).Result.Any(b => b.Name == "Pub Renewed"), TimeSpan.FromSeconds(10));
    }

    private static async Task WaitForAsync(Func<bool> done, TimeSpan? within = null)
    {
        var until = DateTime.UtcNow + (within ?? TimeSpan.FromSeconds(5));
        while (!done() && DateTime.UtcNow < until) await Task.Delay(50);
        Assert.True(done(), "the background refresh did not happen");
    }

    [Fact]
    public async Task Too_many_tiles_asks_the_user_to_zoom_in()
    {
        var finder = await BuildAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            finder.SearchInBoundsAsync(new GeoBounds(58.0, 17.0, 59.0, 19.0), new BarSearchOptions()));
    }

    [Fact]
    public async Task Beer_only_filter_applies_to_cached_data()
    {
        var finder = await BuildAsync();
        var all = await finder.SearchInBoundsAsync(new GeoBounds(59.31, 18.06, 59.34, 18.12), new BarSearchOptions());
        var beer = await finder.SearchInBoundsAsync(new GeoBounds(59.31, 18.06, 59.34, 18.12), new BarSearchOptions(BeerFocusedOnly: true));

        Assert.Equal(2, all.Count);
        Assert.Single(beer); // the pub; the plain bar is dropped
    }

    [Theory]
    [InlineData(59.3105, 18.07, 1977, 301)]
    [InlineData(59.0, 18.0, 1966, 300)]
    public void Tile_indexes(double lat, double lon, int latIdx, int lonIdx)
    {
        var tiles = Infrastructure.Bars.Cache.BarTileCache.TilesFor(new GeoBounds(lat, lon, lat + 0.001, lon + 0.001));
        Assert.Equal(new Infrastructure.Bars.Cache.BarTileCache.Tile(latIdx, lonIdx), Assert.Single(tiles));
    }
}
