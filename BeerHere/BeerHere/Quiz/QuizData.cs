using System.Globalization;
using System.Text;

namespace BeerHere.Quiz;

/// <summary>A question in a quiz: the Spotify tracks to play, what to answer and which answers count.</summary>
public sealed record QuizQuestion(int Number, int Round, string Ask, string Answer, string[] Accepted, string[] Tracks, int Points = 1, string? Note = null, string? Hint = null, int Start = 0);

public sealed record QuizRound(int Number, string Title, string Help);

/// <summary>A whole quiz: the built-in one or one made in the app.</summary>
public sealed record QuizDefinition(string Id, string Title, string? Author, QuizRound[] Rounds, QuizQuestion[] Questions, bool BuiltIn = false);

/// <summary>
/// An establishment where the quiz is run, and how the night looks there (big screen and phones): the name of the place, the title, the colours, the font and a logo.
/// Everything is checked in <see cref="Clean"/> (colours as #rrggbb, the font from a short list, the logo as a small image), so it is safe to put in a style attribute.
/// </summary>
public sealed record Venue(string Id, string Name, string Kicker, string TitleTop, string TitleBottom, string Background, string Text, string Accent, string Font, string? Logo, bool Disc = true, bool Uppercase = true, bool BuiltIn = false)
{

    //Test
    public const string DefaultId = "beerhere", RigganId = "riggan";
    public static readonly Venue Default = new(DefaultId, "BeerHere", "", "MUSIK", "QUIZ", "#0c2015", "#ffe6cb", "#c58516", "jost", null, BuiltIn: true);
    public static readonly Venue Riggan = Default with { Id = RigganId, Name = "RIGGAN", Kicker = "Cocktailbar · Restaurang · Klubb" };

    public static string NewId() => Guid.NewGuid().ToString("N")[..10];

    public static readonly IReadOnlyDictionary<string, (string Label, string Css)> Fonts = new Dictionary<string, (string, string)>
    {
        ["jost"] = ("Jost (modern)", "\"Jost\", \"Ubuntu\", system-ui, sans-serif"),
        ["serif"] = ("Serif (klassisk)", "Georgia, \"Times New Roman\", serif"),
        ["rounded"] = ("Rundad (mjuk)", "ui-rounded, \"Trebuchet MS\", system-ui, sans-serif"),
        ["impact"] = ("Tjock (affisch)", "Impact, \"Arial Black\", sans-serif"),
        ["mono"] = ("Skrivmaskin", "\"Courier New\", ui-monospace, monospace"),
    };

    private static readonly System.Text.RegularExpressions.Regex HexColour = new("^#[0-9a-fA-F]{6}$");
    public const int MaxLogoChars = 400_000;

    public static string Colour(string? c, string fallback) => c is not null && HexColour.IsMatch(c.Trim()) ? c.Trim().ToLowerInvariant() : fallback;

    public static bool IsLogo(string? l) => l is { Length: > 0 and <= MaxLogoChars } &&
        (l.StartsWith("data:image/png;base64,") || l.StartsWith("data:image/jpeg;base64,") || l.StartsWith("data:image/webp;base64,")) &&
        l.AsSpan(l.IndexOf(',') + 1).IndexOfAnyExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=") < 0;

    public Venue Clean()
    {
        static string T(string? s, int max) { var t = (s ?? "").Trim(); return t.Length > max ? t[..max] : t; }
        return new(Id, T(Name, 24), T(Kicker, 60), T(TitleTop, 16), T(TitleBottom, 16), Colour(Background, Default.Background), Colour(Text, Default.Text), Colour(Accent, Default.Accent),
            Fonts.ContainsKey(Font ?? "") ? Font : "jost", IsLogo(Logo) ? Logo : null, Disc, Uppercase, BuiltIn);
    }

    /// <summary>The CSS variables for the big screen, as the value of a style attribute.</summary>
    public string Style()
    {
        var v = Clean();
        return $"--green:{v.Background};--green-deep:color-mix(in srgb,{v.Background} 60%,black);--cream:{v.Text};--amber:{v.Accent};--amber-deep:color-mix(in srgb,{v.Accent} 85%,black);" +
               $"--tv-font:{Fonts[v.Font].Css};--tv-case:{(v.Uppercase ? "uppercase" : "none")};";
    }
}

/// <summary>
/// "Musikquiz 10/12" by Johan Pahlbäck: the questions follow the participant booklet,
/// the tracks follow the Spotify playlist "Quiz 10/12" (3GKXX7B20HV7ywERMnz1dq) in order.
/// </summary>
public static class QuizData
{
    public const string PlaylistId = "3GKXX7B20HV7ywERMnz1dq";

    private static readonly string[] T =
    [
        "1oYYd2gnWZYrt89EBXdFiO","3glqlA5qY3bbo8UaUDGPnw","6EnNjWkk1YX3fsTXtwO773","5Z8HZM6iQMhhqyPcCGY5g9","2pYCyEwJ0xKnWbuQkqNHgp",
        "7kzKAuUzOITUauHAhoMoxA","4NiyMmBdlVHpZWScgdBvnt","6WEqv0weyfwWg8JpeDl1BK","0gBfLS4aqbrr1ZvVv8dqWB","62LJFaYihsdVrrkgUOJC05",
        "0shK5iZQppbHPQYiy60xs9","0ix0QiT745Gyqo06J75hWs","73TxYZd0lBCVRrHawrAglA","2Gy7qnDwt8Z3MNxqat4CsK","2xLMifQCjDGFmkHkpNLD9h",
        "5duZVZ4m1TaJDTCbeHG8TG","1g10rYqM3jJQsWRnXCFcx7","4tHqQMWSqmL6YjXwsqthDI","1ghlpxVfPbFH2jenrv9vVw","50csT5Qb2qOF7lHdDQ1Sbx",
        "7CD8O3gZ5NB7jkfO5cv0WD","3FnSNtCcN0dySWXSQ0lFQl","1JSIWsJfxOji0FrxFcxdCK","5g7sDjBhZ4I3gcFIpkrLuI","61fT12l0R16DiB9dd4zkfy",
        "1US01PIcb3RFVrcN8mO8CS","2EC9IJj7g0mN1Q5VrZkiYY","7Gs3otHnZDq514kFHf0nx7","3702l19pLmnSRKFEzDnVeM","0infHb5VLogAe1NvKPFoeu",
        "3WC5CVAahvn98hiseoIvbw","70ZlAJGfC4DesFw4oQ7YZM","6x4tKaOzfNJpEJHySoiJcs","4TCL0qqKyqsMZml0G3M9IM","1rVtFlUfqw2CURCL6hoF24",
        "20I6sIOMTCkB6w7ryavxtO","0t8h41n20K1BkByBDqWAoN","7FwBtcecmlpc1sLySPXeGE","2UT3iEU7uQAXNUxCKfiZAj","275a9yzwGB6ncAW4SxY7q3",
        "6WCeFNVAXUtNczb7lqLiZU","49dZdmgIRp9DAul5ch7qCi","3j84U36KvLeXNDPv4t5pI8","7c3SbTuufigBWURcICnAWy","0d28khcov6AiegSCpG5TuT",
        "7EVDIXEOFAAvzwu6xk0nUz","5p3JunprHCxClJjOmcLV8G","2xar08Fq5xra2KKZs5Bw9j","19a3JfW8BQwqHWUMbcqSx8","5tdKaKLnC4SgtDZ6RlWeal",
        "2GiJpAxK7T6JddAmEVreKT","4YznFN5GKhMnAwC6JsjCiA","42o3gy9e8dzBHvQE991ad8","4QlzkaRHtU8gAdwqjWmO8n","5lc9L9FeLBwlJPgEbq9uEw",
        "5cXKhFw5kjRSfifazrnPbp","6txGFpco4cfgG1sA1MxLCp","4DmgUMnnCw27Tu5Jvqhm1n","6bK9BH9Ts8Gj5JFvnQkzak","3ZZq9396zv8pcn5GYVhxUi",
        "1zusIxNqJu8i4g6P6hJ2Qa","1ArnPmsv5NWRNUJNRIYc5K","5muS4lTclazxkfb0IbT95J","6xngCKQTKHOiSHLXuOcuOq","1a2iF9XymafjRk56q7oCxo",
        "5ubvP9oKmxLUVq506fgLhk","0upFohXrGxIIAjyaJmCkMU","2HHtWyy5CgaQbC7XSoOb0e","4hjuUelurEBKlqpJPJ77Iw","4BTz4WteGHSALrAsv36Llr",
        "60nZcImufyMA1MKQY3dcCH","7hN5TKSdRb56uytwIpcUES","2dEAao1ozL1u3uFKtqS6Hq",
    ];

    // Track numbers are 1-based, as in the playlist.
    private static string[] Tr(params int[] n) => n.Select(i => T[i - 1]).ToArray();

    private static readonly QuizRound[] BuiltinRounds =
    [
        new(1, "Vem är artisten?", "Skriv artisten eller bandet."),
        new(2, "Vad heter låten?", "Skriv låtens titel."),
        new(3, "Ingen sång", "Vilken film eller serie kommer musiken från?"),
        new(4, "Vem är detta?", "Artistens riktiga namn står i frågan. Vilket artistnamn har hen?"),
        new(5, "Vad har de gemensamt?", "Tre låtar per fråga. Vad har titlarna gemensamt?"),
        new(6, "Gäster & samples", "Gästartister, samplade låtar och en dissning."),
        new(7, "Johans favoriter", "Skriv artisten eller bandet."),
        new(8, "Var kommer de ifrån?", "Land, stad eller delstat."),
        new(9, "Final: film & covers", "Vilken film? Och vem gjorde originalet?"),
    ];

    private static readonly QuizQuestion[] BuiltinQuestions =
    [
        new(1, 1, "Artist / band", "The Police", ["police", "the police"], Tr(1)),
        new(2, 1, "Artist / band", "Wu-Tang Clan", ["wu tang clan", "wu tang", "wutang"], Tr(2)),
        new(3, 1, "Artist / band", "Hasse Andersson", ["hasse andersson", "hasse"], Tr(3)),
        new(4, 1, "Artist / band", "Young Thug", ["young thug"], Tr(4)),
        new(5, 1, "Artist / band", "Al Green", ["al green"], Tr(5)),
        new(6, 1, "Artist / band", "The Strokes", ["strokes", "the strokes"], Tr(6)),
        new(7, 1, "Artist / band", "Journey", ["journey"], Tr(7)),
        new(8, 1, "Artist / band", "Darin", ["darin"], Tr(8)),

        new(9, 2, "Låttitel", "Stereo Love", ["stereo love"], Tr(9)),
        new(10, 2, "Låttitel", "Kiss", ["kiss"], Tr(10)),
        new(11, 2, "Låttitel", "Rosa Parks", ["rosa parks"], Tr(11)),
        new(12, 2, "Låttitel", "Där jag hänger min hatt", ["dar jag hanger min hatt"], Tr(12)),
        new(13, 2, "Låttitel", "Sweet Emotion", ["sweet emotion"], Tr(13)),
        new(14, 2, "Låttitel", "Wouldn't It Be Nice", ["wouldnt it be nice", "would not it be nice"], Tr(14)),
        new(15, 2, "Låttitel", "SICKO MODE", ["sicko mode", "sickomode"], Tr(15)),

        new(16, 3, "Film / serie", "Indiana Jones", ["indiana jones", "jakten pa den forsvunna skatten", "raiders of the lost ark"], Tr(16)),
        new(17, 3, "Film / serie", "Hajen (Jaws)", ["hajen", "jaws"], Tr(17)),
        new(18, 3, "Film / serie", "Ensam hemma (Home Alone)", ["ensam hemma", "home alone"], Tr(18)),
        new(19, 3, "Film / serie", "Star Wars", ["star wars", "stjarnornas krig", "the phantom menace", "det morka hotet"], Tr(19)),
        new(20, 3, "Film / serie", "Batman", ["batman"], Tr(20)),
        new(21, 3, "Seriens skapare", "Matt Groening (The Simpsons)", ["matt groening", "groening"], Tr(21)),
        new(22, 3, "Film / serie", "Knight Rider", ["knight rider", "knightrider"], Tr(22)),
        new(23, 3, "Film / serie", "The Good, the Bad and the Ugly", ["the good the bad and the ugly", "good bad ugly", "den gode den onde den fule", "den gode den onde och den fule"], Tr(23)),

        new(24, 4, "Peter Gene Hernandez (B _ _ _ _ M _ _ _)", "Bruno Mars", ["bruno mars"], Tr(24)),
        new(25, 4, "Christopher George Latore Wallace (B _ _ _ _ _ _)", "Biggie (The Notorious B.I.G.)", ["biggie", "notorious big", "biggie smalls"], Tr(25)),
        new(26, 4, "George Ivan Morrison (V _ _ M _ _ _ _ _ _ _)", "Van Morrison", ["van morrison"], Tr(26)),
        new(27, 4, "David Robert Jones (D _ _ _ _ B _ _ _ _)", "David Bowie", ["david bowie", "bowie"], Tr(27)),
        new(28, 4, "Robert Rihmeek Williams (M _ _ _ M _ _ _)", "Meek Mill", ["meek mill"], Tr(28)),
        new(29, 4, "Bashar Barakah Jackson (P _ _ S _ _ _ _)", "Pop Smoke", ["pop smoke"], Tr(29)),
        new(30, 4, "Trevor George Smith Jr. (B _ _ _ _ R _ _ _ _ _)", "Busta Rhymes", ["busta rhymes", "busta"], Tr(30)),

        new(31, 5, "Tema", "Siffror / tal", ["siffror", "siffra", "tal", "nummer", "numbers", "number", "alder", "ar"], Tr(31, 32, 33)),
        new(32, 5, "Tema", "Telefon", ["telefon", "telefoner", "mobil", "ringa", "phone", "telephone"], Tr(34, 35, 36)),
        new(33, 5, "Tema", "Dans", ["dans", "dansa", "dance", "dancing", "dansar"], Tr(37, 38, 39)),
        new(34, 5, "Tema", "Djur", ["djur", "animals", "animal"], Tr(40, 41, 42)),

        new(35, 6, "Gästartist", "Migos", ["migos"], Tr(43)),
        new(36, 6, "Gästartist", "Kendrick Lamar", ["kendrick lamar", "kendrick"], Tr(44)),
        new(37, 6, "Gästartist", "De La Soul", ["de la soul"], Tr(45)),
        new(38, 6, "Låten som samplar den", "Ice Cube – It Was a Good Day", ["it was a good day", "good day", "ice cube"], Tr(46), Note: "Värden kan godkänna andra kända samplingar."),
        new(39, 6, "Låten som samplar den", "A Tribe Called Quest – Can I Kick It?", ["can i kick it", "tribe called quest", "a tribe called quest"], Tr(47)),
        new(40, 6, "Låten som samplar den", "Kanye West – Gold Digger", ["gold digger", "golddigger"], Tr(48)),
        new(41, 6, "Vem dissas? · Vem sjunger först?", "Taylor Swift · Rihanna", ["taylor swift", "rihanna"], Tr(49), Points: 2),

        new(42, 7, "Artist / band", "Whitney Houston", ["whitney houston", "whitney"], Tr(50)),
        new(43, 7, "Artist / band", "Snoop Dogg", ["snoop dogg", "snoop", "dr dre"], Tr(51)),
        new(44, 7, "Artist / band", "Queen", ["queen"], Tr(52)),
        new(45, 7, "Artist / band", "The Rolling Stones", ["rolling stones", "the rolling stones", "stones"], Tr(53)),
        new(46, 7, "Artist / band", "The Cure", ["the cure", "cure"], Tr(54)),
        new(47, 7, "Artist / band", "Funkadelic", ["funkadelic"], Tr(55)),
        new(48, 7, "Artist / band", "Deep Purple", ["deep purple"], Tr(56)),
        new(49, 7, "Artist / band", "Bob Dylan", ["bob dylan", "dylan"], Tr(57)),

        new(50, 8, "Land", "England / Storbritannien", ["england", "storbritannien", "uk", "united kingdom", "great britain", "london"], Tr(58)),
        new(51, 8, "Land", "Jamaica", ["jamaica", "jamaika"], Tr(59)),
        new(52, 8, "Land", "Australien", ["australien", "australia"], Tr(60)),
        new(53, 8, "Land", "Wales", ["wales"], Tr(61)),
        new(54, 8, "Stad", "Västerås", ["vasteras"], Tr(62)),
        new(55, 8, "Stad", "Luleå", ["lulea"], Tr(63)),
        new(56, 8, "Stad", "Malmö", ["malmo", "holma"], Tr(64)),
        new(57, 8, "Delstat", "Texas", ["texas"], Tr(65)),

        new(58, 9, "Film", "Saturday Night Fever", ["saturday night fever"], Tr(66)),
        new(59, 9, "Film", "The Fast and the Furious: Tokyo Drift", ["tokyo drift", "fast and furious", "fast furious", "the fast and the furious"], Tr(67)),
        new(60, 9, "Film", "Rocky III", ["rocky"], Tr(68)),
        new(61, 9, "Film", "Easy A", ["easy a"], Tr(69)),
        new(62, 9, "Film", "Training Day", ["training day"], Tr(70), Note: "Värden kan godkänna andra filmer där låten är med."),
        new(63, 9, "Film", "Dumma mej 2 (Despicable Me 2)", ["dumma mej", "despicable me"], Tr(71)),
        new(64, 9, "Originalartist", "Jay-Z", ["jay z", "jayz"], Tr(72)),
        new(65, 9, "Originalartist", "Chuck Berry", ["chuck berry"], Tr(73)),
    ];

    public const string BuiltinId = "musikquiz-10-12";

    public static readonly QuizDefinition Builtin = new(BuiltinId, "Musikquiz 10/12", "Johan Pahlbäck", BuiltinRounds, BuiltinQuestions, BuiltIn: true);

    /// <summary>The quiz that is being run. The app runs as one instance with one quiz night at a time, so this is shared.</summary>
    public static QuizDefinition Active { get; private set; } = Builtin;

    public static void Activate(QuizDefinition quiz) => Active = quiz;

    public static QuizRound[] Rounds => Active.Rounds;
    public static QuizQuestion[] Questions => Active.Questions;
    public static int MaxPoints => Questions.Sum(q => q.Points);

    /// <summary>Takes a Spotify track id out of a pasted link (open.spotify.com/track/..., spotify:track:...) or a bare id. Null if it is neither.</summary>
    public static string? ParseTrack(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(t, @"(?:track[/:])([A-Za-z0-9]{22})");
        if (m.Success) return m.Groups[1].Value;
        return System.Text.RegularExpressions.Regex.IsMatch(t, "^[A-Za-z0-9]{22}$") ? t : null;
    }

    /// <summary>
    /// Whether the typed answer counts: forgiving about case, accents, punctuation and small typos. With <paramref name="lenient"/> (dyslexia mode) it also forgives
    /// swapped and doubled letters, letters that sound alike, missing spaces and larger slips.
    /// </summary>
    public static bool IsCorrect(QuizQuestion q, string? typed, bool lenient = false)
    {
        var a = Normalize(typed);
        if (a.Length == 0) return false;
        foreach (var raw in q.Accepted)
        {
            var ok = Normalize(raw);
            if (a == ok) return true;
            if (ok.Length >= 4 && (a.Contains(ok) || (a.Length >= 4 && ok.Contains(a) && a.Length * 2 >= ok.Length))) return true;
            if (ok.Length >= 5 && Distance(a, ok) <= (ok.Length >= 10 ? 2 : 1)) return true;
            if (lenient && LenientMatch(a, ok)) return true;
        }
        return false;
    }

    private static bool LenientMatch(string typed, string accepted)
    {
        var a = Sound(typed);
        var b = Sound(accepted);
        if (a.Length < 2 || b.Length < 2) return a == b;
        if (a == b) return true;
        if (b.Length >= 5 && (a.Contains(b) || (a.Length >= 5 && b.Contains(a) && a.Length * 2 >= b.Length))) return true;
        if (b.Length < 3) return false;
        // vowels are the easiest to mix up: if the consonants are the same, the answer is understood
        var ca = Skeleton(a); var cb = Skeleton(b);
        if (cb.Length >= 4 && (ca == cb || ca.Contains(cb) || (ca.Length >= 4 && cb.Contains(ca) && ca.Length * 2 >= cb.Length))) return true;
        if (cb.Length >= 5 && Distance(ca, cb, transpositions: true) <= 1) return true;
        var allowed = b.Length switch { <= 7 => 1, <= 12 => 2, _ => 3 };
        return Distance(a, b, transpositions: true) <= allowed;
    }

    private static string Skeleton(string sound) => new(sound.Where(ch => "aeiouyåäö".IndexOf(ch) < 0).ToArray());

    /// <summary>A rough "how it sounds" key: no spaces, letters that sound alike merged, doubled letters collapsed, vowels that are easily mixed up merged.</summary>
    public static string Sound(string normalized)
    {
        var s = normalized.Replace(" ", "")
            .Replace("ph", "f").Replace("ck", "k").Replace("ch", "k").Replace("sch", "sj").Replace("sh", "sj").Replace("tj", "sj")
            .Replace("kj", "sj").Replace("th", "t").Replace("qu", "kv").Replace("x", "ks").Replace("w", "v").Replace("z", "s")
            .Replace("c", "k").Replace("q", "k").Replace("y", "i").Replace("ee", "i").Replace("ea", "i").Replace("oo", "u").Replace("ou", "u");
        var b = new StringBuilder(s.Length);
        foreach (var c in s) if (b.Length == 0 || b[^1] != c) b.Append(c);
        return b.ToString();
    }

    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) b.Append(c);
            else if (b.Length > 0 && b[^1] != ' ') b.Append(' ');
        }
        var r = b.ToString().Trim();
        return r.StartsWith("the ") ? r[4..] : r;
    }

    private static int Distance(string a, string b, bool transpositions = false)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (transpositions && i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
