using System.Net;
using System.Text;
using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;
using BeerHere.Infrastructure.Bars;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Tests;

public class OsmBarFinderTests
{
    private const string NominatimSodermalm = """
        [{"osm_type":"relation","osm_id":5695402,"lat":"59.3159","lon":"18.0779","display_name":"Södermalm, Stockholm, Sverige"}]
        """;

    private const string OverpassJson = """
        {"elements":[
          {"type":"node","id":1,"lat":59.31,"lon":18.07,"tags":{"amenity":"pub","name":"Pub Anchor","addr:street":"Folkungagatan","addr:housenumber":"1","addr:city":"Stockholm","website":"https://example.com","opening_hours":"Mo-Su 12:00-24:00"}},
          {"type":"way","id":2,"center":{"lat":59.32,"lon":18.08},"tags":{"amenity":"bar","name":"Cocktail Bar"}},
          {"type":"node","id":3,"lat":59.33,"lon":18.09,"tags":{"amenity":"restaurant","name":"Södermalms Ölhall"}},
          {"type":"node","id":4,"lat":59.34,"lon":18.10,"tags":{"amenity":"restaurant","name":"Pizzeria Roma"}},
          {"type":"node","id":5,"lat":59.35,"lon":18.11,"tags":{"craft":"brewery","name":"Stadsbryggeriet","website":"javascript:alert(1)"}},
          {"type":"node","id":6,"lat":59.36,"lon":18.12,"tags":{"amenity":"pub"}},
          {"type":"node","id":7,"lat":59.37,"lon":18.13,"tags":{"amenity":"restaurant","name":"Taproom Kök","brewery":"yes"}}
        ]}
        """;

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static OsmBarFinder Create(FakeHandler handler, params string[] overpassUrls) =>
        new(new HttpClient(handler),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new OsmOptions { OverpassUrls = [.. overpassUrls], HedgeDelay = TimeSpan.FromMilliseconds(50), AttemptTimeout = TimeSpan.FromSeconds(5) }));


    [Fact]
    public void Pictures_come_from_Wikimedia_Commons_or_https_image_links_only()
    {
        // a Commons file in the wikimedia_commons tag (spaces and special characters are handled)
        var (url, source) = OsmBarFinder.PictureFrom("File:Pub Anchor, Södermalm.jpg", null);
        Assert.Equal("https://commons.wikimedia.org/wiki/Special:FilePath/Pub_Anchor%2C_S%C3%B6dermalm.jpg?width=640", url);
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Pub_Anchor%2C_S%C3%B6dermalm.jpg", source);

        // a Commons file page in the image tag
        Assert.NotNull(OsmBarFinder.PictureFrom(null, "https://commons.wikimedia.org/wiki/File:Bar.jpg").ImageUrl);

        // a direct https picture link
        Assert.Equal("https://example.com/photos/bar.jpg", OsmBarFinder.PictureFrom(null, "https://example.com/photos/bar.jpg").ImageUrl);

        // not accepted: categories, plain http, pages that are not pictures, nonsense
        Assert.Null(OsmBarFinder.PictureFrom("Category:Pubs in Stockholm", null).ImageUrl);
        Assert.Null(OsmBarFinder.PictureFrom(null, "http://example.com/bar.jpg").ImageUrl);
        Assert.Null(OsmBarFinder.PictureFrom(null, "https://example.com/gallery").ImageUrl);
        Assert.Null(OsmBarFinder.PictureFrom("File:../../etc/passwd", null).ImageUrl);
        Assert.Null(OsmBarFinder.PictureFrom(null, null).ImageUrl);
    }

    [Fact]
    public void A_Commons_category_gives_the_first_usable_picture_and_places_with_only_a_category_are_listed()
    {
        const string answer = """
        {"query":{"pages":{
          "111":{"title":"File:Map.svg","index":1,"imageinfo":[{"thumburl":"https://upload.wikimedia.org/x/Map.svg.png","descriptionurl":"https://commons.wikimedia.org/wiki/File:Map.svg","mime":"image/svg+xml"}]},
          "222":{"title":"File:Pub.jpg","index":2,"imageinfo":[{"thumburl":"https://upload.wikimedia.org/thumb/Pub.jpg/640px-Pub.jpg","descriptionurl":"https://commons.wikimedia.org/wiki/File:Pub.jpg","mime":"image/jpeg"}]},
          "333":{"title":"File:Other.jpg","index":3,"imageinfo":[{"thumburl":"https://upload.wikimedia.org/thumb/Other.jpg/640px-Other.jpg","descriptionurl":"https://commons.wikimedia.org/wiki/File:Other.jpg","mime":"image/jpeg"}]}
        }}}
        """;
        var picture = OsmBarFinder.PictureFromCommonsApi(answer);
        Assert.Equal("https://upload.wikimedia.org/thumb/Pub.jpg/640px-Pub.jpg", picture!.Value.ImageUrl);   // the SVG is skipped
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Pub.jpg", picture.Value.SourceUrl);

        // addresses outside Wikimedia are never used, and an empty answer gives nothing
        Assert.Null(OsmBarFinder.PictureFromCommonsApi("""{"query":{"pages":{"1":{"index":1,"imageinfo":[{"thumburl":"https://evil.example/a.jpg","descriptionurl":"https://evil.example/p","mime":"image/jpeg"}]}}}}"""));
        Assert.Null(OsmBarFinder.PictureFromCommonsApi("{}"));

        const string overpass = """
        {"elements":[
          {"type":"node","id":1,"lat":59.31,"lon":18.07,"tags":{"amenity":"pub","name":"Anchor","wikimedia_commons":"Category:Pub Anchor"}},
          {"type":"node","id":2,"lat":59.31,"lon":18.07,"tags":{"amenity":"pub","name":"Direct","wikimedia_commons":"File:Direct.jpg"}},
          {"type":"node","id":3,"lat":59.31,"lon":18.07,"tags":{"amenity":"pub","name":"Plain"}}
        ]}
        """;
        var bars = OsmBarFinder.ParseBarsCore(overpass, out var categories);
        Assert.Equal("Category:Pub Anchor", Assert.Single(categories).Value);
        Assert.Equal("osm:node/1", categories.Keys.Single());
        Assert.NotNull(bars.Single(b => b.Name == "Direct").ImageUrl);
        Assert.Null(bars.Single(b => b.Name == "Plain").ImageUrl);
    }
    [Fact]
    public void Nightclubs_and_restaurants_that_are_really_bars_are_found_too()
    {
        var q = OsmBarFinder.BuildQuery("(around:1000,59.31,18.07)", null, 50);
        Assert.Contains("nightclub", q);
        Assert.Contains("[\"bar\"=\"yes\"]", q);

        const string json = """
            {"elements":[
              {"type":"node","id":1,"lat":59.31,"lon":18.07,"tags":{"amenity":"nightclub","name":"Fasching"}},
              {"type":"node","id":2,"lat":59.31,"lon":18.07,"tags":{"amenity":"restaurant","name":"Riggan Bar"}},
              {"type":"node","id":3,"lat":59.31,"lon":18.07,"tags":{"amenity":"restaurant","name":"Hotellets krog","bar":"yes"}},
              {"type":"node","id":4,"lat":59.31,"lon":18.07,"tags":{"amenity":"cafe","name":"Vinbar Ett"}},
              {"type":"node","id":5,"lat":59.31,"lon":18.07,"tags":{"amenity":"restaurant","name":"Barbaros Pizza"}}
            ]}
            """;
        var bars = OsmBarFinder.ParseBars(json);
        Assert.Equal(BarKind.Bar, bars.Single(b => b.Name == "Fasching").Kind);
        Assert.Equal(BarKind.Bar, bars.Single(b => b.Name == "Riggan Bar").Kind);
        Assert.Equal(BarKind.Bar, bars.Single(b => b.Name == "Hotellets krog").Kind);
        Assert.Equal(BarKind.Bar, bars.Single(b => b.Name == "Vinbar Ett").Kind);
        Assert.Equal(BarKind.Restaurant, bars.Single(b => b.Name == "Barbaros Pizza").Kind);   // "bar" inside another word does not count
    }

    [Fact]
    public void ParseBars_classifies_and_filters()
    {
        var bars = OsmBarFinder.ParseBars(OverpassJson);

        Assert.DoesNotContain(bars, b => b.ExternalId == "osm:node/6"); // unnamed
        var pub = bars.Single(b => b.ExternalId == "osm:node/1");
        Assert.Equal(BarKind.Pub, pub.Kind);
        Assert.True(pub.BeerFocused);
        Assert.Equal("Folkungagatan 1, Stockholm", pub.Address);
        Assert.Equal("https://example.com/", pub.Website);

        var cocktail = bars.Single(b => b.ExternalId == "osm:way/2");
        Assert.Equal(BarKind.Bar, cocktail.Kind);
        Assert.False(cocktail.BeerFocused);
        Assert.Equal(59.32, cocktail.Position.Latitude); // taken from "center"

        Assert.True(bars.Single(b => b.ExternalId == "osm:node/3").BeerFocused);   // restaurant named "Ölhall"
        Assert.False(bars.Single(b => b.ExternalId == "osm:node/4").BeerFocused);  // ordinary restaurant
        Assert.True(bars.Single(b => b.ExternalId == "osm:node/7").BeerFocused);   // restaurant with brewery tag

        var brewery = bars.Single(b => b.ExternalId == "osm:node/5");
        Assert.Equal(BarKind.Brewery, brewery.Kind);
        Assert.Null(brewery.Website); // non-http(s) links are dropped
    }

    [Fact]
    public async Task SearchByArea_geocodes_then_queries_with_area_id()
    {
        string? overpassBody = null;
        var handler = new FakeHandler(req =>
        {
            if (req.RequestUri!.Host.Contains("nominatim")) return Json(NominatimSodermalm);
            overpassBody = req.Content!.ReadAsStringAsync().Result;
            return Json(OverpassJson);
        });

        var result = await Create(handler, "https://overpass.test/api").SearchByAreaAsync("Södermalm", new BarSearchOptions());

        Assert.Equal("Södermalm, Stockholm, Sverige", result.AreaLabel);
        Assert.Equal(6, result.Bars.Count);
        Assert.Contains("area%28id%3A3605695402%29", overpassBody); // 3600000000 + relation id
        Assert.Contains("countrycodes=se", handler.Urls[0]);
    }

    [Fact]
    public async Task SearchByArea_unknown_area_returns_empty_without_calling_overpass()
    {
        var handler = new FakeHandler(_ => Json("[]"));
        var result = await Create(handler, "https://overpass.test/api").SearchByAreaAsync("Zzzzqqq", new BarSearchOptions());
        Assert.Null(result.AreaLabel);
        Assert.Empty(result.Bars);
        Assert.Single(handler.Urls);
    }

    [Fact]
    public async Task Overpass_falls_back_to_next_server_when_first_is_overloaded()
    {
        var handler = new FakeHandler(req =>
            req.RequestUri!.Host switch
            {
                "busy.test" => Json("busy", HttpStatusCode.BadGateway),
                _ => Json(OverpassJson),
            });

        var bars = await Create(handler, "https://busy.test/api", "https://ok.test/api")
            .SearchNearbyAsync(new GeoPosition(59.31, 18.07), 1000, new BarSearchOptions());

        Assert.Equal(6, bars.Count);
        Assert.Equal(["https://busy.test/api", "https://ok.test/api"], handler.Urls);
    }

    private sealed class SlowThenFastHandler : HttpMessageHandler
    {
        public List<string> Hosts { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Hosts) Hosts.Add(request.RequestUri!.Host);
            if (request.RequestUri.Host == "hang.test") await Task.Delay(TimeSpan.FromSeconds(30), ct); // never answers in time
            return Json(OverpassJson);
        }
    }

    [Fact]
    public async Task A_hanging_server_does_not_delay_the_answer_from_the_next_one()
    {
        var handler = new SlowThenFastHandler();
        var finder = new OsmBarFinder(new HttpClient(handler), new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new OsmOptions
            {
                OverpassUrls = ["https://hang.test/api", "https://ok.test/api"],
                HedgeDelay = TimeSpan.FromMilliseconds(100),
                AttemptTimeout = TimeSpan.FromSeconds(30),
            }));

        var started = DateTime.UtcNow;
        var bars = await finder.SearchNearbyAsync(new GeoPosition(59.31, 18.07), 1000, new BarSearchOptions());

        Assert.Equal(6, bars.Count);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.Contains("ok.test", handler.Hosts);
    }

    [Fact]
    public async Task Throws_unavailable_when_all_servers_fail()
    {
        var handler = new FakeHandler(_ => Json("busy", HttpStatusCode.GatewayTimeout));
        await Assert.ThrowsAsync<BarSearchUnavailableException>(() =>
            Create(handler, "https://a.test/api", "https://b.test/api")
                .SearchNearbyAsync(new GeoPosition(59.31, 18.07), 1000, new BarSearchOptions()));
    }

    [Fact]
    public async Task SearchInBounds_sends_bbox_to_overpass()
    {
        string? body = null;
        var handler = new FakeHandler(req => { body = req.Content!.ReadAsStringAsync().Result; return Json(OverpassJson); });

        var bars = await Create(handler, "https://overpass.test/api")
            .SearchInBoundsAsync(new GeoBounds(59.30, 18.05, 59.32, 18.09), new BarSearchOptions());

        Assert.Equal(6, bars.Count);
        Assert.Contains("%2859.3%2C18.05%2C59.32%2C18.09%29", body); // (south,west,north,east)
    }

    [Fact]
    public async Task BeerFocusedOnly_filters_results_and_results_are_cached()
    {
        var handler = new FakeHandler(_ => Json(OverpassJson));
        var finder = Create(handler, "https://overpass.test/api");
        var center = new GeoPosition(59.31, 18.07);

        var beer = await finder.SearchNearbyAsync(center, 1000, new BarSearchOptions(BeerFocusedOnly: true));
        var all = await finder.SearchNearbyAsync(center, 1000, new BarSearchOptions());

        Assert.DoesNotContain(beer, b => !b.BeerFocused);
        Assert.True(all.Count > beer.Count);
        Assert.Single(handler.Urls); // second call served from cache
    }

    [Fact]
    public void BuildQuery_contains_only_numeric_user_derived_values()
    {
        var q = OsmBarFinder.BuildQuery("(around:1000,59.31,18.07)", null, 50);
        Assert.StartsWith("[out:json]", q);
        Assert.Contains("out center tags 50;", q);
    }
}

public class BarServiceTests
{
    private sealed class StubFinder(IReadOnlyList<BarInfo> bars) : IBarFinder
    {
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions o, CancellationToken ct = default) =>
            Task.FromResult(new BarSearchResult("Område", null, bars));
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition c, int r, BarSearchOptions o, CancellationToken ct = default) =>
            Task.FromResult(bars);
        public GeoBounds? LastBounds { get; private set; }
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds b, BarSearchOptions o, CancellationToken ct = default)
        {
            LastBounds = b;
            return Task.FromResult(bars);
        }
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) =>
            Task.FromResult<AreaMatch?>(new AreaMatch("Område", new GeoPosition(59.3, 18.0)));
    }

    private static BarInfo Bar(string id, string name, bool beer, double lat = 59.3) =>
        new(id, name, BarKind.Pub, null, new GeoPosition(lat, 18.0), beer, null, null);

    [Fact]
    public async Task Area_search_puts_beer_focused_first_and_removes_duplicates()
    {
        var svc = new BarService(new StubFinder([Bar("1", "Zed", false), Bar("2", "Beta", true), Bar("2", "Beta", true), Bar("3", "Alfa", true)]));
        var result = await svc.SearchByAreaAsync("Södermalm", beerFocusedOnly: false);
        Assert.Equal(["Alfa", "Beta", "Zed"], result.Bars.Select(b => b.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    public async Task Area_search_rejects_short_input(string area)
    {
        var svc = new BarService(new StubFinder([]));
        await Assert.ThrowsAsync<DomainException>(() => svc.SearchByAreaAsync(area, false));
    }

    [Fact]
    public async Task Bounds_search_snaps_outwards_but_returns_only_bars_inside_the_view()
    {
        var finder = new StubFinder([Bar("in", "Inside", true, 59.3105), Bar("edge", "JustOutside", true, 59.3195)]);
        var svc = new BarService(finder);
        var view = new GeoBounds(59.3012, 18.0, 59.3112, 18.02);

        var bars = await svc.SearchInBoundsAsync(view, beerFocusedOnly: false);

        Assert.Equal("in", Assert.Single(bars).ExternalId);
        Assert.True(finder.LastBounds!.South <= view.South && finder.LastBounds.North >= view.North);
    }

    [Fact]
    public async Task Bounds_search_rejects_huge_areas()
    {
        var svc = new BarService(new StubFinder([]));
        await Assert.ThrowsAsync<DomainException>(() =>
            svc.SearchInBoundsAsync(new GeoBounds(58.0, 17.0, 60.0, 19.0), false));
    }

    [Fact]
    public async Task Nearby_search_sorts_by_distance()
    {
        var svc = new BarService(new StubFinder([Bar("far", "Far", true, 59.40), Bar("near", "Near", true, 59.301)]));
        var bars = await svc.SearchNearbyAsync(new GeoPosition(59.30, 18.0), 1000, false);
        Assert.Equal("near", bars[0].ExternalId);
    }
}
