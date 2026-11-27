using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>Downloads the configured start areas in the background, so the first map view is already cached.</summary>
internal sealed class BarSeedService(BarTileCache cache, IOptions<OsmOptions> options, ILogger<BarSeedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var seed in options.Value.SeedAreas)
        {
            GeoBounds bounds;
            try { bounds = new GeoBounds(seed.South, seed.West, seed.North, seed.East); }
            catch (DomainException ex) { logger.LogWarning("Ignoring invalid seed area: {Message}", ex.Message); continue; }

            foreach (var tile in BarTileCache.TilesFor(bounds))
            {
                if (stoppingToken.IsCancellationRequested) return;
                try { await cache.EnsureAsync(tile, stoppingToken); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { logger.LogWarning(ex, "Seeding tile {Tile} failed; will be fetched on demand", tile.Key); }
            }
        }
    }
}
