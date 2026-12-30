using BeerHere.Domain.Lingo;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Lingo;

/// <summary>One chapter on one day at one level, as the page needs it.</summary>
public sealed record LingoChapterView(DateOnly Date, LingoKind Kind, int Level, int SolvedMask, int Hints, bool GaveUp, IReadOnlyDictionary<string, string> Notes, bool Completed);

/// <summary>Everything saved for a person, and the streak: days in a row when all three chapters were completed.</summary>
public sealed record LingoOverview(IReadOnlyList<LingoChapterView> Chapters, int Streak, int BestStreak, int ChaptersDone, int ExpertDone);

/// <summary>Keeps a person's progress in the daily language puzzle. The server marks the answers itself, so progress cannot be made up.</summary>
public sealed class LingoService(ILingoProgressRepository progress, IUnitOfWork unitOfWork, TimeProvider clock, LingoAccessService access)
{
    public const int DaysBack = 14;

    public async Task<LingoOverview> GetAsync(UserId me, CancellationToken ct = default)
    {
        await RequireAccessAsync(me, ct);
        var rows = await progress.ListForAsync(me, ct);
        var today = LingoGenerator.Today(clock.GetUtcNow());

        var (streak, best) = LingoStats.Streaks(LingoStats.FullDays(rows), today);

        return new LingoOverview(
            rows.Where(r => r.Date >= today.AddDays(-DaysBack)).Select(View).ToList(),
            streak, best,
            rows.Count(r => r.Completed),
            rows.Count(r => r.Completed && r.Level > 5));
    }

    /// <summary>
    /// Saves the answers a person has given. Each answer is checked here against the day's puzzle; only the ones that are right count as solved.
    /// </summary>
    public async Task<LingoChapterView> SaveAsync(UserId me, DateOnly date, LingoKind kind, int level, IReadOnlyList<string?> answers, int hints, bool gaveUp,
        IReadOnlyDictionary<string, string> notes, CancellationToken ct = default)
    {
        await RequireAccessAsync(me, ct);
        var today = LingoGenerator.Today(clock.GetUtcNow());
        if (date > today || date < today.AddDays(-DaysBack)) throw new DomainException("Det pusslet går inte att spara längre.");
        if (level < 1 || level > LingoGenerator.Levels) throw new DomainException("Nivån finns inte.");
        if (!Enum.IsDefined(kind)) throw new DomainException("Kapitlet finns inte.");

        var puzzle = LingoGenerator.For(date, level, kind);
        var solved = 0;
        for (var i = 0; i < Math.Min(answers.Count, puzzle.Tasks.Count); i++)
            if (puzzle.Check(i, answers[i])) solved |= 1 << i;

        var row = await progress.GetAsync(me, date, kind, level, ct);
        if (row is null)
        {
            row = LingoProgress.Create(me, date, kind, level, clock.GetUtcNow());
            await progress.AddAsync(row, ct);
        }
        row.Record(solved, puzzle.Tasks.Count, hints, gaveUp, notes, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return View(row);
    }

    private async Task RequireAccessAsync(UserId me, CancellationToken ct)
    {
        if (!await access.HasAccessAsync(me, ct)) throw new DomainException("Det här spelet är inte öppet för dig.");
    }

    private static LingoChapterView View(LingoProgress r) => new(r.Date, r.Kind, r.Level, r.SolvedMask, r.Hints, r.GaveUp, r.Notes(), r.Completed);
}
