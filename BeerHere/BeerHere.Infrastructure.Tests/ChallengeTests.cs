using BeerHere.Application.Bars;
using BeerHere.Application.Items;
using BeerHere.Application.Stout;
using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class ChallengeTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private const double Lat = 59.3, Lon = 18.0;
    private static readonly SkinInfo Knife = new("knife", "★ Karambit | Fade", "Karambit", "Fade", "Knives", SkinGrade.RareSpecial, "Extraordinary", "#eb4b4b", 0, 1, "https://x/k");

    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(null);
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult(new BarSearchResult(null, null, []));
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BarInfo>>([]);
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default)
        {
            var bar = new BarInfo("osm:node/1", "Southside", BarKind.Pub, null, new GeoPosition(Lat, Lon), true, null, null);
            IReadOnlyList<BarInfo> list = center.DistanceKmTo(bar.Position) * 1000 <= radiusMeters ? [bar] : [];
            return Task.FromResult(list);
        }
    }

    private static Task<TestApp> NewApp() => TestApp.CreateAsync(s =>
    {
        s.AddScoped<IBarFinder, OneBar>();
        s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Knife));
    });

    private static Task<T> With<T>(TestApp app, Func<StoutService, Task<T>> action) => app.RunAsync(sp => action(sp.GetRequiredService<StoutService>()));

    [Fact]
    public void The_same_week_always_gives_the_same_bar_and_trusted_bars_come_first()
    {
        var now = DateTimeOffset.UtcNow;
        StoutBar Bar(string id, int reports) { var b = StoutBar.Create(id, id, 0, 0, now); for (var i = 1; i < reports; i++) b.Confirm(now); return b; }
        var bars = new[] { Bar("a", 1), Bar("b", 3), Bar("c", 1), Bar("d", 2) };

        Assert.Equal(WeeklyChallenge.Pick(bars, "2026-50")!.BarId, WeeklyChallenge.Pick(bars.Reverse().ToArray(), "2026-50")!.BarId);
        Assert.All(Enumerable.Range(1, 30), w => Assert.Contains(WeeklyChallenge.Pick(bars, $"2026-{w}")!.BarId, new[] { "b", "d" }));
        Assert.Null(WeeklyChallenge.Pick([], "2026-50"));
    }

    [Fact]
    public async Task No_challenge_until_a_bar_is_known_then_one_bar_for_the_week_that_needs_you_to_be_there()
    {
        await using var app = await NewApp();
        var me = await app.AddUserAsync("Abbe");
        Assert.Null(await With(app, s => s.ChallengeAsync(me)));

        await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));   // makes it a stout bar (the week has no challenge yet)
        var view = (await With(app, s => s.ChallengeAsync(me)))!;
        Assert.Equal("osm:node/1", view.BarId);

        // now that it is the challenge bar, a split without a position, or from far away, does not count
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4)));
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4, Lat + 0.02, Lon)));
        var ok = await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4, Lat + 0.0003, Lon));
        Assert.Equal(100, ok.Score);

        Assert.Equal(100, (await With(app, s => s.ChallengeAsync(me)))!.MyBest);
    }

    [Fact]
    public async Task The_best_split_wins_a_skin_when_the_week_is_over_and_only_once()
    {
        await using var app = await NewApp();
        var (anna, bosse) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));
        var challenge = (await With(app, s => s.ChallengeAsync(anna)))!;

        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.5, Lat, Lon));    // 25 off
        await With(app, s => s.SubmitAsync(bosse, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.41, Lat, Lon));  // almost the middle

        Assert.False(await With(app, s => s.AwardAsync()));   // not over yet

        app.Clock.Advance(challenge.EndsAt - app.Clock.GetUtcNow() + TimeSpan.FromHours(1));
        Assert.True(await With(app, s => s.AwardAsync()));
        Assert.False(await With(app, s => s.AwardAsync()));   // never twice

        var prize = Assert.Single((await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(bosse))).Items);
        Assert.False(prize.IsOpen);
        Assert.Empty((await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(anna))).Items);
        Assert.Contains(await app.InboxAsync(bosse), n => n.Title.Contains("Guinness-utmaning"));

        var next = (await With(app, s => s.ChallengeAsync(anna)));
        Assert.Equal("Bosse", next!.LastWinner!.Who.DisplayName);
    }

    [Fact]
    public async Task A_week_nobody_took_part_in_is_settled_without_a_prize()
    {
        await using var app = await NewApp();
        var me = await app.AddUserAsync("Abbe");
        await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));
        var challenge = (await With(app, s => s.ChallengeAsync(me)))!;
        // the only split was made before the challenge existed, but at that same bar in that week, so it counts: remove that by moving past two weeks
        app.Clock.Advance(challenge.EndsAt - app.Clock.GetUtcNow() + TimeSpan.FromDays(7) + TimeSpan.FromHours(1));
        Assert.False(await With(app, s => s.AwardAsync()));   // the week before had no challenge at all
    }
}
