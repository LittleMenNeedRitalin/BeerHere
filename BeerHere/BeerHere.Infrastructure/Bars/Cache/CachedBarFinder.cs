using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>
/// Serves map-view searches from the tile cache, and passes everything else to OpenStreetMap.
/// Hand-added places (<see cref="OsmOptions.ExtraPlaces"/>) are shown together with the found ones.
/// </summary>
internal sealed class CachedBarFinder(OsmBarFinder remote, BarTileCache tiles, IOptions<OsmOptions> options) : IBarFinder
{
    public async Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        var found = await tiles.GetAsync(bounds, ct);
        var extras = Extras().Where(b => b.Position.Latitude >= bounds.South && b.Position.Latitude <= bounds.North
                                         && b.Position.Longitude >= bounds.West && b.Position.Longitude <= bounds.East);
        return Merge(found, extras, searchOptions);
    }

    public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) =>
        remote.FindAreaAsync(area, ct);

    public async Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        var result = await remote.SearchByAreaAsync(area, searchOptions, ct);
        if (result.Center is null) return result;
        var extras = Extras().Where(b => b.Position.DistanceKmTo(result.Center) <= 1.5);
        return result with { Bars = Merge(result.Bars, extras, searchOptions) };
    }

    public async Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        // the tiles around the point already hold every place, so only a point the cache cannot answer goes to OpenStreetMap
        IReadOnlyList<BarInfo> found;
        try
        {
            var dLat = radiusMeters / 111_320.0;
            var dLon = radiusMeters / (111_320.0 * Math.Max(0.05, Math.Cos(center.Latitude * Math.PI / 180)));
            var area = new GeoBounds(Math.Max(-90, center.Latitude - dLat), Math.Max(-180, center.Longitude - dLon),
                Math.Min(90, center.Latitude + dLat), Math.Min(180, center.Longitude + dLon));
            found = (await tiles.GetAsync(area, ct)).Where(b => b.Position.DistanceKmTo(center) * 1000 <= radiusMeters)
                .OrderBy(b => b.Position.DistanceKmTo(center)).Take(searchOptions.Limit).ToList();
        }
        catch (Exception ex) when (ex is BarSearchUnavailableException or DomainException)
        {
            found = await remote.SearchNearbyAsync(center, radiusMeters, searchOptions, ct);
        }
        var extras = Extras().Where(b => b.Position.DistanceKmTo(center) <= radiusMeters / 1000.0);
        return Merge(found, extras, searchOptions);
    }

    private IEnumerable<BarInfo> Extras() =>
        options.Value.ExtraPlaces
            .Where(p => !string.IsNullOrWhiteSpace(p.Id) && !string.IsNullOrWhiteSpace(p.Name))
            .DistinctBy(p => p.Id)
            .Select(p => new BarInfo(p.Id, p.Name, Enum.TryParse<BarKind>(p.Kind, true, out var kind) ? kind : BarKind.Bar,
                p.Address, new GeoPosition(p.Latitude, p.Longitude), p.BeerFocused, p.OpeningHours, p.Website));

    private static IReadOnlyList<BarInfo> Merge(IEnumerable<BarInfo> found, IEnumerable<BarInfo> extras, BarSearchOptions searchOptions)
    {
        // A place found automatically wins over the hand-added one with the same id.
        var all = found.Concat(extras).DistinctBy(b => b.ExternalId);
        return (searchOptions.BeerFocusedOnly ? all.Where(b => b.BeerFocused) : all).ToList();
    }
}
