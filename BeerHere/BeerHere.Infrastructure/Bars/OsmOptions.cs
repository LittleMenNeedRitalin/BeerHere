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

    /// <summary>
    /// Places added by hand because the automatic search does not find them (for example a café that also sells beer).
    /// They are shown on the map next to the places from OpenStreetMap.
    /// </summary>
    public List<ExtraPlace> ExtraPlaces { get; set; } =
    [
        new()
        {
            Id = "osm:node/580137586",
            Name = "Lykke",
            Kind = "Cafe",
            Address = "Nytorget, Södermalm",
            Latitude = 59.3134193,
            Longitude = 18.0820560,
            OpeningHours = "Mo,Tu 09:00-18:00; We,Th 09:00-22:00; Fr,Sa 09:00-24:00; Su 09:00-18:00",
            Website = "https://www.lykkenytorget.se/",
            BeerFocused = true,
        },
        new()
        {
            // OpenStreetMap has it as a restaurant, so the search does not find it as a bar
            Id = "osm:node/1814837305",
            Name = "Riggan",
            Kind = "Bar",
            Address = "Kungsgatan 16, Stockholm",
            Latitude = 59.3361298,
            Longitude = 18.0682310,
            OpeningHours = "We,Th 16:00-02:00; Fr 16:00-03:00; Sa 19:00-03:00",
            Website = "https://riggansthlm.se",
            BeerFocused = true,
        },
    ];

    public sealed class ExtraPlace
    {
        /// <summary>Stable id, e.g. the place's OpenStreetMap id ("osm:node/123"). Stamps and pings refer to it.</summary>
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "Bar";
        public string? Address { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string? OpeningHours { get; set; }
        public string? Website { get; set; }
        public bool BeerFocused { get; set; } = true;
    }

    public sealed class SeedArea
    {
        public double South { get; set; }
        public double West { get; set; }
        public double North { get; set; }
        public double East { get; set; }
    }
}
