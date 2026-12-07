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

    public static MenuScan Create(string barId, string website, MenuScanStatus status, string? evidence, DateTimeOffset now)
    {
        var scan = new MenuScan { BarId = barId.Trim() };
        scan.Update(website, status, evidence, now);
        return scan;
    }

    public void Update(string website, MenuScanStatus status, string? evidence, DateTimeOffset now)
    {
        Website = website.Length > 300 ? website[..300] : website;
        Status = status;
        Evidence = status == MenuScanStatus.Found && evidence is not null ? (evidence.Length > 200 ? evidence[..200] : evidence) : null;
        CheckedAt = now;
    }

    public bool IsFresh(DateTimeOffset now) => now - CheckedAt < (Status == MenuScanStatus.Unreachable ? RetryUnreachable : Fresh);
}

/// <summary>Looks for stout in the text of a menu.</summary>
public static partial class MenuText
{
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
