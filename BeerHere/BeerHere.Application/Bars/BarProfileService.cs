using System.Text.Json;
using System.Text.RegularExpressions;
using BeerHere.Application.Stout;
using BeerHere.Domain.Bars;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Bars;

/// <summary>One row of a menu.</summary>
public sealed record BarMenuItem(string Name, int? Sek, string? Section = null);

public sealed record BarProfileView(
    string BarId, string Name, string? Address, string? Phone, string? Email, string? Website, string? Instagram, string? OpeningHours,
    string? About, IReadOnlyList<BarMenuItem> Menu, DateTimeOffset FetchedAt);

/// <summary>A bar that is known by heart (its contact details), and whose website is read for the rest.</summary>
public sealed record KnownBar(string BarId, string Name, string Address, string? Phone, string? Email, string Website, string? Instagram, string? OpeningHours);

public static class KnownBars
{
    /// <summary>Riggan (Kungsgatan 16), the cocktail bar and restaurant next to the cinema Rigoletto. The contact details are from its own website.</summary>
    public static readonly KnownBar Riggan = new("osm:node/1814837305", "Riggan", "Kungsgatan 16, 111 35 Stockholm", "+46 8 502 571 20", "riggan@riggansthlm.se",
        "https://riggansthlm.se", "https://www.instagram.com/riggansthlm/", "Ons–tors 16:00–sent, fre 16:00–03:00, lör 19:00–03:00");

    public static readonly IReadOnlyList<KnownBar> All = [Riggan];
}

/// <summary>Turns the text of a menu into rows: "NAME • 95", "Estrella Damm ◊ 92 SEK/ST" and the like.</summary>
public static partial class BarMenuParser
{
    // a name, a bullet or a lozenge, and a price (the first of "150 / 270" for a half and a whole portion is the one shown)
    [GeneratedRegex(@"^(?<name>[^•◊\d][^•◊]{1,60}?)\s*[•◊·]\s*(?<price>\d{2,4})(?:\s*/\s*(?<second>\d{2,4}))?(?:\s*(?:SEK|kr))?(?:\s*/\s*(?:ST|st))?", RegexOptions.CultureInvariant)]
    private static partial Regex Row();

    public static IReadOnlyList<BarMenuItem> Parse(IEnumerable<string> texts, int maxPrice = 3000)
    {
        var items = new List<BarMenuItem>();
        foreach (var text in texts)
            foreach (var raw in text.Split('\n'))
            {
                var m = Row().Match(raw.Trim());
                if (!m.Success) continue;
                var name = Regex.Replace(m.Groups["name"].Value, @"\s+", " ").Trim(' ', '-', '•', '◊');
                var price = int.Parse(m.Groups["price"].Value);
                if (name.Length < 3 || price is < 10 || price > maxPrice) continue;
                items.Add(new BarMenuItem(name, price));
            }
        return items.DistinctBy(i => (i.Name.ToLowerInvariant(), i.Sek)).ToList();
    }
}

/// <summary>Keeps what the bars' own websites say: reads the site of a known bar and stores it, so it can be shown in the app.</summary>
public sealed class BarProfileService(IBarProfileRepository profiles, IMenuFetcher fetcher, MenuScanService menuScans, IUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <summary>How long a stored profile is used before the site is read again.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(7);

    public async Task<BarProfileView?> GetAsync(string barId, CancellationToken ct = default) =>
        await profiles.GetAsync(barId, ct) is { } p ? View(p) : null;

    public async Task<IReadOnlyList<BarProfileView>> ListAsync(CancellationToken ct = default) => (await profiles.ListAsync(ct)).Select(View).ToList();

    private static BarProfileView View(BarProfile p) =>
        new(p.BarId, p.Name, p.Address, p.Phone, p.Email, p.Website, p.Instagram, p.OpeningHours, p.About,
            JsonSerializer.Deserialize<List<BarMenuItem>>(p.MenuJson) ?? [], p.FetchedAt);

    /// <summary>Whether the bar has no profile or an old one.</summary>
    public async Task<bool> NeedsRefreshAsync(KnownBar bar, CancellationToken ct = default) =>
        await profiles.GetAsync(bar.BarId, ct) is not { } p || clock.GetUtcNow() - p.FetchedAt > Fresh;

    /// <summary>Reads the bar's website (and the menus it links to), keeps the result, and lets the beer price and the stout check look at the same pages.</summary>
    public async Task<BarProfileView> RefreshAsync(KnownBar bar, CancellationToken ct = default)
    {
        var fetch = await fetcher.FetchAsync(bar.Website, ct);
        var texts = fetch.Texts;
        var now = clock.GetUtcNow();

        var menu = BarMenuParser.Parse(texts.Skip(1));                      // the front page is the first text; the rest are menus
        var about = texts.Count > 0 ? Regex.Replace(texts[0], @"\n{2,}", "\n").Trim() : null;
        var json = JsonSerializer.Serialize(menu);

        var profile = await profiles.GetAsync(bar.BarId, ct);
        if (profile is null) { profile = BarProfile.Create(bar.BarId, bar.Name, now); await profiles.AddAsync(profile, ct); }
        profile.Update(bar.Name, bar.Address, bar.Phone, bar.Email, bar.Website, bar.Instagram, bar.OpeningHours, about, json, now);
        await unitOfWork.SaveChangesAsync(ct);

        try { await menuScans.ScanAsync(new MenuTarget(bar.BarId, bar.Name, bar.Website), ct); }   // the beer price and stout, from the same pages
        catch (Exception ex) when (ex is not OperationCanceledException) { /* the profile is kept either way */ }
        return View(profile);
    }
}
