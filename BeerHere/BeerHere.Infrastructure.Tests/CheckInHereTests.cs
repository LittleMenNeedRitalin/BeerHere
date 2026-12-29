using BeerHere.Application.Bars;
using BeerHere.Application.Stamps;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class CheckInHereTests : IAsyncLifetime
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly GeoPosition Bar = new(59.3170, 18.0710);
    private static readonly GeoPosition Next = new(59.3171, 18.0712);   // about 15 m away
    private static readonly GeoPosition Far = new(59.3300, 18.0710);    // about 1.4 km away

    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(new AreaMatch(area, Bar));
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult(new BarSearchResult(null, null, []));
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BarInfo>>([]);
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default)
        {
            var bar = new BarInfo("osm:node/1", "Baren", BarKind.Pub, null, Bar, true, null, null);
            IReadOnlyList<BarInfo> list = center.DistanceKmTo(bar.Position) * 1000 <= radiusMeters ? [bar] : [];
            return Task.FromResult(list);
        }
    }

    private TestApp _app = null!;
    private UserId _anna;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync(s => s.AddScoped<IBarFinder, OneBar>());
        _anna = await _app.AddUserAsync("Anna");
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Run<T>(Func<StampService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<StampService>()));

    [Fact]
    public async Task A_bar_can_be_picked_from_a_search_when_there_is_no_position()
    {
        var found = await Run(s => s.FindBarsByNameAsync("Baren"));
        Assert.Equal("Baren", found.Bars.Single().Name);

        var visit = await Run(s => s.CheckInPickedAsync(_anna, "osm:node/1", found.Center!, Jpeg));
        Assert.NotEqual(Guid.Empty, visit);
        var ex = await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInPickedAsync(_anna, "osm:node/1", found.Center!, Jpeg)));   // once a night
        Assert.Contains("redan", ex.Message);
    }

    [Fact]
    public async Task A_picked_bar_must_be_one_of_the_bars_around_the_searched_place()
    {
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInPickedAsync(_anna, "osm:node/1", Far, Jpeg)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInPickedAsync(_anna, "osm:node/999", Bar, Jpeg)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.FindBarsByNameAsync("a")));
    }

    [Fact]
    public async Task Only_the_bars_the_phone_is_at_are_offered()
    {
        Assert.Empty(await Run(s => s.NearbyBarsAsync(Far)));
        var near = await Run(s => s.NearbyBarsAsync(Next));
        Assert.Equal("Baren", near.Single().Name);
        Assert.InRange(near.Single().Meters, 1, 40);
    }

    [Fact]
    public async Task Checking_in_at_the_bar_gives_a_stamp_with_the_photo_and_it_counts_once_a_night()
    {
        var visit = await Run(s => s.CheckInHereAsync(_anna, "osm:node/1", Next, Jpeg));
        Assert.NotEqual(Guid.Empty, visit);

        var memories = await Run(s => s.GetMemoriesAsync(_anna));
        Assert.Equal("Baren", memories.Single().BarName);                                  // the picture is a memory

        await Run(async s => { await s.SetThumbnailAsync(_anna, new BeerHere.Domain.Pings.PingId(visit), Jpeg); return 0; });   // the preview finds the visit
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInHereAsync(_anna, "osm:node/1", Next, Jpeg)));
    }

    [Fact]
    public async Task Checking_in_from_somewhere_else_or_without_a_picture_gives_nothing()
    {
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInHereAsync(_anna, "osm:node/1", Far, Jpeg)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInHereAsync(_anna, "osm:node/other", Next, Jpeg)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CheckInHereAsync(_anna, "osm:node/1", Next, [])));
        Assert.Empty(await Run(s => s.GetMemoriesAsync(_anna)));
        _ = await Run(s => s.CheckInHereAsync(_anna, "osm:node/1", Bar, Jpeg));                // and nothing was used up by the failed tries
    }
}
