namespace BeerHere.Domain.Lingo;

/// <summary>One numbered sentence in the made-up language, with its Swedish translation.</summary>
public sealed record LingoExample(string Foreign, string Swedish);

/// <summary>One question: translate the <see cref="Prompt"/> into the made-up language (<see cref="ToForeign"/>) or into Swedish.</summary>
public sealed record LingoTask(string Prompt, bool ToForeign, string Answer, IReadOnlyList<string>? Choices = null);

/// <summary>The sort of puzzle: sentences in a language, the numbers of a language, or a made-up writing system.</summary>
public enum LingoKind { Sentences, Numbers, Script }

/// <summary>A word of the made-up language and what it means.</summary>
public sealed record LingoWord(string Foreign, string Swedish);

/// <summary>
/// The day's linguistics puzzle, in the spirit of the Swedish Linguistics Olympiad (Lingolympiaden): a language you have never seen,
/// a handful of sentences with translations, and a few new sentences to work out. Everything needed to solve it is in the examples.
/// </summary>
public sealed record LingoPuzzle(
    DateOnly Date,
    int Level,
    string LanguageName,
    string Intro,
    IReadOnlyList<LingoExample> Examples,
    IReadOnlyList<LingoTask> Tasks,
    IReadOnlyList<string> Hints,
    IReadOnlyList<string> Rules,
    IReadOnlyList<LingoWord> Words,
    LingoKind Kind = LingoKind.Sentences,
    bool IsMath = false)
{
    public string ExamplesTitle => Kind switch { LingoKind.Numbers => "Så räknar de", LingoKind.Script => "Så skriver de", _ => "Så skriver de" };
    public string WordsTitle => Kind == LingoKind.Script ? "Alla tecken" : "Ordlista";

    /// <summary>The line above a task: what you are asked to do.</summary>
    public string DirectionLabel(LingoTask task) => Kind switch
    {
        LingoKind.Numbers => IsMath ? "Räkna ut, med " + LanguageName + "s ord" : task.ToForeign ? "Skriv med " + LanguageName + "s ord" : "Skriv med siffror",
        LingoKind.Script => task.Choices is not null ? "Vilket är rätt tecken?" : "Läs det",
        _ => task.ToForeign ? "Till " + LanguageName : "Till svenska",
    };

    public string Placeholder(LingoTask task) => Kind switch
    {
        LingoKind.Numbers => IsMath ? "Skriv svaret med orden" : task.ToForeign ? "Skriv orden" : "Skriv talet",
        LingoKind.Script => "Skriv med bokstäver",
        _ => task.ToForeign ? "Skriv på " + LanguageName : "Skriv på svenska",
    };

    /// <summary>How close a typed answer is, without giving it away: how many words (or, for a single word, letters) are right in the right place.</summary>
    public (int Right, int Total, bool Letters) Match(int index, string? typed)
    {
        var task = Tasks[index];
        var swedish = Kind == LingoKind.Sentences && !task.ToForeign;
        var want = Normalize(task.Answer, swedish).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var got = Normalize(typed ?? "", swedish).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (want.Length > 1) return (want.Where((w, i) => i < got.Length && got[i] == w).Count(), want.Length, false);
        var a = want.Length == 1 ? want[0] : "";
        var b = got.Length > 0 ? string.Concat(got) : "";
        return (a.Where((ch, i) => i < b.Length && b[i] == ch).Count(), a.Length, true);
    }

    /// <summary>Is <paramref name="typed"/> a correct answer to task <paramref name="index"/>? Forgiving about case, punctuation, spacing and, in Swedish, about "en"/"ett" and å/ä/ö.</summary>
    public bool Check(int index, string? typed)
    {
        if (index < 0 || index >= Tasks.Count || string.IsNullOrWhiteSpace(typed)) return false;
        var task = Tasks[index];
        if (task.Choices is not null) return typed == task.Answer;
        var swedish = Kind == LingoKind.Sentences && !task.ToForeign;
        return Normalize(typed, swedish) == Normalize(task.Answer, swedish);
    }

    public static string Normalize(string text, bool swedish)
    {
        var chars = new List<char>(text.Length);
        foreach (var raw in text.ToLowerInvariant())
        {
            var c = raw;
            if (swedish) c = c switch { 'å' => 'a', 'ä' => 'a', 'ö' => 'o', 'é' => 'e', _ => c };
            chars.Add(char.IsLetterOrDigit(c) ? c : ' ');
        }
        var words = new string(chars.ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (swedish) words = words.Where(w => w is not ("en" or "ett")).ToArray();
        return string.Join(' ', words);
    }
}
