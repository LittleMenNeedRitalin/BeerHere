using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>Downloads the configured start areas in the background, so the first map view is already cached.</summary>
internal sealed class BarSeedService(BarTileCache cache, BeerHere.Application.Stout.IMenuScanQueue menus, IOptions<OsmOptions> options, ILogger<BarSeedService> logger)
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
                try
                {
                    await cache.EnsureAsync(tile, stoppingToken);
                    // the bars in a start area get their menus looked at too, slowly and in the background
                    var bars = await cache.GetAsync(tile.Bounds, stoppingToken);
                    menus.Enqueue(bars.Where(b => !string.IsNullOrWhiteSpace(b.Website)).Select(b => new BeerHere.Application.Stout.MenuTarget(b.ExternalId, b.Name, b.Website!)));
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { logger.LogWarning(ex, "Seeding tile {Tile} failed; will be fetched on demand", tile.Key); }
            }
        }
    }
}
