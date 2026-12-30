using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BeerHere.Application.Bars;
using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Bars;

/// <summary>
/// Finds bars via OpenStreetMap: Nominatim resolves an area name, Overpass lists the places in it.
/// Only the search text or coordinates are sent to these services.
/// </summary>
internal sealed partial class OsmBarFinder(HttpClient http, IMemoryCache cache, IOptions<OsmOptions> options) : IBarFinder
{
    private static readonly SemaphoreSlim NominatimGate = new(1, 1);
    private static DateTime _lastNominatimCall = DateTime.MinValue;

    // Same words are used in the Overpass query (POSIX ERE) and in the C# classifier below.
    private const string BeerNamePattern = "(^| |-)(öl|beer|brew|bryggeri|taproom|tap ?house)";

    [GeneratedRegex(BeerNamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BeerName();

    // Restaurants and cafés that are really bars are often tagged as restaurants in OpenStreetMap (like Riggan), so their names give them away.
    private const string BarNamePattern = "(^| |-)(bar|pub|krog|ölhall|taverna|lounge|cocktail|vinbar|sportsbar)($| |-)";

    [GeneratedRegex(BarNamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BarName();

    /// <summary>Bump this date when <see cref="BuildQuery"/> finds more places: tiles downloaded before it count as old and are renewed in the background.</summary>
    public static readonly DateTimeOffset QueryChangedAt = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);

    private readonly OsmOptions _o = options.Value;

    public async Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default)
    {
        var place = await GeocodeAsync(area, ct);
        return place is null ? null : new AreaMatch(place.Label, place.Center);
    }

    /// <summary>Downloads fresh data for an area, bypassing the in-memory cache. Used when filling the database tile cache.</summary>
    public async Task<IReadOnlyList<BarInfo>> DownloadBoundsAsync(GeoBounds bounds, int limit, CancellationToken ct = default)
    {
        var scope = $"({Inv2(bounds.South)},{Inv2(bounds.West)},{Inv2(bounds.North)},{Inv2(bounds.East)})";
        var bars = ParseBarsCore(await PostOverpassAsync(BuildQuery(scope, null, limit), ct), out var categories);
        return categories.Count == 0 ? bars : await AttachCommonsPicturesAsync(bars, categories, ct);
    }

    public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        var scope = $"({Inv2(bounds.South)},{Inv2(bounds.West)},{Inv2(bounds.North)},{Inv2(bounds.East)})";
        return QueryBarsAsync(BuildQuery(scope, null, searchOptions.Limit), searchOptions, ct);
    }

    public async Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        var place = await GeocodeAsync(area, ct);
        if (place is null) return new BarSearchResult(null, null, []);

        var scope = place.AreaId is { } id
            ? $"(area.a)"
            : $"(around:1500,{Inv(place.Center.Latitude)},{Inv(place.Center.Longitude)})";
        var query = BuildQuery(scope, place.AreaId, searchOptions.Limit);
        var bars = await QueryBarsAsync(query, searchOptions, ct);
        return new BarSearchResult(place.Label, place.Center, bars);
    }

    public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions searchOptions, CancellationToken ct = default)
    {
        var scope = $"(around:{radiusMeters.ToString(CultureInfo.InvariantCulture)},{Inv(center.Latitude)},{Inv(center.Longitude)})";
        return QueryBarsAsync(BuildQuery(scope, null, searchOptions.Limit), searchOptions, ct);
    }

    // ---- Overpass ----

    internal static string BuildQuery(string scope, long? areaId, int limit)
    {
        var sb = new StringBuilder("[out:json][timeout:25];");
        if (areaId is { } id) sb.Append(CultureInfo.InvariantCulture, $"area(id:{id})->.a;");
        sb.Append('(');
        sb.Append($"nwr[\"amenity\"~\"^(pub|bar|biergarten)$\"]{scope};");
        sb.Append($"nwr[\"amenity\"=\"nightclub\"]{scope};");
        sb.Append($"nwr[\"amenity\"~\"^(restaurant|cafe)$\"][\"bar\"=\"yes\"]{scope};");
        sb.Append($"nwr[\"amenity\"~\"^(restaurant|cafe)$\"][\"name\"~\"{BarNamePattern}\",i]{scope};");
        sb.Append($"nwr[\"craft\"=\"brewery\"]{scope};");
        sb.Append($"nwr[\"microbrewery\"=\"yes\"]{scope};");
        sb.Append($"nwr[\"amenity\"=\"restaurant\"][\"brewery\"]{scope};");
        sb.Append($"nwr[\"amenity\"=\"restaurant\"][\"name\"~\"{BeerNamePattern}\",i]{scope};");
        sb.Append($"nwr[\"amenity\"~\"^(restaurant|cafe|pub|bar|nightclub)$\"][\"drink:guinness\"~\"^(yes|draught)$\"]{scope};");
        sb.Append($"nwr[\"amenity\"~\"^(restaurant|cafe|pub|bar|nightclub)$\"][\"drink:stout\"=\"yes\"]{scope};");
        sb.Append(CultureInfo.InvariantCulture, $");out center tags {limit};");
        return sb.ToString();
    }

    private async Task<IReadOnlyList<BarInfo>> QueryBarsAsync(string query, BarSearchOptions searchOptions, CancellationToken ct)
    {
        var all = await cache.GetOrCreateAsync("overpass:" + query, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = _o.CacheDuration;
            var json = await PostOverpassAsync(query, ct);
            return ParseBars(json);
        }) ?? [];

        return all.Where(b => !searchOptions.BeerFocusedOnly || b.BeerFocused).ToList();
    }

    /// <summary>
    /// Asks the Overpass servers staggered: the first at once, the next after HedgeDelay (or immediately if the
    /// previous one failed). The first good answer wins and the rest are cancelled.
    /// </summary>
    private async Task<string> PostOverpassAsync(string query, CancellationToken ct)
    {
        using var winner = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var urls = _o.OverpassUrls;
        var pending = new List<Task<string>>();
        var next = 0;
        Exception? last = null;

        void StartNext() => pending.Add(AttemptAsync(urls[next++], query, winner.Token));

        if (urls.Count > 0) StartNext();
        while (pending.Count > 0 || next < urls.Count)
        {
            ct.ThrowIfCancellationRequested();

            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(winner.Token);
            Task? delay = next < urls.Count && pending.Count > 0 ? Task.Delay(_o.HedgeDelay, delayCts.Token) : null;
            var waiting = new List<Task>(pending);
            if (delay is not null) waiting.Add(delay);

            if (waiting.Count == 0) { StartNext(); continue; }

            var done = await Task.WhenAny(waiting);
            await delayCts.CancelAsync();

            if (done == delay) { StartNext(); continue; }

            var attempt = (Task<string>)done;
            pending.Remove(attempt);
            if (attempt.IsCompletedSuccessfully)
            {
                await winner.CancelAsync();
                return attempt.Result;
            }
            last = attempt.Exception?.GetBaseException();
            if (pending.Count == 0 && next < urls.Count) StartNext(); // everything so far failed: try the next server now
        }

        throw new BarSearchUnavailableException("Kartservern är överbelastad just nu. Testa igen om en stund.", last);
    }

    private async Task<string> AttemptAsync(string url, string query, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_o.AttemptTimeout);
        using var content = new FormUrlEncodedContent([new("data", query)]);
        using var response = await http.PostAsync(url, content, cts.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Overpass svarade {(int)response.StatusCode}.");

        var body = await response.Content.ReadAsStringAsync(cts.Token);
        // Overpass can answer 200 with an error page instead of JSON.
        if (!body.TrimStart().StartsWith('{')) throw new InvalidOperationException("Oväntat svar från kartservern.");
        return body;
    }

    internal static IReadOnlyList<BarInfo> ParseBars(string json) => ParseBarsCore(json, out _);

    /// <summary>Also returns, per place, the Commons category it points to when it has no picture of its own.</summary>
    internal static IReadOnlyList<BarInfo> ParseBarsCore(string json, out Dictionary<string, string> categories)
    {
        categories = [];
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("elements", out var elements)) return [];

        var bars = new List<BarInfo>();
        foreach (var el in elements.EnumerateArray())
        {
            if (!el.TryGetProperty("tags", out var tags)) continue;
            string? Tag(string key) => tags.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            var name = Tag("name")?.Trim();
            if (string.IsNullOrEmpty(name)) continue;

            if (!TryGetPosition(el, out var position)) continue;

            var amenity = Tag("amenity");
            var isBrewery = Tag("craft") == "brewery" || Tag("microbrewery") == "yes";
            var kind = amenity switch
            {
                "pub" => BarKind.Pub,
                "biergarten" => BarKind.Biergarten,
                "bar" => BarKind.Bar,
                "restaurant" or "cafe" when isBrewery => BarKind.Brewery,
                "restaurant" or "cafe" when Tag("bar") == "yes" || BarName().IsMatch(name) => BarKind.Bar,
                "restaurant" => BarKind.Restaurant,
                _ => isBrewery ? BarKind.Brewery : BarKind.Bar,
            };
            var servesStout = Tag("drink:guinness") is "yes" or "draught" || Tag("drink:stout") is "yes" || (Tag("brewery")?.Contains("Guinness", StringComparison.OrdinalIgnoreCase) ?? false);
            var beerFocused = servesStout || kind is BarKind.Pub or BarKind.Biergarten or BarKind.Brewery
                || isBrewery
                || Tag("brewery") is not null
                || (amenity == "restaurant" && BeerName().IsMatch(name));

            var commons = Tag("wikimedia_commons");
            var picture = PictureFrom(commons, Tag("image"));

            var type = el.GetProperty("type").GetString();
            var id = el.GetProperty("id").GetInt64();
            if (picture.ImageUrl is null && commons is { } category && category.StartsWith("Category:", StringComparison.OrdinalIgnoreCase) && category.Length <= 200)
                categories[$"osm:{type}/{id}"] = category;

            bars.Add(new BarInfo(
                ExternalId: $"osm:{type}/{id}",
                Name: Truncate(name, 100)!,
                Kind: kind,
                Address: Truncate(BuildAddress(Tag), 200),
                Position: position,
                BeerFocused: beerFocused,
                OpeningHours: Truncate(Tag("opening_hours"), 200),
                Website: SafeWebsite(Tag("website") ?? Tag("contact:website")),
                ImageUrl: picture.ImageUrl,
                ImageSourceUrl: picture.SourceUrl,
                ServesStout: servesStout));
        }
        return bars;
    }

    private static bool TryGetPosition(JsonElement el, out GeoPosition position)
    {
        position = null!;
        var source = el.TryGetProperty("center", out var c) ? c : el;
        if (source.TryGetProperty("lat", out var lat) && source.TryGetProperty("lon", out var lon)
            && lat.TryGetDouble(out var la) && lon.TryGetDouble(out var lo))
        {
            try { position = new GeoPosition(la, lo); return true; }
            catch (DomainException) { return false; }
        }
        return false;
    }

    private static string? BuildAddress(Func<string, string?> tag)
    {
        var street = tag("addr:street");
        var number = tag("addr:housenumber");
        var city = tag("addr:city");
        var line = string.Join(' ', new[] { street, number }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return string.Join(", ", new[] { line, city }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } a ? a : null;
    }

    // ---- Pictures ----

    /// <summary>
    /// A picture of the place, if OpenStreetMap has one. Two sources are used, both free to show with credit:
    /// a Wikimedia Commons file (wikimedia_commons=File:...), or an https image link in the image tag.
    /// Categories and other pages are ignored. Returns the image to show and the page to credit.
    /// </summary>
    internal static (string? ImageUrl, string? SourceUrl) PictureFrom(string? commons, string? image)
    {
        // A Commons file: "File:Some name.jpg" (the image tag sometimes holds one too)
        foreach (var candidate in new[] { commons, image })
        {
            var file = CommonsFile(candidate);
            if (file is not null)
            {
                var encoded = Uri.EscapeDataString(file.Replace(' ', '_'));
                return ($"https://commons.wikimedia.org/wiki/Special:FilePath/{encoded}?width=640",
                        $"https://commons.wikimedia.org/wiki/File:{encoded}");
            }
        }

        // A direct link to a picture file, over https only
        if (Uri.TryCreate(image, UriKind.Absolute, out var u) && u.Scheme == "https" && u.AbsoluteUri.Length <= 400)
        {
            var path = u.AbsolutePath.ToLowerInvariant();
            if (path.EndsWith(".jpg") || path.EndsWith(".jpeg") || path.EndsWith(".png") || path.EndsWith(".webp"))
                return (u.AbsoluteUri, u.AbsoluteUri);
        }
        return (null, null);
    }

    private static string? CommonsFile(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        const string page = "https://commons.wikimedia.org/wiki/File:";
        if (value.StartsWith(page, StringComparison.OrdinalIgnoreCase)) value = "File:" + Uri.UnescapeDataString(value[page.Length..]);
        if (!value.StartsWith("File:", StringComparison.OrdinalIgnoreCase)) return null;
        var name = value[5..].Trim();
        return name.Length is > 0 and <= 250 && !name.Contains('/') && !name.Contains('?') ? name : null;
    }

    // ---- Wikimedia Commons categories ----
    // Most places in OpenStreetMap point to a Commons *category* (wikimedia_commons=Category:...), not to one file.
    // For those, the first picture in the category is looked up once when the map data is downloaded, and then cached with the place.

    private const int MaxCommonsLookups = 60;

    private async Task<IReadOnlyList<BarInfo>> AttachCommonsPicturesAsync(IReadOnlyList<BarInfo> bars, Dictionary<string, string> categories, CancellationToken ct)
    {
        var found = new Dictionary<string, (string ImageUrl, string SourceUrl)?>();
        foreach (var category in categories.Values.Distinct().Take(MaxCommonsLookups))
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(8));
                var url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=categorymembers&gcmtype=file&gcmlimit=6"
                          + "&gcmtitle=" + Uri.EscapeDataString(category) + "&prop=imageinfo&iiprop=url|mime&iiurlwidth=640";
                found[category] = PictureFromCommonsApi(await http.GetStringAsync(url, cts.Token));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                found[category] = null;   // no picture this time; the place still works without one
            }
        }

        return bars.Select(b =>
            categories.TryGetValue(b.ExternalId, out var c) && found.GetValueOrDefault(c) is { } pic
                ? b with { ImageUrl = pic.ImageUrl, ImageSourceUrl = pic.SourceUrl }
                : b).ToList();
    }

    /// <summary>The first JPEG or PNG in a Commons category answer, as (picture to show, page to credit). Null if there is none.</summary>
    internal static (string ImageUrl, string SourceUrl)? PictureFromCommonsApi(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("query", out var query) || !query.TryGetProperty("pages", out var pages)) return null;

        foreach (var page in pages.EnumerateObject().OrderBy(p => p.Value.TryGetProperty("index", out var i) ? i.GetInt32() : int.MaxValue))
        {
            if (!page.Value.TryGetProperty("imageinfo", out var infos) || infos.GetArrayLength() == 0) continue;
            var info = infos[0];
            var mime = info.TryGetProperty("mime", out var m) ? m.GetString() : null;
            var thumb = info.TryGetProperty("thumburl", out var t) ? t.GetString() : null;
            var source = info.TryGetProperty("descriptionurl", out var d) ? d.GetString() : null;
            if (mime is not ("image/jpeg" or "image/png") || thumb is null || source is null) continue;
            if (!thumb.StartsWith("https://upload.wikimedia.org/", StringComparison.Ordinal)
                || !source.StartsWith("https://commons.wikimedia.org/", StringComparison.Ordinal)) continue;
            return (thumb, source);
        }
        return null;
    }

    // Only allow http(s) links; the value is shown as a link in the UI.
    private static string? SafeWebsite(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? Truncate(u.AbsoluteUri, 300) : null;

    private static string? Truncate(string? s, int max) =>
        s is null ? null : s.Length <= max ? s : s[..max];

    // ---- Nominatim ----

    private sealed record Place(string Label, GeoPosition Center, long? AreaId);

    private async Task<Place?> GeocodeAsync(string area, CancellationToken ct)
    {
        var key = "geocode:" + area.ToLowerInvariant();
        if (cache.TryGetValue(key, out Place? cached)) return cached;

        var url = $"{_o.NominatimUrl}?q={Uri.EscapeDataString(area)}&format=jsonv2&limit=1&addressdetails=0"
                  + (string.IsNullOrWhiteSpace(_o.CountryCodes) ? "" : $"&countrycodes={Uri.EscapeDataString(_o.CountryCodes)}");

        string body;
        await NominatimGate.WaitAsync(ct);
        try
        {
            // Nominatim's policy: at most one request per second.
            var wait = _lastNominatimCall.AddSeconds(1) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            try
            {
                body = await http.GetStringAsync(url, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                throw new BarSearchUnavailableException("Kunde inte slå upp området just nu. Testa igen om en stund.", ex);
            }
            finally
            {
                _lastNominatimCall = DateTime.UtcNow;
            }
        }
        finally
        {
            NominatimGate.Release();
        }

        var place = ParsePlace(body);
        if (place is not null) cache.Set(key, place, TimeSpan.FromHours(24));
        return place;
    }

    private static Place? ParsePlace(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return null;

        var first = doc.RootElement[0];
        var lat = double.Parse(first.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture);
        var lon = double.Parse(first.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture);
        var label = first.TryGetProperty("display_name", out var dn) ? dn.GetString() ?? "" : "";
        var osmId = first.GetProperty("osm_id").GetInt64();

        // Overpass area ids: relation = 3600000000 + id, way = 2400000000 + id. Nodes have no area.
        long? areaId = first.GetProperty("osm_type").GetString() switch
        {
            "relation" => 3_600_000_000 + osmId,
            "way" => 2_400_000_000 + osmId,
            _ => null,
        };
        return new Place(label, new GeoPosition(lat, lon), areaId);
    }

    private static string Inv2(double d) => d.ToString("0.0#####", CultureInfo.InvariantCulture);

    private static string Inv(double d) => d.ToString("0.#####", CultureInfo.InvariantCulture);
}
