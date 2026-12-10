using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;

namespace BeerHere.Application.Stout;

/// <summary>A bar whose website is to be looked at.</summary>
public sealed record MenuTarget(string BarId, string Name, string Website);

/// <summary>The pages read from one website. <see cref="Reachable"/> is false when not even the first page could be read.</summary>
public sealed record MenuFetch(bool Reachable, IReadOnlyList<string> Texts);

/// <summary>Reads the front page of a bar's website and the pages that look like a menu. Implemented against the web in Infrastructure.</summary>
public interface IMenuFetcher
{
    Task<MenuFetch> FetchAsync(string website, CancellationToken ct = default);
}

/// <summary>Where bars wait to have their menu looked at. Never blocks, and drops targets when it is full.</summary>
public interface IMenuScanQueue
{
    void Enqueue(IEnumerable<MenuTarget> targets);

    /// <summary>How many bars are still waiting or being looked at.</summary>
    int Pending { get; }
}

/// <summary>Looks at one bar's website for stout and keeps what it found.</summary>
public sealed class MenuScanService(IMenuFetcher fetcher, IStoutRepository stout, IUnitOfWork unitOfWork, BeerHere.Application.Common.IReadCache cache, TimeProvider clock)
{
    /// <summary>Returns false when the result from before is still fresh, so nothing was fetched.</summary>
    public async Task<bool> ScanAsync(MenuTarget target, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var previous = await stout.GetScanAsync(target.BarId, ct);
        if (previous is not null && previous.Website == target.Website && previous.IsFresh(now)) return false;

        var fetch = await fetcher.FetchAsync(target.Website, ct);
        var evidence = fetch.Texts.Select(MenuText.FindStout).FirstOrDefault(e => e is not null);
        var price = fetch.Texts.Select(MenuText.FindBeerPrice).Where(x => x is not null).MinBy(x => x!.Sek);   // the cheapest ordinary beer on any of the pages
        var status = !fetch.Reachable ? MenuScanStatus.Unreachable : evidence is not null ? MenuScanStatus.Found : MenuScanStatus.NotFound;

        if (previous is null) await stout.AddScanAsync(MenuScan.Create(target.BarId, target.Website, status, evidence, now, price?.Sek, price?.Evidence), ct);
        else previous.Update(target.Website, status, evidence, now, price?.Sek, price?.Evidence);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate("stout-flags");
        return true;
    }
}

/// <summary>Pulls the readable text and the menu links out of a web page, and reads robots.txt.</summary>
public static partial class MenuHtml
{
    [GeneratedRegex(@"<(script|style|noscript|svg)\b.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Hidden();
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();
    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Tags();
    [GeneratedRegex(@"<\s*/?\s*(p|div|li|ul|ol|tr|td|th|table|h[1-6]|br|section|article|header|footer|dd|dt|dl)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Blocks();
    [GeneratedRegex(@"<a\b[^>]*?\bhref\s*=\s*[""']([^""']+)[""'][^>]*>(.*?)</a\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Anchor();
    [GeneratedRegex(@"(men[yu]|menu|dryck|drink|dricka|beer|bar\b|carte|krog|\böl\b|\bmat\b|food)", RegexOptions.IgnoreCase)]
    private static partial Regex MenuWord();
    [GeneratedRegex(@"\.(jpe?g|png|gif|webp|svg|zip|docx?|xlsx?|mp4|mp3)$", RegexOptions.IgnoreCase)]
    private static partial Regex NotAPage();

    /// <summary>Where menus usually are on a bar's site, tried when the front page links to none.</summary>
    public static readonly IReadOnlyList<string> CommonMenuPaths = ["/meny", "/menu", "/dryck", "/drinks", "/dryckesmeny", "/dricka", "/menyer", "/bar"];

    public static bool IsPdf(Uri uri) => uri.AbsolutePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>The usual menu addresses on the same site, except the ones already read.</summary>
    public static IReadOnlyList<Uri> GuessedMenuPages(Uri site, IEnumerable<Uri> already)
    {
        var seen = already.Select(u => u.GetLeftPart(UriPartial.Path).TrimEnd('/').ToLowerInvariant()).ToHashSet();
        return CommonMenuPaths.Select(path => new Uri(site, path)).Where(u => !seen.Contains(u.GetLeftPart(UriPartial.Path).TrimEnd('/').ToLowerInvariant())).ToList();
    }

    /// <summary>The visible words of a page, without scripts, styles and tags.</summary>
    public static string Text(string html)
    {
        var s = Comments().Replace(Hidden().Replace(html, " "), " ");
        s = Blocks().Replace(s, "\n");   // a new row for each paragraph, list item, table row and so on, so a menu keeps its lines
        s = Tags().Replace(s, " ");
        var lines = WebUtility.HtmlDecode(s).Split('\n').Select(l => Regex.Replace(l, @"[ \t\r\f\v\u00a0]+", " ").Trim()).Where(l => l.Length > 0);
        return string.Join('\n', lines);
    }

    /// <summary>Links on the same site that look like a menu or a drinks list, best guesses first, at most <paramref name="max"/>.</summary>
    public static IReadOnlyList<Uri> MenuLinks(string html, Uri page, int max = 3)
    {
        var found = new List<Uri>();
        foreach (Match m in Anchor().Matches(html))
        {
            var href = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
            if (href.StartsWith('#') || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Uri.TryCreate(page, href, out var uri) || uri.Scheme is not ("http" or "https")) continue;
            // only the bar's own site, but a menu that is a PDF often lives with the site builder's files, so a PDF on another public host is let through
            if (!string.Equals(uri.Host, page.Host, StringComparison.OrdinalIgnoreCase) && !IsPdf(uri)) continue;
            if (NotAPage().IsMatch(uri.AbsolutePath)) continue;

            var label = Tags().Replace(m.Groups[2].Value, " ");
            if (!MenuWord().IsMatch(uri.AbsolutePath) && !MenuWord().IsMatch(label) && !IsPdf(uri)) continue;

            var clean = new UriBuilder(uri) { Fragment = "" }.Uri;
            if (clean != page && !found.Contains(clean)) found.Add(clean);
        }
        // a link with "meny" or "menu" in its address is the likeliest, and then one about drinks
        return found.OrderByDescending(u => Regex.IsMatch(u.AbsolutePath, "men[yu]", RegexOptions.IgnoreCase))
                    .ThenByDescending(u => Regex.IsMatch(u.AbsolutePath, "dryck|drink|bar|öl", RegexOptions.IgnoreCase)).Take(max).ToList();
    }

    /// <summary>Whether robots.txt lets <paramref name="agent"/> read <paramref name="path"/>. The longest matching rule wins, and a missing file allows everything.</summary>
    public static bool RobotsAllow(string? robots, string agent, string path)
    {
        if (string.IsNullOrWhiteSpace(robots)) return true;
        path = string.IsNullOrEmpty(path) ? "/" : path;

        var rules = new List<(bool Allow, string Prefix)>();
        var groupAgents = new List<string>();
        var inRules = false;
        var specific = false;   // rules for our own name take over from the general ones
        var general = new List<(bool, string)>();
        var own = new List<(bool, string)>();

        foreach (var raw in robots.Split('\n'))
        {
            var line = raw.Split('#')[0].Trim();
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();

            if (key == "user-agent")
            {
                if (inRules) { groupAgents.Clear(); inRules = false; }
                groupAgents.Add(value.ToLowerInvariant());
            }
            else if (key is "allow" or "disallow")
            {
                inRules = true;
                var rule = (key == "allow", value);
                if (groupAgents.Contains("*")) general.Add(rule);
                if (groupAgents.Any(a => a != "*" && agent.Contains(a, StringComparison.OrdinalIgnoreCase))) { own.Add(rule); specific = true; }
            }
        }

        rules = specific ? own : general;
        var best = (Allow: true, Length: -1);
        foreach (var (allow, prefix) in rules)
        {
            if (prefix.Length == 0) continue;   // "Disallow:" with nothing means everything is allowed
            if (!Matches(prefix, path)) continue;
            if (prefix.Length > best.Length || (prefix.Length == best.Length && allow)) best = (allow, prefix.Length);
        }
        return best.Allow;
    }

    // robots.txt patterns: * matches anything and a final $ means the end of the address
    private static bool Matches(string pattern, string path)
    {
        var anchored = pattern.EndsWith('$');
        if (anchored) pattern = pattern[..^1];
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + (anchored ? "$" : "");
        return Regex.IsMatch(path, regex);
    }
}
