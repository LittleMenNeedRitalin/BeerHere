using BeerHere.Application.Bars;
using BeerHere.Application.Stout;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class SplitDuelTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private const double BarLat = 59.3, BarLon = 18.0;

    /// <summary>A map that knows one bar, and only answers for positions within about 100 m of it.</summary>
    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(null);
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult(new BarSearchResult(null, null, []));
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BarInfo>>([]);
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default)
        {
            var bar = new BarInfo("osm:node/1", "The Dubliner", BarKind.Pub, null, new GeoPosition(BarLat, BarLon), true, null, null);
            IReadOnlyList<BarInfo> list = center.DistanceKmTo(bar.Position) * 1000 <= radiusMeters ? [bar] : [];
            return Task.FromResult(list);
        }
    }

    private static Task<T> With<T>(TestApp app, Func<StoutService, Task<T>> action) => app.RunAsync(sp => action(sp.GetRequiredService<StoutService>()));

    [Fact]
    public async Task The_friend_with_the_glass_closest_to_the_middle_wins_and_the_photos_stay_secret_until_both_are_in()
    {
        await using var app = await TestApp.CreateAsync(s => s.AddScoped<IBarFinder, OneBar>());
        var (a, b) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await app.BefriendAsync(a, b);

        var started = await With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", BarLat, BarLon));
        Assert.Equal(DuelStatus.Open, started.Status);
        Assert.NotNull(started.Code);

        Assert.Equal(started.Id, await With(app, s => s.JoinDuelAsync(b, started.Code!, BarLat + 0.0003, BarLon)));   // about 33 m away

        await With(app, s => s.SubmitDuelAsync(a, started.Id, Jpeg, 0.2, 0.6, 0.45));   // 12.5 % under the middle
        var mid = await With(app, s => s.GetDuelAsync(b, started.Id));
        Assert.Equal(DuelStatus.Active, mid.Status);
        Assert.True(mid.Other!.Done);
        Assert.Null(mid.Other.Score);            // not shown yet

        await With(app, s => s.SubmitDuelAsync(b, started.Id, Jpeg, 0.2, 0.6, 0.40));   // exactly the middle
        var done = await With(app, s => s.GetDuelAsync(a, started.Id));
        Assert.Equal(DuelStatus.Finished, done.Status);
        Assert.False(done.IWon);
        Assert.Equal("Bosse", done.Winner!.DisplayName);
        Assert.Equal(100, done.Other!.Score);

        var record = await With(app, s => s.RecordAsync(b));
        Assert.Equal((1, 0, 0), (record.Wins, record.Losses, record.Draws));
    }

    [Fact]
    public async Task You_must_stand_near_the_bar_to_start_or_join_and_be_friends_to_join()
    {
        await using var app = await TestApp.CreateAsync(s => s.AddScoped<IBarFinder, OneBar>());
        var (a, b, stranger) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"), await app.AddUserAsync("Okänd"));
        await app.BefriendAsync(a, b);

        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", BarLat + 0.01, BarLon)));   // about 1 km away

        var duel = await With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", BarLat, BarLon));
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.JoinDuelAsync(b, duel.Code!, BarLat + 0.01, BarLon)));   // too far
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.JoinDuelAsync(stranger, duel.Code!, BarLat, BarLon)));    // not a friend
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.JoinDuelAsync(a, duel.Code!, BarLat, BarLon)));           // your own code
        Assert.False((await With(app, s => s.GetInviteAsync(stranger, duel.Code!))).CanJoin);
        Assert.True((await With(app, s => s.GetInviteAsync(b, duel.Code!))).CanJoin);
    }

    [Fact]
    public async Task A_code_runs_out_and_a_new_code_replaces_the_old_one()
    {
        await using var app = await TestApp.CreateAsync(s => s.AddScoped<IBarFinder, OneBar>());
        var (a, b) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await app.BefriendAsync(a, b);

        var first = await With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", BarLat, BarLon));
        var second = await With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", BarLat, BarLon));
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.JoinDuelAsync(b, first.Code!, BarLat, BarLon)));   // replaced

        app.Clock.Advance(TimeSpan.FromMinutes(16));
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.JoinDuelAsync(b, second.Code!, BarLat, BarLon)));
    }
}

public class SplitMarksTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(null);
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult(new BarSearchResult(null, null, []));
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BarInfo>>([]);
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<BarInfo>>([new BarInfo("osm:node/1", "The Dubliner", BarKind.Pub, null, new GeoPosition(59.3, 18.0), true, null, null)]);
    }

    private static Task<T> With<T>(TestApp app, Func<StoutService, Task<T>> action) => app.RunAsync(sp => action(sp.GetRequiredService<StoutService>()));

    [Fact]
    public async Task Marks_are_kept_with_the_photo_and_a_G_that_is_too_small_or_a_beer_far_from_it_is_refused()
    {
        await using var app = await TestApp.CreateAsync();
        var me = await app.AddUserAsync("Abbe");

        var ok = await With(app, s => s.SubmitAsync(me, "osm:node/1", "Pubben", 0, 0, Jpeg, 0.2, 0.6, 0.4));
        var entry = await With(app, s => s.GetEntryAsync(me, ok.Id));
        Assert.Equal((0.2, 0.6, 0.4), (entry!.Marks!.Top, entry.Marks.Bottom, entry.Marks.Line));

        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Pubben", 0, 0, Jpeg, 0.40, 0.43, 0.41)));   // a G of 3 % of the photo
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Pubben", 0, 0, Jpeg, 0.2, 0.4, 0.95)));     // the beer is far below the G
    }

    [Fact]
    public async Task The_one_who_lost_can_dispute_and_then_nobody_gets_a_win_or_a_loss()
    {
        await using var app = await TestApp.CreateAsync(s => s.AddScoped<IBarFinder, OneBar>());
        var (a, b) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await app.BefriendAsync(a, b);

        var duel = await With(app, s => s.StartDuelAsync(a, "osm:node/1", "The Dubliner", 59.3, 18.0));
        await With(app, s => s.JoinDuelAsync(b, duel.Code!, 59.3, 18.0));
        await With(app, s => s.SubmitDuelAsync(a, duel.Id, Jpeg, 0.2, 0.6, 0.45));
        await With(app, s => s.SubmitDuelAsync(b, duel.Id, Jpeg, 0.2, 0.6, 0.40));   // Bosse wins

        await Assert.ThrowsAsync<DomainException>(() => app.RunAsync(sp => sp.GetRequiredService<StoutService>().DisputeDuelAsync(b, duel.Id)));   // the winner cannot dispute
        var shown = await With(app, s => s.GetDuelAsync(a, duel.Id));
        Assert.NotNull(shown.Other!.Marks);                                                                 // the lines can be checked
        await app.RunAsync(sp => sp.GetRequiredService<StoutService>().DisputeDuelAsync(a, duel.Id));

        Assert.Equal(DuelStatus.Disputed, (await With(app, s => s.GetDuelAsync(b, duel.Id))).Status);
        var record = await With(app, s => s.RecordAsync(b));
        Assert.Equal((0, 0, 0), (record.Wins, record.Losses, record.Draws));
    }
}
