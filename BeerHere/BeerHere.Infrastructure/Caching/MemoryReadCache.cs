using System.Collections.Concurrent;
using BeerHere.Application.Common;
using Microsoft.Extensions.Caching.Memory;

namespace BeerHere.Infrastructure.Caching;

internal sealed class MemoryReadCache(IMemoryCache memory, TimeProvider clock) : IReadCache
{
    private sealed record Entry(object Value, DateTimeOffset Expires);

    // A group is dropped by moving to its next generation: the old entries are never asked for again and fall out of memory on their own.
    private readonly ConcurrentDictionary<string, int> _generation = new();

    private string Key(string group, string key) => $"rc:{group}:{_generation.GetValueOrDefault(group)}:{key}";

    public bool TryGet<T>(string group, string key, out T value)
    {
        if (memory.TryGetValue(Key(group, key), out Entry? entry) && entry is not null && entry.Expires > clock.GetUtcNow() && entry.Value is T found)
        {
            value = found;
            return true;
        }
        value = default!;
        return false;
    }

    public void Set<T>(string group, string key, T value, TimeSpan ttl) =>
        memory.Set(Key(group, key), new Entry(value!, clock.GetUtcNow() + ttl), ttl + TimeSpan.FromMinutes(1));

    public async Task<T> GetOrAddAsync<T>(string group, string key, TimeSpan ttl, Func<Task<T>> factory)
    {
        var full = Key(group, key);
        if (memory.TryGetValue(full, out Entry? entry) && entry is not null && entry.Expires > clock.GetUtcNow() && entry.Value is Lazy<Task<T>> existing)
        {
            try { return await existing.Value; }
            catch { memory.Remove(full); throw; }   // a failed run is not remembered
        }

        var lazy = new Lazy<Task<T>>(factory, LazyThreadSafetyMode.ExecutionAndPublication);
        memory.Set(full, new Entry(lazy, clock.GetUtcNow() + ttl), ttl + TimeSpan.FromMinutes(1));
        try { return await lazy.Value; }
        catch { memory.Remove(full); throw; }
    }

    public void Invalidate(string group) => _generation.AddOrUpdate(group, 1, (_, g) => g + 1);
}
