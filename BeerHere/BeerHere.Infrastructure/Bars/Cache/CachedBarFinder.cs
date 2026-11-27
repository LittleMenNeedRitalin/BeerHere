using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>
/// Serves map-view searches from the tile cache, and passes everything else to OpenStreetMap.
/// </summary>
internal sealed class CachedBarFinder(OsmBarFinder remote, BarTileCache tiles) : IBarFinder
{
    public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) =>
        FilterAsync(tiles.GetAsync(bounds, ct), options);

    public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) =>
        remote.FindAreaAsync(area, ct);

    public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) =>
        remote.SearchByAreaAsync(area, options, ct);

    public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default) =>
        remote.SearchNearbyAsync(center, radiusMeters, options, ct);

    private static async Task<IReadOnlyList<BarInfo>> FilterAsync(Task<IReadOnlyList<BarInfo>> source, BarSearchOptions options)
    {
        var bars = await source;
        return options.BeerFocusedOnly ? bars.Where(b => b.BeerFocused).ToList() : bars;
    }
}
