using BeerHere.Domain.Users;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// What one person has done on one chapter of one day's puzzle at one difficulty: which tasks are solved, how many hints were used, whether they gave up,
/// and the notes they wrote. Solved tasks only ever grow, so coming back never loses a task.
/// </summary>
public sealed class LingoProgress
{
    /// <summary>The most tasks a chapter may have. A chapter has five to seven, so a mask never says by itself whether it is complete: <see cref="CompletedAt"/> does.</summary>
    public const int MaxTasks = 12;
    public const int MaxNotes = 40;
    public const int NoteMaxLength = 40;

    private LingoProgress() { }

    public Guid Id { get; private set; }
    public UserId UserId { get; private set; }
    public DateOnly Date { get; private set; }
    public LingoKind Kind { get; private set; }
    public int Level { get; private set; }
    /// <summary>Bit i is set when task i is solved.</summary>
    public int SolvedMask { get; private set; }
    public int Hints { get; private set; }
    public bool GaveUp { get; private set; }
    /// <summary>The person's own guesses, as JSON: {"kibu":"fem"}.</summary>
    public string NotesJson { get; private set; } = "{}";
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public bool Completed => CompletedAt is not null;
    public int SolvedCount => System.Numerics.BitOperations.PopCount((uint)SolvedMask);

    public static LingoProgress Create(UserId user, DateOnly date, LingoKind kind, int level, DateTimeOffset now) =>
        new() { Id = Guid.NewGuid(), UserId = user, Date = date, Kind = kind, Level = level, UpdatedAt = now };

    /// <summary>Records more progress. Nothing already solved is ever taken back, and the hint count only goes up.</summary>
    public void Record(int newlySolvedMask, int taskCount, int hints, bool gaveUp, IReadOnlyDictionary<string, string> notes, DateTimeOffset now)
    {
        var all = (1 << Math.Clamp(taskCount, 1, MaxTasks)) - 1;
        SolvedMask |= newlySolvedMask & all;
        Hints = Math.Clamp(Math.Max(Hints, hints), 0, 3);
        GaveUp |= gaveUp;
        var clean = notes.Where(n => !string.IsNullOrWhiteSpace(n.Key) && !string.IsNullOrWhiteSpace(n.Value))
            .Take(MaxNotes)
            .ToDictionary(n => n.Key.Trim()[..Math.Min(n.Key.Trim().Length, NoteMaxLength)], n => n.Value.Trim()[..Math.Min(n.Value.Trim().Length, NoteMaxLength)]);
        NotesJson = System.Text.Json.JsonSerializer.Serialize(clean);
        UpdatedAt = now;
        if ((SolvedMask & all) == all) CompletedAt ??= now;
    }

    public IReadOnlyDictionary<string, string> Notes()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(NotesJson) ?? []; }
        catch (System.Text.Json.JsonException) { return new Dictionary<string, string>(); }
    }
}

public interface ILingoProgressRepository
{
    Task<IReadOnlyList<LingoProgress>> ListForAsync(UserId user, CancellationToken ct = default);
    Task<IReadOnlyList<LingoProgress>> ListForManyAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
    Task<LingoProgress?> GetAsync(UserId user, DateOnly date, LingoKind kind, int level, CancellationToken ct = default);
    Task AddAsync(LingoProgress progress, CancellationToken ct = default);
}
