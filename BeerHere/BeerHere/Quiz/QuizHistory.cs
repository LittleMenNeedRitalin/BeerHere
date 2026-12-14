using System.Text.Json;

namespace BeerHere.Quiz;

public sealed record NightResult(string Team, int Score, int Rank);

/// <summary>One finished quiz night: where, which quiz, when, and how it ended.</summary>
public sealed record QuizNight(Guid Id, DateTimeOffset At, string QuizTitle, string VenueId, string VenueName, int Questions, int MaxPoints, List<NightResult> Results);

/// <summary>The finished nights, kept in <c>Quiz:HistoryFile</c> (in Docker /data/quiz-history.json). A night is written when the host finishes the quiz and replaced if it is finished again.</summary>
public sealed class QuizHistory
{
    private readonly Lock gate = new();
    private readonly List<QuizNight> nights = [];
    private readonly string? file;
    private readonly Microsoft.Extensions.Logging.ILogger<QuizHistory>? logger;

    public QuizHistory(Microsoft.Extensions.Configuration.IConfiguration? configuration = null, Microsoft.Extensions.Logging.ILogger<QuizHistory>? logger = null)
    {
        this.logger = logger;
        file = configuration?["Quiz:HistoryFile"] is { Length: > 0 } path ? path : configuration is null ? null : Path.Combine(AppContext.BaseDirectory, "App_Data", "quiz-history.json");
        Load();
    }

    public IReadOnlyList<QuizNight> All() { lock (gate) return nights.OrderByDescending(n => n.At).ToList(); }

    public void Record(QuizNight night)
    {
        lock (gate)
        {
            nights.RemoveAll(n => n.Id == night.Id);
            nights.Add(night);
        }
        Persist();
    }

    public void Delete(Guid id) { lock (gate) nights.RemoveAll(n => n.Id == id); Persist(); }

    /// <summary>The season table: for every team name, the nights played, wins and the points over all nights (optionally one venue only).</summary>
    public IReadOnlyList<(string Team, int Nights, int Wins, int Points)> Table(string? venueId = null)
    {
        List<QuizNight> list;
        lock (gate) list = nights.Where(n => venueId is null || n.VenueId == venueId).ToList();
        return list.SelectMany(n => n.Results.Select(r => (n, r)))
            .GroupBy(x => x.r.Team, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.First().r.Team, g.Count(), g.Count(x => x.r.Rank == 1), g.Sum(x => x.r.Score)))
            .OrderByDescending(t => t.Item4).ThenByDescending(t => t.Item3).ThenBy(t => t.Team, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void Persist()
    {
        if (file is null) return;
        try
        {
            List<QuizNight> copy;
            lock (gate) copy = nights.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(copy));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not save the quiz history"); }
    }

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try { lock (gate) nights.AddRange(JsonSerializer.Deserialize<List<QuizNight>>(File.ReadAllText(file)) ?? []); }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not read the quiz history"); }
    }
}
