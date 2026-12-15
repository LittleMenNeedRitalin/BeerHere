namespace BeerHere.Domain.Lingo;

/// <summary>One numbered sentence in the made-up language, with its Swedish translation.</summary>
public sealed record LingoExample(string Foreign, string Swedish);

/// <summary>One question: translate the <see cref="Prompt"/> into the made-up language (<see cref="ToForeign"/>) or into Swedish.</summary>
public sealed record LingoTask(string Prompt, bool ToForeign, string Answer);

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
    IReadOnlyList<LingoWord> Words)
{
    /// <summary>Is <paramref name="typed"/> a correct answer to task <paramref name="index"/>? Forgiving about case, punctuation, spacing and, in Swedish, about "en"/"ett" and å/ä/ö.</summary>
    public bool Check(int index, string? typed)
    {
        if (index < 0 || index >= Tasks.Count || string.IsNullOrWhiteSpace(typed)) return false;
        var task = Tasks[index];
        return Normalize(typed, swedish: !task.ToForeign) == Normalize(task.Answer, swedish: !task.ToForeign);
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
