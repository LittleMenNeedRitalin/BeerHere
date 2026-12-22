using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BeerHere.Application.Hitster;

/// <summary>One track Spotify answered a search with.</summary>
public sealed record SpotifyCandidate(string Id, string Name, IReadOnlyList<string> Artists, string Album, int? Year);

/// <summary>Asks Spotify for tracks. Not configured (no keys on the server) means it never answers and nothing is linked.</summary>
public interface ISpotifyTrackFinder
{
    bool Configured { get; }

    /// <exception cref="SpotifyBusyException">Spotify asked us to slow down.</exception>
    /// <exception cref="SpotifyUnavailableException">Spotify could not be reached or refused the keys.</exception>
    Task<IReadOnlyList<SpotifyCandidate>> SearchAsync(string artist, string title, CancellationToken ct = default);
}

public sealed class SpotifyBusyException(TimeSpan retryAfter) : Exception("Spotify ber oss vänta en stund.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed class SpotifyUnavailableException(string message) : Exception(message);

/// <summary>Picks the original recording among Spotify's answers: the right title and artist, not a live take, a remix, a karaoke version or a cover, and the earliest release.</summary>
public static class SpotifyMatching
{
    private static readonly string[] BadWords = ["live", "remix", "karaoke", "cover", "tribute", "instrumental", "acoustic", "demo", "edit", "version", "mix", "rehearsal", "unplugged", "medley", "sped up", "slowed", "8-bit", "lullaby", "piano"];

    public static SpotifyCandidate? Pick(string artist, string title, IReadOnlyList<SpotifyCandidate> candidates)
    {
        var wantTitle = Key(StripSuffix(title));
        var wantArtist = Key(MainArtist(artist));
        if (wantTitle.Length == 0 || wantArtist.Length == 0) return null;
        var good = new List<(SpotifyCandidate C, int Order)>();
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (Key(StripSuffix(c.Name)) != wantTitle) continue;
            if (!c.Artists.Any(a => { var k = Key(a); return k == wantArtist || k.Contains(wantArtist) || wantArtist.Contains(k) && k.Length >= 4; })) continue;
            if (HasBadWord(c.Name, title) || HasBadWord(c.Album, title)) continue;
            good.Add((c, i));
        }
        return good.OrderBy(g => g.C.Year ?? 9999).ThenBy(g => g.Order).Select(g => g.C).FirstOrDefault();
    }

    private static bool HasBadWord(string text, string requested)
    {
        var t = " " + Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ") + " ";
        var r = " " + Regex.Replace(requested.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ") + " ";
        return BadWords.Any(w => t.Contains(" " + w + " ") && !r.Contains(" " + w + " "));
    }

    /// <summary>"Dancing Queen - Remastered 2011" and "Dancing Queen (feat. X)" are both "Dancing Queen".</summary>
    private static string StripSuffix(string title)
    {
        var t = Regex.Replace(title, @"\s*[\(\[].*?[\)\]]", "");
        var dash = t.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? t[..dash] : t;
    }

    private static string MainArtist(string artist) => Regex.Split(artist, @"\s+(?:feat\.?|ft\.?|featuring|&|and|och|with|x)\s+|,|/", RegexOptions.IgnoreCase)[0].Trim();

    private static string Key(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }
}
