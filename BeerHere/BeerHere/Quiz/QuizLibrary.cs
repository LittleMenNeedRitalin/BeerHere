using System.Text.Json;

namespace BeerHere.Quiz;

/// <summary>
/// The quizzes that can be run: the built-in "Musikquiz 10/12" and the ones made in the app. The made ones are kept in a JSON file
/// (<c>Quiz:LibraryFile</c>, in Docker next to the state file in /data) so they survive restarts and new versions.
/// </summary>
public sealed class QuizLibrary
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, QuizDefinition> custom = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? file;
    private readonly Microsoft.Extensions.Logging.ILogger<QuizLibrary>? logger;

    public QuizLibrary(Microsoft.Extensions.Configuration.IConfiguration? configuration = null, Microsoft.Extensions.Logging.ILogger<QuizLibrary>? logger = null)
    {
        this.logger = logger;
        file = configuration?["Quiz:LibraryFile"] is { Length: > 0 } path ? path : configuration is null ? null : Path.Combine(AppContext.BaseDirectory, "App_Data", "quizzes.json");
        Load();
    }

    public IReadOnlyList<QuizDefinition> All()
    {
        lock (gate) return [QuizData.Builtin, .. custom.Values.OrderBy(q => q.Title, StringComparer.OrdinalIgnoreCase)];
    }

    public QuizDefinition? Get(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (id == QuizData.BuiltinId) return QuizData.Builtin;
        lock (gate) return custom.GetValueOrDefault(id);
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>Saves a made quiz after tidying it: rounds numbered 1.., questions numbered 1.. in order, every question in an existing round.</summary>
    public QuizDefinition Save(QuizDefinition quiz)
    {
        if (quiz.Id == QuizData.BuiltinId) throw new InvalidOperationException("Det inbyggda quizet kan inte ändras. Kopiera det först.");
        var tidy = Tidy(quiz);
        lock (gate) custom[tidy.Id] = tidy;
        Persist();
        return tidy;
    }

    public void Delete(string id)
    {
        lock (gate) custom.Remove(id);
        Persist();
    }

    public static QuizDefinition Tidy(QuizDefinition quiz)
    {
        var title = string.IsNullOrWhiteSpace(quiz.Title) ? "Nytt quiz" : quiz.Title.Trim();
        if (title.Length > 80) title = title[..80];
        var rounds = quiz.Rounds.Select((r, i) => (Old: r.Number, Round: new QuizRound(i + 1, Clip(r.Title, 80, $"Runda {i + 1}"), Clip(r.Help, 200, "")))).ToList();
        if (rounds.Count == 0) rounds.Add((1, new QuizRound(1, "Runda 1", "")));
        var map = rounds.ToDictionary(r => r.Old, r => r.Round.Number);
        var questions = quiz.Questions.Select((q, i) =>
        {
            var tracks = q.Tracks.Select(QuizData.ParseTrack).Where(t => t is not null).Select(t => t!).ToArray();
            var answer = Clip(q.Answer, 120, "");
            var accepted = q.Accepted.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (accepted.Length == 0 && answer.Length > 0) accepted = [answer];
            return new QuizQuestion(i + 1, map.GetValueOrDefault(q.Round, 1), Clip(q.Ask, 160, ""), answer, accepted, tracks, Math.Clamp(q.Points, 0, 10),
                string.IsNullOrWhiteSpace(q.Note) ? null : Clip(q.Note, 200, ""), string.IsNullOrWhiteSpace(q.Hint) ? null : Clip(q.Hint, 160, ""), Math.Clamp(q.Start, 0, 3600));
        }).ToArray();
        return quiz with { Title = title, Rounds = rounds.Select(r => r.Round).ToArray(), Questions = questions, BuiltIn = false };
    }

    private static string Clip(string? s, int max, string fallback)
    {
        var t = s?.Trim() ?? "";
        if (t.Length == 0) return fallback;
        return t.Length > max ? t[..max] : t;
    }

    private void Persist()
    {
        if (file is null) return;
        try
        {
            List<QuizDefinition> list;
            lock (gate) list = custom.Values.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(list));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not save the quizzes"); }
    }

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try
        {
            var list = JsonSerializer.Deserialize<List<QuizDefinition>>(File.ReadAllText(file)) ?? [];
            lock (gate) foreach (var q in list) if (q.Id != QuizData.BuiltinId && q.Questions.Length > 0) custom[q.Id] = q;
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not read the saved quizzes"); }
    }
}
