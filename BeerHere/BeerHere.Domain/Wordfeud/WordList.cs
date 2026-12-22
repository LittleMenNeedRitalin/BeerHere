using System.IO.Compression;

namespace BeerHere.Domain.Wordfeud;

/// <summary>The words that may be laid. Kept as an interface so tests can use a small list.</summary>
public interface IWordList
{
    bool Contains(string word);
}

/// <summary>The Swedish words (lower case, 2 to 15 letters), read once from the list built into the app.</summary>
public sealed class SwedishWordList : IWordList
{
    private static readonly Lazy<SwedishWordList> Shared = new(() => new SwedishWordList());
    public static SwedishWordList Instance => Shared.Value;

    private readonly HashSet<string> _words;

    private SwedishWordList()
    {
        // the list is a file next to the app (copied with it by the build and by publish)
        var path = Path.Combine(AppContext.BaseDirectory, "Wordfeud", "words.sv.gz");
        if (!File.Exists(path)) throw new InvalidOperationException("The word list is missing: " + path);
        using var raw = File.OpenRead(path);
        using var zip = new GZipStream(raw, CompressionMode.Decompress);
        using var reader = new StreamReader(zip);
        _words = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line) if (line.Length > 0) _words.Add(line);
    }

    public int Count => _words.Count;
    public bool Contains(string word) => _words.Contains(word.ToLowerInvariant());
}

/// <summary>A fixed list, for tests.</summary>
public sealed class FixedWordList(IEnumerable<string> words) : IWordList
{
    private readonly HashSet<string> _words = new(words.Select(w => w.ToLowerInvariant()));
    public bool Contains(string word) => _words.Contains(word.ToLowerInvariant());
}
