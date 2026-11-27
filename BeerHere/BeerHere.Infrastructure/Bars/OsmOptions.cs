namespace BeerHere.Infrastructure.Bars;

public sealed class OsmOptions
{
    public const string SectionName = "Osm";

    public string NominatimUrl { get; set; } = "https://nominatim.openstreetmap.org/search";

    /// <summary>The public Overpass servers are often busy or down. Requests are sent to them staggered; the first answer wins.</summary>
    public List<string> OverpassUrls { get; set; } =
    [
        "https://overpass.openstreetmap.fr/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://overpass-api.de/api/interpreter",
    ];

    /// <summary>Delay before the next server is also asked (it is asked at once if the previous one failed).</summary>
    public TimeSpan HedgeDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Give up on a single server after this long.</summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary>Restricts area lookups, e.g. "se". Empty = worldwide.</summary>
    public string CountryCodes { get; set; } = "se";

    /// <summary>OSM usage policies require an identifying User-Agent. Put a contact address in configuration for production.</summary>
    public string UserAgent { get; set; } = "BeerHere/1.0";

    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromHours(6);

    /// <summary>How long a downloaded map tile is used before it is refreshed.</summary>
    public TimeSpan TileMaxAge { get; set; } = TimeSpan.FromDays(14);

    /// <summary>Areas downloaded in the background at start-up. Default: central Stockholm.</summary>
    public List<SeedArea> SeedAreas { get; set; } = [new() { South = 59.28, West = 17.98, North = 59.36, East = 18.14 }];

    public sealed class SeedArea
    {
        public double South { get; set; }
        public double West { get; set; }
        public double North { get; set; }
        public double East { get; set; }
    }
}
