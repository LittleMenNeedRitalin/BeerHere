using System.Text.RegularExpressions;

namespace BeerHere.Domain.Stout;

public enum MenuScanStatus { Found, NotFound, Unreachable }

/// <summary>What a look at a bar's own website showed about stout. Redone now and then, since menus change.</summary>
public sealed class MenuScan
{
    /// <summary>A result is trusted for this long before the site is looked at again.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(30);
    /// <summary>A site that could not be reached is tried again sooner.</summary>
    public static readonly TimeSpan RetryUnreachable = TimeSpan.FromDays(7);

    private MenuScan() { }

    public string BarId { get; private set; } = "";
    public string Website { get; private set; } = "";
    public MenuScanStatus Status { get; private set; }
    /// <summary>The words around the match, so it is clear why the bar counts (for example "…Guinness 0,4 l 79 kr…").</summary>
    public string? Evidence { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }

    /// <summary>What an ordinary beer costs according to the menu, in kronor for about 40 cl. Null when no price could be read.</summary>
    public int? BeerPrice { get; private set; }
    /// <summary>The row of the menu the price was read from.</summary>
    public string? PriceEvidence { get; private set; }

    public static MenuScan Create(string barId, string website, MenuScanStatus status, string? evidence, DateTimeOffset now, int? beerPrice = null, string? priceEvidence = null)
    {
        var scan = new MenuScan { BarId = barId.Trim() };
        scan.Update(website, status, evidence, now, beerPrice, priceEvidence);
        return scan;
    }

    public void Update(string website, MenuScanStatus status, string? evidence, DateTimeOffset now, int? beerPrice = null, string? priceEvidence = null)
    {
        BeerPrice = beerPrice is >= MenuText.MinPrice and <= MenuText.MaxPrice ? beerPrice : null;
        PriceEvidence = BeerPrice is null || priceEvidence is null ? null : (priceEvidence.Length > 120 ? priceEvidence[..120] : priceEvidence);
        Website = website.Length > 300 ? website[..300] : website;
        Status = status;
        Evidence = status == MenuScanStatus.Found && evidence is not null ? (evidence.Length > 200 ? evidence[..200] : evidence) : null;
        CheckedAt = now;
    }

    public bool IsFresh(DateTimeOffset now) => now - CheckedAt < (Status == MenuScanStatus.Unreachable ? RetryUnreachable : Fresh);
}

/// <summary>What was read from a menu about the price of an ordinary beer.</summary>
public sealed record BeerPriceFinding(int Sek, string Evidence);

/// <summary>How dear a bar is, from the price of an ordinary beer.</summary>
public enum PriceTier { Cheap, Normal, Dear }

/// <summary>Looks for stout, and for what an ordinary beer costs, in the text of a menu.</summary>
public static partial class MenuText
{
    /// <summary>Prices outside this range are not a beer (a year, a bottle of champagne, a phone number).</summary>
    public const int MinPrice = 25, MaxPrice = 250;

    /// <summary>Up to this is a cheap bar, from <see cref="DearFrom"/> a dear one.</summary>
    public const int CheapUpTo = 55, DearFrom = 80;

    public static PriceTier TierOf(int sek) => sek <= CheapUpTo ? PriceTier.Cheap : sek >= DearFrom ? PriceTier.Dear : PriceTier.Normal;

    // the beers people mean when they say "a beer": draught, lager, pilsner and the big brands
    [GeneratedRegex(@"\b(fatöl|stor stark|starköl|pilsner|pils|lager|öl|carlsberg|heineken|tuborg|norrlands|falcon|mariestads|spendrups|pripps|krönleins|staropramen|corona|estrella|kronenbourg|stella|budweiser|peroni|sol|1664|grimbergen)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrdinaryBeer();

    // craft, specials, bottles and other things that are not the everyday beer
    [GeneratedRegex(@"\b(ipa|neipa|apa|stout|guinness|porter|sour|lambic|trappist|weiss|vete|veteöl|barrel|imperial|session|alkoholfri|lättöl|flaska|flaskor|burk|cider|vin|drink|cocktail|shot|whisky|gin|rom)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotEveryday();

    [GeneratedRegex(@"(?<![\d,.:/])(\d{2,3})(?:[.,]\d{2})?(?!\d)(?<unit>\s*(?:kr\b|:-|,-|sek\b|spänn)|)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"^\s*(?:cl|ml|dl|l\b|%|procent|kcal|år|st\b|g\b|kl\b|:\d|\.\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Measure();

    [GeneratedRegex(@"(?<![\d,.])(\d{2,3})\s?cl\b|(?<![\d])0[,.](\d{1,2})\s?l\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Size();

    /// <summary>
    /// What an ordinary beer costs: the cheapest everyday beer (draught, lager, pilsner, a big brand) with a price on the same row or the row
    /// after, counted for about 40 cl when a size is given. Craft beer, bottles and drinks are not what it is about. Null if nothing fits.
    /// </summary>
    public static BeerPriceFinding? FindBeerPrice(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Split('\n');
        BeerPriceFinding? best = null;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            // a row that names a beer, or a row that is only a price right after a row that names one
            var named = OrdinaryBeer().IsMatch(line) && !NotEveryday().IsMatch(line);
            var priceOnly = !named && i > 0 && lines[i - 1].Length <= 60 && OrdinaryBeer().IsMatch(lines[i - 1]) && !NotEveryday().IsMatch(lines[i - 1]) && line.Length <= 24 && OnlyAPrice(line);
            if (!named && !priceOnly) continue;

            var size = SizeOf(line) ?? (i > 0 && priceOnly ? SizeOf(lines[i - 1]) : null);
            foreach (Match m in Number().Matches(line))
            {
                var after = line[(m.Index + m.Length - m.Groups["unit"].Length)..];
                if (Measure().IsMatch(after)) continue;                                   // "40 cl", "4,5 %"
                var marked = m.Groups["unit"].Length > 0;
                var lastOnRow = line[(m.Index + m.Length)..].Trim().Length == 0;
                if (!marked && !lastOnRow) continue;                                      // a bare number in the middle of a row is not a price

                var price = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                var at40 = size is >= 25 and <= 60 ? (int)Math.Round(price * 40.0 / size.Value) : price;
                if (at40 is < MinPrice or > MaxPrice) continue;

                var evidence = (priceOnly ? lines[i - 1] + " " : "") + line;
                if (best is null || at40 < best.Sek) best = new BeerPriceFinding(at40, evidence.Trim());
            }
        }
        return best;
    }

    /// <summary>A row with nothing but a price (and perhaps a size): no other words.</summary>
    private static bool OnlyAPrice(string line) => !Regex.IsMatch(Regex.Replace(line, @"\b(cl|ml|kr|sek|l)\b", "", RegexOptions.IgnoreCase), @"\p{L}");

    private static int? SizeOf(string line)
    {
        var m = Size().Match(line);
        if (!m.Success) return null;
        return m.Groups[1].Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
                                   : int.Parse(m.Groups[2].Value.PadRight(2, '0'), System.Globalization.CultureInfo.InvariantCulture);   // 0,4 l is 40 cl and 0,33 l is 33 cl
    }

    // Guinness is the one people mean, the rest are the other stouts that are poured at pubs. A bare "stout" counts too.
    [GeneratedRegex(@"\b(guinness|murphy'?s|beamish|stout)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    /// <summary>The words around the first mention of stout, or null if there is none.</summary>
    public static string? FindStout(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = Word().Match(text);
        if (!m.Success) return null;

        var from = Math.Max(0, m.Index - 40);
        var to = Math.Min(text.Length, m.Index + m.Length + 60);
        var snippet = Regex.Replace(text[from..to], @"\s+", " ").Trim();
        return (from > 0 ? "…" : "") + snippet + (to < text.Length ? "…" : "");
    }
}
