using BeerHere.Application.Common;
using BeerHere.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class ReadCacheTests
{
    private static (IReadCache Cache, ManualTimeProvider Clock) Make()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
        return (new MemoryReadCache(new MemoryCache(new MemoryCacheOptions()), clock), clock);
    }

    [Fact]
    public async Task A_value_is_made_once_and_remembered_until_it_runs_out()
    {
        var (cache, clock) = Make();
        var calls = 0;
        Task<int> Next() { calls++; return Task.FromResult(calls); }

        Assert.Equal(1, await cache.GetOrAddAsync("g", "k", TimeSpan.FromMinutes(1), Next));
        Assert.Equal(1, await cache.GetOrAddAsync("g", "k", TimeSpan.FromMinutes(1), Next));
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(2, await cache.GetOrAddAsync("g", "k", TimeSpan.FromMinutes(1), Next));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_whole_group_can_be_forgotten_without_touching_the_others()
    {
        var (cache, _) = Make();
        cache.Set("a", "1", "one", TimeSpan.FromMinutes(5));
        cache.Set("a", "2", "two", TimeSpan.FromMinutes(5));
        cache.Set("b", "1", "other", TimeSpan.FromMinutes(5));

        cache.Invalidate("a");

        Assert.False(cache.TryGet("a", "1", out string? _));
        Assert.False(cache.TryGet("a", "2", out string? _));
        Assert.True(cache.TryGet("b", "1", out string? kept));
        Assert.Equal("other", kept);
        Assert.Equal("fresh", await cache.GetOrAddAsync("a", "1", TimeSpan.FromMinutes(1), () => Task.FromResult("fresh")));
    }

    [Fact]
    public async Task Askers_at_the_same_moment_share_one_run_and_a_failure_is_not_remembered()
    {
        var (cache, _) = Make();
        var runs = 0;
        var gate = new TaskCompletionSource();
        async Task<int> Slow() { Interlocked.Increment(ref runs); await gate.Task; return 7; }

        var all = Enumerable.Range(0, 5).Select(_ => cache.GetOrAddAsync("g", "slow", TimeSpan.FromMinutes(1), Slow)).ToList();
        gate.SetResult();
        Assert.All(await Task.WhenAll(all), v => Assert.Equal(7, v));
        Assert.Equal(1, runs);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrAddAsync<int>("g", "bad", TimeSpan.FromMinutes(1), () => throw new InvalidOperationException()));
        Assert.Equal(3, await cache.GetOrAddAsync("g", "bad", TimeSpan.FromMinutes(1), () => Task.FromResult(3)));   // the next asker tries again
    }
}
