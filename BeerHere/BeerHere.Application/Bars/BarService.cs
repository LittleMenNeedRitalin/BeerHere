using BeerHere.Domain.SharedKernel;

namespace BeerHere.Application.Bars;

public sealed class BarService(IBarFinder finder)
{
    public const int MinRadiusMeters = 100;
    public const int MaxRadiusMeters = 5000;
    public const int MaxResults = 200;

    /// <summary>Largest map rectangle we will query, in degrees. Bigger areas return too many places to be useful.</summary>
    public const double MaxSpanDegrees = 0.25;
    private const double SnapGrid = 0.01;

    public async Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default)
    {
        area = area?.Trim() ?? "";
        if (area.Length is < 2 or > 100)
            throw new DomainException("Ange ett område på 2–100 tecken, t.ex. Södermalm.");
        return await finder.FindAreaAsync(area, ct);
    }

    public async Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, bool beerFocusedOnly, CancellationToken ct = default)
    {
        if (bounds.LatSpan > MaxSpanDegrees || bounds.LonSpan > MaxSpanDegrees)
            throw new DomainException("Zooma in för att se barer.");

        var snapped = bounds.SnapOutward(SnapGrid);
        var bars = await finder.SearchInBoundsAsync(snapped, new BarSearchOptions(beerFocusedOnly, 400), ct);

        // Return only what is actually inside the requested rectangle (snapping fetched a slightly larger one).
        return Order(bars.Where(b => b.Position.Latitude >= bounds.South && b.Position.Latitude <= bounds.North
                                  && b.Position.Longitude >= bounds.West && b.Position.Longitude <= bounds.East),
                     beerFocusedOnly);
    }

    public async Task<BarSearchResult> SearchByAreaAsync(string area, bool beerFocusedOnly, CancellationToken ct = default)
    {
        area = area?.Trim() ?? "";
        if (area.Length is < 2 or > 100)
            throw new DomainException("Ange ett område på 2–100 tecken, t.ex. Södermalm.");

        var result = await finder.SearchByAreaAsync(area, new BarSearchOptions(beerFocusedOnly, MaxResults), ct);
        return result with { Bars = Order(result.Bars, beerFocusedOnly) };
    }

    public async Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(
        GeoPosition center, int radiusMeters, bool beerFocusedOnly, CancellationToken ct = default)
    {
        radiusMeters = Math.Clamp(radiusMeters, MinRadiusMeters, MaxRadiusMeters);
        var bars = await finder.SearchNearbyAsync(center, radiusMeters, new BarSearchOptions(beerFocusedOnly, MaxResults), ct);
        return bars.OrderBy(b => b.Position.DistanceKmTo(center)).ToList();
    }

    private static IReadOnlyList<BarInfo> Order(IEnumerable<BarInfo> bars, bool beerFocusedOnly) =>
        bars.Where(b => !beerFocusedOnly || b.BeerFocused)
            .DistinctBy(b => b.ExternalId)
            .OrderByDescending(b => b.BeerFocused)
            .ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
