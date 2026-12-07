using System.Text.Json;
using System.Text.RegularExpressions;
using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Items;

public sealed class SkinOptions
{
    public const string SectionName = "Skins";

    /// <summary>Set to false for no skins at all (only the bars' own things are found).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>An open list of all skins with their pictures (the ByMykel CSGO-API).</summary>
    public string Url { get; set; } = "https://raw.githubusercontent.com/ByMykel/CSGO-API/main/public/api/en/skins.json";

    /// <summary>Where the list and the pictures are kept. Empty means next to the database.</summary>
    public string? CacheDirectory { get; set; }

    public int RefreshDays { get; set; } = 7;

    /// <summary>Hand out only the best skins (knives, gloves and the top AK-47, AWP, M4 and Desert Eagle). Everything is still known, for old items and the owner's gift page.</summary>
    public bool OnlyBest { get; set; }
}

/// <summary>
/// The skins, from an open Counter-Strike list. The list is fetched once and kept on disk, and every picture is fetched once and
/// kept too, so the app is quick and still works if the list's site is down.
/// </summary>
internal sealed partial class CsSkinCatalog(
    IHttpClientFactory httpFactory, IOptions<SkinOptions> options, TimeProvider clock, ILogger<CsSkinCatalog> logger) : ISkinCatalog
{
    private const string CacheFile = "skins.json";
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<SkinInfo> _list = [];
    private IReadOnlyList<SkinInfo> _best = [];
    private Dictionary<string, SkinInfo> _byId = [];
    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
    private bool _loaded;

    private SkinOptions Options => options.Value;
    private string Directory => Options.CacheDirectory ?? Path.Combine(AppContext.BaseDirectory, "skins");

    public async Task<IReadOnlyList<SkinInfo>> ListAsync(CancellationToken ct = default)
    {
        await EnsureLoadedAsync(ct);
        return Options.OnlyBest ? _best : _list;
    }

    public async Task<IReadOnlyList<SkinInfo>> ListAllAsync(CancellationToken ct = default)
    {
        await EnsureLoadedAsync(ct);
        return _list;
    }

    public async Task<SkinInfo?> FindAsync(string id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(ct);
        return _byId.GetValueOrDefault(id);
    }

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (_loaded && now - _checkedAt < TimeSpan.FromDays(Options.RefreshDays)) return;
        if (!_loaded && now - _checkedAt < RetryAfterFailure) return;   // it failed a moment ago: do not hammer the site

        await _gate.WaitAsync(ct);
        try
        {
            now = clock.GetUtcNow();
            if (_loaded && now - _checkedAt < TimeSpan.FromDays(Options.RefreshDays)) return;
            if (!_loaded && now - _checkedAt < RetryAfterFailure) return;
            _checkedAt = now;

            var file = Path.Combine(Directory, CacheFile);
            var fresh = File.Exists(file) && now - File.GetLastWriteTimeUtc(file) < TimeSpan.FromDays(Options.RefreshDays);
            if (fresh && TryReadCache(file)) return;

            if (await TryDownloadAsync(file, ct)) return;
            if (File.Exists(file)) TryReadCache(file);   // an old list is better than none
        }
        finally { _gate.Release(); }
    }

    private bool TryReadCache(string file)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<SkinInfo>>(File.ReadAllText(file));
            if (list is null || list.Count == 0) return false;
            Set(list);
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read the saved skin list");
            return false;
        }
    }

    private async Task<bool> TryDownloadAsync(string file, CancellationToken ct)
    {
        try
        {
            using var client = httpFactory.CreateClient(nameof(CsSkinCatalog));
            client.Timeout = TimeSpan.FromSeconds(90);
            await using var stream = await client.GetStreamAsync(Options.Url, ct);
            var list = await ParseAsync(stream, ct);
            if (list.Count == 0) return false;

            System.IO.Directory.CreateDirectory(Directory);
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(list), ct);
            Set(list);
            logger.LogInformation("Loaded {Count} skins", list.Count);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or UnauthorizedAccessException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning(ex, "Could not fetch the skin list");
            return false;
        }
    }

    private void Set(List<SkinInfo> list)
    {
        _byId = list.ToDictionary(s => s.Id);
        _list = list;
        _best = SkinCuration.Cool(list);
        _loaded = true;
    }

    /// <summary>Reads the list from the open source. Skins without a picture are left out, and a skin that is listed twice is kept once.</summary>
    internal static async Task<List<SkinInfo>> ParseAsync(Stream json, CancellationToken ct = default)
    {
        using var doc = await JsonDocument.ParseAsync(json, cancellationToken: ct);
        var result = new List<SkinInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var s in doc.RootElement.EnumerateArray())
        {
            var id = Str(s, "id");
            var name = Str(s, "name");
            var image = Str(s, "image");
            if (id is null || name is null || image is null || !SafeId().IsMatch(id) || !seen.Add(name)) continue;

            var rarity = s.TryGetProperty("rarity", out var r) ? r : default;
            var rarityName = Str(rarity, "name") ?? "Consumer Grade";
            result.Add(new SkinInfo(
                id, name,
                s.TryGetProperty("weapon", out var w) ? Str(w, "name") ?? "" : "",
                s.TryGetProperty("pattern", out var p) ? Str(p, "name") ?? "" : "",
                s.TryGetProperty("category", out var c) ? Str(c, "name") ?? "" : "",
                GradeOf(rarityName, name), rarityName, Str(rarity, "color") ?? "#b0c3d9",
                Num(s, "min_float", 0), Num(s, "max_float", 1), image));
        }
        return result;
    }

    internal static SkinGrade GradeOf(string rarityName, string skinName)
    {
        if (skinName.StartsWith('★')) return SkinGrade.RareSpecial;   // knives and gloves
        return rarityName switch
        {
            "Consumer Grade" => SkinGrade.Consumer,
            "Industrial Grade" => SkinGrade.Industrial,
            "Mil-Spec Grade" => SkinGrade.MilSpec,
            "Restricted" => SkinGrade.Restricted,
            "Classified" => SkinGrade.Classified,
            "Covert" => SkinGrade.Covert,
            "Extraordinary" => SkinGrade.RareSpecial,
            "Contraband" => SkinGrade.Contraband,
            _ => SkinGrade.Consumer,
        };
    }

    // ---- Pictures ----

    public async Task<SkinPicture?> GetPictureAsync(string id, CancellationToken ct = default)
    {
        if (!SafeId().IsMatch(id) || await FindAsync(id, ct) is not { } skin) return null;   // only skins in the list, never an address from outside

        var file = Path.Combine(Directory, "images", id + ".png");
        try
        {
            if (File.Exists(file)) return new SkinPicture(await File.ReadAllBytesAsync(file, ct), "image/png");

            if (!Uri.TryCreate(skin.ImageUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase))
                return null;

            using var client = httpFactory.CreateClient(nameof(CsSkinCatalog));
            client.Timeout = TimeSpan.FromSeconds(30);
            var bytes = await client.GetByteArrayAsync(skin.ImageUrl + "/256fx256f", ct);   // the small picture, 256 pixels
            if (bytes.Length < 100) return null;

            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, bytes, ct);
            return new SkinPicture(bytes, "image/png");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogDebug(ex, "No picture for skin {Id}", id);
            return null;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double Num(JsonElement e, string name, double fallback) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;

    [GeneratedRegex("^[A-Za-z0-9_-]{1,80}$")]
    private static partial Regex SafeId();
}

/// <summary>Loads the skin list when the app starts, so the first check-in does not have to wait for it.</summary>
internal sealed class SkinCatalogWarmup(ISkinCatalog catalog, ILogger<SkinCatalogWarmup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await catalog.ListAsync(stoppingToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "The skin list was not loaded at start"); }
    }
}
