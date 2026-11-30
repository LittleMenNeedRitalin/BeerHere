using BeerHere.Domain.SharedKernel;

namespace BeerHere.Application.Bars;

public enum BarKind { Pub, Bar, Biergarten, Brewery, Restaurant, Cafe }

public sealed record BarInfo(
    string ExternalId,
    string Name,
    BarKind Kind,
    string? Address,
    GeoPosition Position,
    bool BeerFocused,
    string? OpeningHours,
    string? Website,
    /// <summary>A picture of the place from OpenStreetMap / Wikimedia Commons (hotlinked, with the source page to credit).</summary>
    string? ImageUrl = null,
    string? ImageSourceUrl = null);

public sealed record BarSearchOptions(bool BeerFocusedOnly = false, int Limit = 100);

public sealed record BarSearchResult(string? AreaLabel, GeoPosition? Center, IReadOnlyList<BarInfo> Bars);

/// <summary>Raised when the external map service cannot be reached or is overloaded.</summary>
public sealed class BarSearchUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
