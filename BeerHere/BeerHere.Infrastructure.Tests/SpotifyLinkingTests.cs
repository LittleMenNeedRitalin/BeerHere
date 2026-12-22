using System.Net;
using System.Text;
using BeerHere.Application.Hitster;
using BeerHere.Domain.Hitster;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Hitster;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class SpotifyLinkingTests : IAsyncLifetime
{
    private const string IdA = "0123456789abcdefghijkl", IdB = "1123456789abcdefghijkl", IdC = "2123456789abcdefghijkl";
    private TestApp _app = null!;
    private UserId _admin, _plain;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _admin = await _app.AddUserAsync("Abbe");
        _plain = await _app.AddUserAsync("Stina");
        await _app.RunAsync(async sp =>
        {
            (await sp.GetRequiredService<IUserRepository>().GetAsync(_admin))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private static SpotifyCandidate C(string id, string name, string artist, string album, int? year) => new(id, name, [artist], album, year);

    private sealed class FakeFinder(Func<string, string, IReadOnlyList<SpotifyCandidate>> answer, bool configured = true) : ISpotifyTrackFinder
    {
        public int Calls;
        public bool Configured => configured;
        public Task<IReadOnlyList<SpotifyCandidate>> SearchAsync(string artist, string title, CancellationToken ct = default) { Calls++; return Task.FromResult(answer(artist, title)); }
    }

    private Task<T> Library<T>(ISpotifyTrackFinder finder, Func<HitsterLibraryService, Task<T>> f) => _app.RunAsync(sp =>
        f(new HitsterLibraryService(sp.GetRequiredService<IHitsterTrackRepository>(), sp.GetRequiredService<IUserRepository>(), sp.GetRequiredService<IUnitOfWork>(), finder)));

    [Fact]
    public void The_original_recording_is_chosen_and_live_remix_karaoke_and_wrong_artists_are_not()
    {
        var pick = SpotifyMatching.Pick("ABBA", "Dancing Queen", [
            C("a1", "Dancing Queen - Live", "ABBA", "Live at Wembley", 1979),
            C("a2", "Dancing Queen", "Karaoke Hits", "Karaoke Classics", 2005),
            C("a3", "Dancing Queen - Remastered 2001", "ABBA", "Gold", 2008),
            C("a4", "Dancing Queen", "ABBA", "Arrival", 1976),
            C("a5", "Dancing Queen (Remix)", "ABBA", "Remixes", 1999),
            C("a6", "Dancing Queen", "Some Cover Band", "Hits", 2010),
        ]);
        Assert.Equal("a4", pick?.Id);
    }

    [Fact]
    public void A_title_that_really_is_a_live_song_may_be_live_and_nothing_close_gives_no_match()
    {
        Assert.Equal("x", SpotifyMatching.Pick("Queen", "Live and Let Die", [C("x", "Live and Let Die", "Queen", "Greatest Hits", 1981)])?.Id);
        Assert.Null(SpotifyMatching.Pick("ABBA", "Waterloo", [C("y", "Waterloo Sunset", "The Kinks", "Something Else", 1967)]));
        Assert.Null(SpotifyMatching.Pick("ABBA", "Waterloo", []));
        Assert.Equal("z", SpotifyMatching.Pick("Beyoncé feat. Jay-Z", "Crazy in Love", [C("z", "Crazy In Love (feat. JAY-Z)", "Beyoncé", "Dangerously in Love", 2003)])?.Id);
    }

    [Fact]
    public async Task Without_keys_nothing_is_searched_or_linked()
    {
        var finder = new FakeFinder((_, _) => [], configured: false);
        var result = await Library(finder, s => s.AutoLinkAsync(_admin, []));
        Assert.False(result.Configured);
        Assert.Empty(result.Linked);
        Assert.Equal(0, finder.Calls);
    }

    [Fact]
    public async Task Only_the_owner_may_search_and_a_found_song_is_linked_but_an_existing_link_is_never_changed()
    {
        var first = HitsterCatalog.All[0];
        await Library(new FakeFinder((_, _) => []), s => s.SetLinkAsync(_admin, first.Key, IdA).ContinueWith(_ => 0));
        var finder = new FakeFinder((artist, title) => [C(IdB, title, artist, "Album", 1990)]);

        await Assert.ThrowsAsync<DomainException>(() => Library(finder, s => s.AutoLinkAsync(_plain, [])));

        var result = await Library(finder, s => s.AutoLinkAsync(_admin, [], batch: 5));
        Assert.Equal(5, result.Linked.Count);
        Assert.Equal(5, finder.Calls);
        Assert.DoesNotContain(result.Linked, l => l.Key == first.Key);
        Assert.Equal(HitsterCatalog.All.Count - 1 - 5, result.Remaining);

        var rows = await Library(finder, s => s.ListAsync(_admin));
        Assert.Equal(IdA, rows.Single(r => r.Key == first.Key).SpotifyId);
        Assert.Equal(6, rows.Count(r => r.SpotifyId is not null));
    }

    [Fact]
    public async Task A_song_that_finds_nothing_is_not_asked_for_again_in_the_next_round()
    {
        var finder = new FakeFinder((_, _) => []);
        var one = await Library(finder, s => s.AutoLinkAsync(_admin, [], batch: 3));
        Assert.Empty(one.Linked);
        Assert.Equal(3, one.Tried.Count);

        var two = await Library(finder, s => s.AutoLinkAsync(_admin, one.Tried, batch: 3));
        Assert.Equal(6, two.Tried.Count);
        Assert.Empty(two.Tried.Take(3).Except(one.Tried));
    }

    [Fact]
    public async Task When_spotify_asks_us_to_wait_the_round_stops_with_a_calm_message_and_keeps_what_it_got()
    {
        var calls = 0;
        var finder = new ThrowingFinder(() => ++calls == 3 ? throw new SpotifyBusyException(TimeSpan.FromSeconds(20)) : [C(IdC, "x", "x", "x", 2000)]);
        var result = await Library(finder, s => s.AutoLinkAsync(_admin, [], batch: 10));
        Assert.NotNull(result.Stopped);
        Assert.Contains("20", result.Stopped);
        Assert.Equal(2, result.Tried.Count);
    }

    private sealed class ThrowingFinder(Func<IReadOnlyList<SpotifyCandidate>> answer) : ISpotifyTrackFinder
    {
        public bool Configured => true;
        public Task<IReadOnlyList<SpotifyCandidate>> SearchAsync(string artist, string title, CancellationToken ct = default) => Task.FromResult(answer());
    }

    // ---- the real finder against a pretend Spotify ----

    private sealed class FakeSpotify : HttpMessageHandler
    {
        public readonly List<(string Url, string? Auth)> Requests = [];
        public HttpStatusCode SearchStatus = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString()));
            HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (request.RequestUri.Host == "accounts.spotify.com") return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"tok","token_type":"Bearer","expires_in":3600}"""));
            if (SearchStatus != HttpStatusCode.OK) return Task.FromResult(Json(SearchStatus, "{}"));
            return Task.FromResult(Json(HttpStatusCode.OK, """{"tracks":{"items":[{"id":"0123456789abcdefghijkl","name":"Waterloo","artists":[{"name":"ABBA"}],"album":{"name":"Waterloo","release_date":"1974-03-04"}},{"id":"bad","name":"Short id","artists":[],"album":{"name":"x","release_date":"1999"}}]}}"""));
        }
    }

    private static SpotifyTrackFinder Finder(FakeSpotify handler, SpotifyOptions options, TimeProvider? clock = null)
    {
        var services = new ServiceCollection();
        services.AddHttpClient(SpotifyTrackFinder.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        return new SpotifyTrackFinder(factory, Options.Create(options), clock ?? TimeProvider.System);
    }

    [Fact]
    public async Task The_finder_logs_in_once_searches_with_the_token_and_reads_the_answer()
    {
        var spotify = new FakeSpotify();
        var finder = Finder(spotify, new SpotifyOptions { ClientId = "id", ClientSecret = "secret" });
        var first = await finder.SearchAsync("ABBA", "Waterloo");
        await finder.SearchAsync("ABBA", "Waterloo");

        var hit = Assert.Single(first);
        Assert.Equal(("0123456789abcdefghijkl", "Waterloo", "ABBA", "Waterloo", 1974), (hit.Id, hit.Name, hit.Artists[0], hit.Album, hit.Year));
        Assert.Single(spotify.Requests, r => r.Url.Contains("accounts.spotify.com"));
        Assert.All(spotify.Requests.Where(r => r.Url.Contains("/v1/search")), r => Assert.Equal("Bearer tok", r.Auth));
        Assert.Contains("market=SE", spotify.Requests.Last().Url);
    }

    [Fact]
    public async Task The_finder_without_keys_never_calls_out_and_a_busy_spotify_says_how_long_to_wait()
    {
        var quiet = new FakeSpotify();
        var none = Finder(quiet, new SpotifyOptions());
        Assert.False(none.Configured);
        Assert.Empty(await none.SearchAsync("ABBA", "Waterloo"));
        Assert.Empty(quiet.Requests);

        var busy = new FakeSpotify { SearchStatus = HttpStatusCode.TooManyRequests };
        await Assert.ThrowsAsync<SpotifyBusyException>(() => Finder(busy, new SpotifyOptions { ClientId = "id", ClientSecret = "s" }).SearchAsync("ABBA", "Waterloo"));

        var broken = new FakeSpotify { SearchStatus = HttpStatusCode.InternalServerError };
        await Assert.ThrowsAsync<SpotifyUnavailableException>(() => Finder(broken, new SpotifyOptions { ClientId = "id", ClientSecret = "s" }).SearchAsync("ABBA", "Waterloo"));
    }
}
