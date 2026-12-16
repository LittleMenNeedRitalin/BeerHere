using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lykke.Web;

/// <summary>One thing on the bar's calendar: a concert or another event.</summary>
public sealed record LykkeEvent(string Id, string Date, string Time, string Kind, string Title, string Text, string Link, string Price = "", string Age = "", string More = "", List<string>? Images = null);

/// <summary>A short message shown on top of the page (for example "Closed on Friday").</summary>
public sealed record LykkeBanner(bool On, string Text, string Link);

public sealed record LykkeLive(LykkeBanner Banner, List<LykkeEvent> Events);

/// <summary>
/// The part of the Lykke Nytorget page that the people in charge edit: a banner and a list of concerts and events.
/// Kept in <c>Lykke:ContentFile</c> (in Docker /data/lykke-content.json). Everything that comes in is cleaned here,
/// because the result is shown to the public. Editing needs <c>Lykke:AdminKey</c>; without it nobody can edit.
/// </summary>
public sealed class LykkeStore
{
    public const int MaxEvents = 100;
    private readonly Lock gate = new();
    private readonly string? file;
    private readonly byte[] key;
    private readonly ILogger<LykkeStore>? logger;
    private LykkeLive current = Empty;

    public static LykkeLive Empty => new(new LykkeBanner(false, "", ""), []);

    public LykkeStore(IConfiguration? configuration = null, ILogger<LykkeStore>? logger = null)
    {
        this.logger = logger;
        file = configuration?["Lykke:ContentFile"] is { Length: > 0 } path ? path : configuration is null ? null : Path.Combine(AppContext.BaseDirectory, "App_Data", "lykke-content.json");
        key = Encoding.UTF8.GetBytes(configuration?["Lykke:AdminKey"] ?? "");
        Load();
    }

    /// <summary>True when an admin key is configured. Without one, editing is switched off.</summary>
    public bool CanEdit => key.Length >= 8;

    public bool KeyMatches(string? given)
    {
        if (!CanEdit || string.IsNullOrEmpty(given)) return false;
        var bytes = Encoding.UTF8.GetBytes(given);
        // Hash both so the comparison always takes the same time, whatever length was typed.
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), SHA256.HashData(key));
    }

    public LykkeLive Get() { lock (gate) return current; }

    public LykkeLive Save(LykkeLive input)
    {
        var clean = Clean(input);
        lock (gate) current = clean;
        Persist(clean);
        return clean;
    }

    /// <summary>Trims, limits and checks everything that will be shown publicly. Links must be http(s); dates must be real.</summary>
    public static LykkeLive Clean(LykkeLive? input)
    {
        if (input is null) return Empty;
        var banner = input.Banner is null ? Empty.Banner
            : new LykkeBanner(input.Banner.On, Limit(input.Banner.Text, 160), SafeLink(input.Banner.Link));
        var events = new List<LykkeEvent>();
        foreach (var e in (input.Events ?? []).Take(MaxEvents))
        {
            if (e is null) continue;
            var title = Limit(e.Title, 80);
            if (title.Length == 0) continue;
            if (!DateOnly.TryParseExact(e.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            var time = TimeOnly.TryParseExact(e.Time?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : "";
            var kind = e.Kind == "concert" ? "concert" : "event";
            var id = e.Id is { Length: > 0 and <= 40 } && e.Id.All(char.IsLetterOrDigit) ? e.Id : Guid.NewGuid().ToString("N")[..8];
            events.Add(new LykkeEvent(id, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), time, kind, title, Limit(e.Text, 600), SafeLink(e.Link),
                Limit(e.Price, 60), Limit(e.Age, 40), Limit(e.More, 3000),
                (e.Images ?? []).Where(ImageStore.ValidName).Distinct().Take(ImageStore.MaxPerEvent).ToList()));
        }
        return new LykkeLive(banner, events.OrderBy(e => e.Date, StringComparer.Ordinal).ThenBy(e => e.Time, StringComparer.Ordinal).ToList());
    }

    private static string Limit(string? s, int max)
    {
        var t = new string((s ?? "").Where(c => !char.IsControl(c) || c == '\n').ToArray()).Trim();
        return t.Length <= max ? t : t[..max];
    }

    private static string SafeLink(string? s)
    {
        var t = (s ?? "").Trim();
        if (t.Length is 0 or > 300) return "";
        return Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? u.AbsoluteUri : "";
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private void Persist(LykkeLive data)
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not save the Lykke content"); }
    }

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try { lock (gate) current = Clean(JsonSerializer.Deserialize<LykkeLive>(File.ReadAllText(file), Json)); }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not read the Lykke content"); }
    }
}
