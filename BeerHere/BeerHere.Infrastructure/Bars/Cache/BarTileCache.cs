using System.Collections.Concurrent;
using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>
/// Keeps places in the database, one map tile at a time. A tile is downloaded from OpenStreetMap once
/// and then served from the database (milliseconds) until it gets old.
/// Singleton: downloads of the same tile are shared between all users.
/// </summary>
public sealed class BarTileCache(
    IServiceScopeFactory scopes,
    Microsoft.Extensions.Caching.Memory.IMemoryCache memory,
    TimeProvider clock,
    IOptions<OsmOptions> options,
    ILogger<BarTileCache> logger)
{
    public const double TileLatDegrees = 0.03;
    public const double TileLonDegrees = 0.06;
    public const int MaxTilesPerRequest = 12;

    private readonly OsmOptions _o = options.Value;
    /// <summary>How long a tile read from the database is kept in memory. A tile that is downloaded again is dropped from memory at once.</summary>
    public static readonly TimeSpan MemoryTtl = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Task> _inFlight = new();
    private readonly SemaphoreSlim _downloadSlots = new(2, 2); // be gentle with the public servers

    public readonly record struct Tile(int LatIndex, int LonIndex)
    {
        public string Key => $"{LatIndex}:{LonIndex}";

        public GeoBounds Bounds => new(
            Math.Max(-90, LatIndex * TileLatDegrees), Math.Max(-180, LonIndex * TileLonDegrees),
            Math.Min(90, (LatIndex + 1) * TileLatDegrees), Math.Min(180, (LonIndex + 1) * TileLonDegrees));
    }

    public static IReadOnlyList<Tile> TilesFor(GeoBounds b)
    {
        var lat0 = (int)Math.Floor(b.South / TileLatDegrees);
        var lat1 = (int)Math.Floor(b.North / TileLatDegrees);
        var lon0 = (int)Math.Floor(b.West / TileLonDegrees);
        var lon1 = (int)Math.Floor(b.East / TileLonDegrees);

        var count = (long)(lat1 - lat0 + 1) * (lon1 - lon0 + 1);
        if (count > MaxTilesPerRequest) throw new DomainException("Zooma in lite så ser du barerna.");

        var tiles = new List<Tile>();
        for (var la = lat0; la <= lat1; la++)
            for (var lo = lon0; lo <= lon1; lo++)
                tiles.Add(new Tile(la, lo));
        return tiles;
    }

    /// <summary>Returns the places in the area, downloading any tiles that are missing.</summary>
    public async Task<IReadOnlyList<BarInfo>> GetAsync(GeoBounds bounds, CancellationToken ct)
    {
        var tiles = TilesFor(bounds);
        var tasks = tiles.Select(t => EnsureAsync(t, ct, serveStale: true)).ToList();

        try { await Task.WhenAll(tasks); }
        catch when (!ct.IsCancellationRequested)
        {
            // Some tile failed. Serve whatever we have; only fail if there is nothing at all.
            var anyOk = tasks.Any(t => t.IsCompletedSuccessfully);
            var anyData = await HasAnyDataAsync(tiles, ct);
            if (!anyOk && !anyData)
                throw tasks.Select(t => t.Exception?.GetBaseException()).OfType<BarSearchUnavailableException>().FirstOrDefault()
                      ?? new BarSearchUnavailableException("Kartservern svarar inte just nu. Testa igen om en stund.");
        }

        return await ReadAsync(bounds, ct);
    }

    /// <summary>
    /// Makes sure the tile is downloaded and fresh. With <paramref name="serveStale"/> (what people's searches use) nobody waits for a refresh:
    /// a tile that exists but is old is shown as it is and renewed in the background. Only a tile that has never been downloaded is waited for.
    /// </summary>
    public async Task EnsureAsync(Tile tile, CancellationToken ct, bool serveStale = false)
    {
        if (serveStale)
        {
            if (memory.TryGetValue(CheckedKey(tile), out _)) return;   // looked at a moment ago
            if (await TileStateAsync(tile, ct) is { } stale)
            {
                if (stale)
                {
                    var refresh = _inFlight.GetOrAdd(tile.Key, _ => RunDownloadAsync(tile));
                    _ = refresh.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);   // a failed refresh is only logged
                }
                memory.Set(CheckedKey(tile), true, TimeSpan.FromMinutes(5));
                return;
            }
        }
        await _inFlight.GetOrAdd(tile.Key, _ => RunDownloadAsync(tile)).WaitAsync(ct);
    }

    /// <summary>Null if the tile has never been downloaded, otherwise whether it is old enough to be renewed.</summary>
    private async Task<bool?> TileStateAsync(Tile tile, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.CachedBarTiles.AsNoTracking().FirstOrDefaultAsync(t => t.TileKey == tile.Key, ct);
        return row is null ? null : IsOld(row.FetchedAt);
    }

    /// <summary>Old enough to renew: past its age limit, or downloaded before the search started finding more places.</summary>
    private bool IsOld(DateTimeOffset fetchedAt) => clock.GetUtcNow() - fetchedAt >= _o.TileMaxAge || fetchedAt < OsmBarFinder.QueryChangedAt;

    private static string CheckedKey(Tile tile) => "bartile-checked:" + tile.Key;

    private async Task RunDownloadAsync(Tile tile)
    {
        await Task.Yield(); // let GetOrAdd store this task before it can finish and remove itself
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var existing = await db.CachedBarTiles.AsNoTracking().FirstOrDefaultAsync(t => t.TileKey == tile.Key);
            var now = clock.GetUtcNow();
            if (existing is not null && !IsOld(existing.FetchedAt)) return;

            try
            {
                await _downloadSlots.WaitAsync();
                IReadOnlyList<BarInfo> bars;
                try
                {
                    var remote = scope.ServiceProvider.GetRequiredService<OsmBarFinder>();
                    bars = await remote.DownloadBoundsAsync(tile.Bounds, 2000, CancellationToken.None);
                }
                finally { _downloadSlots.Release(); }

                await StoreAsync(db, tile, bars, now);
                memory.Remove(MemoryKey(tile));   // the next read sees the new data
                logger.LogInformation("Cached {Count} places for tile {Tile}", bars.Count, tile.Key);
            }
            catch (BarSearchUnavailableException) when (existing is not null)
            {
                logger.LogWarning("Could not refresh tile {Tile}; serving stale data", tile.Key);
                memory.Remove(CheckedKey(tile));   // try again at the next search
            }
        }
        finally
        {
            _inFlight.TryRemove(tile.Key, out _);
        }
    }

    private static async Task StoreAsync(AppDbContext db, Tile tile, IReadOnlyList<BarInfo> bars, DateTimeOffset now)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.CachedBars.Where(b => b.TileKey == tile.Key).ExecuteDeleteAsync();

        // A place that straddles two tiles (way centre) appears once: keep it under the tile that contains its position.
        var inTile = bars
            .Where(b => TileOf(b.Position) == tile)
            .DistinctBy(b => b.ExternalId)
            .Select(b => new CachedBar
            {
                ExternalId = b.ExternalId, TileKey = tile.Key, Name = b.Name, Kind = b.Kind, Address = b.Address,
                Latitude = b.Position.Latitude, Longitude = b.Position.Longitude, BeerFocused = b.BeerFocused,
                OpeningHours = b.OpeningHours, Website = b.Website, ImageUrl = b.ImageUrl, ImageSourceUrl = b.ImageSourceUrl, ServesStout = b.ServesStout,
            }).ToList();

        // Drop rows with the same id stored under a neighbouring tile earlier.
        var ids = inTile.Select(b => b.ExternalId).ToList();
        await db.CachedBars.Where(b => ids.Contains(b.ExternalId)).ExecuteDeleteAsync();
        db.CachedBars.AddRange(inTile);

        var row = await db.CachedBarTiles.FirstOrDefaultAsync(t => t.TileKey == tile.Key);
        if (row is null) db.CachedBarTiles.Add(row = new CachedBarTile { TileKey = tile.Key });
        row.FetchedAt = now;
        row.BarCount = inTile.Count;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static Tile TileOf(GeoPosition p) =>
        new((int)Math.Floor(p.Latitude / TileLatDegrees), (int)Math.Floor(p.Longitude / TileLonDegrees));

    private async Task<bool> HasAnyDataAsync(IReadOnlyList<Tile> tiles, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var keys = tiles.Select(t => t.Key).ToList();
        return await db.CachedBarTiles.AnyAsync(t => keys.Contains(t.TileKey), ct);
    }

    private static string MemoryKey(Tile tile) => "bartile:" + tile.Key;

    /// <summary>The places in an area. Each tile is read from the database once and then kept in memory for a while, so moving the map costs no queries.</summary>
    private async Task<IReadOnlyList<BarInfo>> ReadAsync(GeoBounds b, CancellationToken ct)
    {
        var result = new List<BarInfo>();
        foreach (var tile in TilesFor(b))
        {
            var bars = await memory.GetOrCreateAsync(MemoryKey(tile), async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = MemoryTtl;
                return await ReadTileAsync(tile, ct);
            }) ?? [];
            result.AddRange(bars.Where(x => x.Position.Latitude >= b.South && x.Position.Latitude <= b.North
                                            && x.Position.Longitude >= b.West && x.Position.Longitude <= b.East));
        }
        return result;
    }

    private async Task<IReadOnlyList<BarInfo>> ReadTileAsync(Tile tile, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.CachedBars.AsNoTracking().Where(x => x.TileKey == tile.Key).ToListAsync(ct);

        return rows.Select(x => new BarInfo(
            x.ExternalId, x.Name, x.Kind, x.Address, new GeoPosition(x.Latitude, x.Longitude),
            x.BeerFocused, x.OpeningHours, x.Website, x.ImageUrl, x.ImageSourceUrl, x.ServesStout)).ToList();
    }
}
