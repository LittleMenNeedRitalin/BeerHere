using BeerHere.Application.Bars;
using BeerHere.Application.Items;
using BeerHere.Application.Stamps;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class StreakFlowTests : IAsyncLifetime
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly GeoPosition Bar = new(59.3170, 18.0710);

    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(null);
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

    private Task CheckIn() => _app.RunAsync(sp => sp.GetRequiredService<StampService>().CheckInHereAsync(_anna, "osm:node/1", Bar, Jpeg));
    private Task<int> Coins() => _app.RunAsync(async sp => (await sp.GetRequiredService<InventoryService>().GetAsync(_anna)).Coins);
    private Task<int> Weeks() => _app.RunAsync(async sp => (await sp.GetRequiredService<StampService>().GetProfileAsync(_anna, _anna)).Streak!.Current);
    private async Task<int> StreakNotes() => (await _app.InboxAsync(_anna)).Count(n => n.Title.Contains("veckor i rad"));
    private async Task<int> Reminders() => (await _app.InboxAsync(_anna)).Count(n => n.Title.StartsWith("Din streak på"));
    private Task Remind() => _app.RunAsync(sp => sp.GetRequiredService<StampService>().SendStreakRemindersAsync(_app.Clock.GetUtcNow()));

    [Fact]
    public async Task A_second_week_in_a_row_starts_a_streak_with_a_bonus_and_more_check_ins_that_week_add_nothing()
    {
        await CheckIn();
        Assert.Equal(1, await Weeks());
        Assert.Equal(0, await StreakNotes());   // one week is no streak yet
        var coins = await Coins();

        _app.Clock.Advance(TimeSpan.FromDays(7));
        await CheckIn();
        Assert.Equal(2, await Weeks());
        Assert.Equal(coins + 20, await Coins());
        Assert.Equal(1, await StreakNotes());

        _app.Clock.Advance(TimeSpan.FromDays(1));   // the same week, another night
        await CheckIn();
        Assert.Equal(2, await Weeks());
        Assert.Equal(coins + 20, await Coins());
        Assert.Equal(1, await StreakNotes());
    }

    [Fact]
    public async Task A_missed_week_starts_over_without_a_bonus()
    {
        await CheckIn();
        _app.Clock.Advance(TimeSpan.FromDays(14));
        var coins = await Coins();
        await CheckIn();
        Assert.Equal(1, await Weeks());
        Assert.Equal(coins, await Coins());
    }

    [Fact]
    public async Task A_streak_at_risk_gets_one_reminder_on_friday_afternoon_and_none_when_already_out()
    {
        await CheckIn();
        _app.Clock.Advance(TimeSpan.FromDays(7));
        await CheckIn();   // two weeks: the streak is alive

        _app.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromHours(3) + TimeSpan.FromMinutes(5));   // next Friday, 16:05 in Sweden
        await Remind();
        await Remind();
        Assert.Equal(1, await Reminders());   // once, not once a minute

        await CheckIn();   // out this week after all: no reminder on Sunday
        _app.Clock.Advance(TimeSpan.FromDays(2) - TimeSpan.FromHours(1));   // Sunday 15:05 in Sweden
        await Remind();
        Assert.Equal(0, (await _app.InboxAsync(_anna)).Count(n => n.Title.StartsWith("Sista chansen")));
    }

    [Fact]
    public async Task Reminders_are_only_sent_at_the_right_time()
    {
        await CheckIn();
        _app.Clock.Advance(TimeSpan.FromDays(7));
        await CheckIn();
        _app.Clock.Advance(TimeSpan.FromDays(7));   // next Friday 13:00 in Sweden: too early
        await Remind();
        Assert.Equal(0, await Reminders());
    }
}
