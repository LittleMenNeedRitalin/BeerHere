using BeerHere.Application.Bars;

namespace BeerHere.Infrastructure.Bars.Cache;

/// <summary>Read model: a place copied from OpenStreetMap so map views do not depend on slow public servers.</summary>
public sealed class CachedBar
{
    public string ExternalId { get; set; } = "";
    public string TileKey { get; set; } = "";
    public string Name { get; set; } = "";
    public BarKind Kind { get; set; }
    public string? Address { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool BeerFocused { get; set; }
    public string? OpeningHours { get; set; }
    public string? Website { get; set; }
    public string? ImageUrl { get; set; }
    public string? ImageSourceUrl { get; set; }
    public bool ServesStout { get; set; }
}

/// <summary>Marks a map tile as downloaded, and when.</summary>
public sealed class CachedBarTile
{
    public string TileKey { get; set; } = "";
    public DateTimeOffset FetchedAt { get; set; }
    public int BarCount { get; set; }
}
