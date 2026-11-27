using BeerHere.Domain.SharedKernel;

namespace BeerHere.Application.Bars;

public sealed record AreaMatch(string Label, GeoPosition Center);

/// <summary>Port for finding bars and beer-focused restaurants. Implemented against OpenStreetMap in Infrastructure.</summary>
public interface IBarFinder
{
    /// <summary>Resolves a name such as "Södermalm" to a position, or null if unknown.</summary>
    Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default);

    /// <summary>Finds places in a named area. Returns an empty result if the area is unknown.</summary>
    Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default);

    Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default);

    /// <summary>Finds places inside a map rectangle, e.g. the part of the map the user is looking at.</summary>
    Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default);
}
