using BeerHere.Application.Lingo;
using BeerHere.Domain.Lingo;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class LingoProgressTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _me, _other;
    private static readonly IReadOnlyDictionary<string, string> NoNotes = new Dictionary<string, string>();

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _me = await _app.AddUserAsync("Lisa");
        _other = await _app.AddUserAsync("Kalle");
        await _app.GrantLingoAsync(_me, _other);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private DateOnly Today => SwedenTime.Today(_app.Clock.GetUtcNow());
    private Task<T> Svc<T>(Func<LingoService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<LingoService>()));

    private static string?[] RightAll(LingoPuzzle p) => p.Tasks.Select(t => (string?)t.Answer).ToArray();

    private static string?[] Right(LingoPuzzle p, params int[] tasks) => p.Tasks.Select((t, i) => tasks.Contains(i) ? t.Answer : null).ToArray();

    [Fact]
    public async Task Solved_tasks_are_remembered_when_you_come_back()
    {
        var p = LingoGenerator.For(Today, 2, LingoKind.Numbers);
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Numbers, 2, Right(p, 0, 2), 1, false, new Dictionary<string, string> { ["abc"] = "fem" }));

        var overview = await Svc(s => s.GetAsync(_me));
        var row = Assert.Single(overview.Chapters);
        Assert.Equal(0b00101, row.SolvedMask);
        Assert.Equal(1, row.Hints);
        Assert.False(row.Completed);
        Assert.Equal("fem", row.Notes["abc"]);
    }

    [Fact]
    public async Task A_chapter_is_complete_only_when_every_one_of_its_tasks_is_solved()
    {
        _app.Clock.Advance(new DateTimeOffset(LingoGenerator.NewTasksFrom.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(1)) - _app.Clock.GetUtcNow());   // a day with the longer chapters
        var p = LingoGenerator.For(Today, 3, LingoKind.Sentences);
        Assert.True(p.Tasks.Count > 5);
        var allButLast = await Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 3, Right(p, Enumerable.Range(0, p.Tasks.Count - 1).ToArray()), 0, false, NoNotes));
        Assert.False(allButLast.Completed);

        var all = await Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 3, Right(p, Enumerable.Range(0, p.Tasks.Count).ToArray()), 0, false, NoNotes));
        Assert.True(all.Completed);
        Assert.Equal((1 << p.Tasks.Count) - 1, all.SolvedMask);
    }

    [Fact]
    public async Task Only_right_answers_count_so_progress_cannot_be_made_up()
    {
        var p = LingoGenerator.For(Today, 1, LingoKind.Sentences);
        var wrong = p.Tasks.Select(_ => (string?)"kuplo").ToArray();
        var view = await Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 1, wrong, 0, false, NoNotes));
        Assert.Equal(0, view.SolvedMask);
        Assert.False(view.Completed);
    }

    [Fact]
    public async Task Nothing_solved_is_ever_taken_back_and_hints_only_go_up()
    {
        var p = LingoGenerator.For(Today, 3, LingoKind.Script);
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Script, 3, Right(p, 0, 1), 2, false, NoNotes));
        var view = await Svc(s => s.SaveAsync(_me, Today, LingoKind.Script, 3, Right(p, 4), 0, false, NoNotes));
        Assert.Equal(0b10011, view.SolvedMask);
        Assert.Equal(2, view.Hints);
    }

    [Fact]
    public async Task Each_level_and_chapter_is_saved_on_its_own()
    {
        var a = LingoGenerator.For(Today, 2, LingoKind.Numbers);
        var b = LingoGenerator.For(Today, 3, LingoKind.Numbers);
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Numbers, 2, Right(a, 0), 0, false, NoNotes));
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Numbers, 3, Right(b, 1, 2), 0, false, NoNotes));
        var overview = await Svc(s => s.GetAsync(_me));
        Assert.Equal(2, overview.Chapters.Count);
        Assert.Equal(1, overview.Chapters.Single(c => c.Level == 2).SolvedMask);
        Assert.Equal(0b110, overview.Chapters.Single(c => c.Level == 3).SolvedMask);
    }

    [Fact]
    public async Task Other_people_do_not_see_your_progress()
    {
        var p = LingoGenerator.For(Today, 1, LingoKind.Sentences);
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 1, RightAll(p), 0, false, NoNotes));
        Assert.Empty((await Svc(s => s.GetAsync(_other))).Chapters);
        Assert.Equal(1, (await Svc(s => s.GetAsync(_me))).ChaptersDone);
    }

    [Fact]
    public async Task The_streak_counts_days_in_a_row_with_all_three_chapters_done()
    {
        async Task FullDay(DateOnly d)
        {
            foreach (var kind in new[] { LingoKind.Sentences, LingoKind.Numbers, LingoKind.Script })
            {
                var p = LingoGenerator.For(d, 1, kind);
                await Svc(s => s.SaveAsync(_me, d, kind, 1, RightAll(p), 0, false, NoNotes));
            }
        }
        await FullDay(Today);
        await FullDay(Today.AddDays(-1));
        // two days ago only two chapters: the streak stops there
        var q = LingoGenerator.For(Today.AddDays(-2), 1, LingoKind.Numbers);
        await Svc(s => s.SaveAsync(_me, Today.AddDays(-2), LingoKind.Numbers, 1, RightAll(q), 0, false, NoNotes));

        var o = await Svc(s => s.GetAsync(_me));
        Assert.Equal(2, o.Streak);
        Assert.Equal(2, o.BestStreak);
    }

    [Fact]
    public async Task The_streak_survives_until_the_day_is_over()
    {
        foreach (var kind in new[] { LingoKind.Sentences, LingoKind.Numbers, LingoKind.Script })
        {
            var d = Today.AddDays(-1);
            var p = LingoGenerator.For(d, 1, kind);
            await Svc(s => s.SaveAsync(_me, d, kind, 1, RightAll(p), 0, false, NoNotes));
        }
        Assert.Equal(1, (await Svc(s => s.GetAsync(_me))).Streak);      // nothing done today yet, yesterday still counts
        _app.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, (await Svc(s => s.GetAsync(_me))).Streak);      // a whole day went by without finishing
    }

    [Fact]
    public async Task Old_and_future_days_and_unknown_levels_are_refused()
    {
        var p = LingoGenerator.For(Today, 1, LingoKind.Sentences);
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.SaveAsync(_me, Today.AddDays(1), LingoKind.Sentences, 1, Right(p, 0), 0, false, NoNotes)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.SaveAsync(_me, Today.AddDays(-30), LingoKind.Sentences, 1, Right(p, 0), 0, false, NoNotes)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 0, Right(p, 0), 0, false, NoNotes)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, LingoGenerator.Levels + 1, Right(p, 0), 0, false, NoNotes)));
    }

    [Fact]
    public async Task Notes_are_trimmed_and_capped()
    {
        var p = LingoGenerator.For(Today, 1, LingoKind.Sentences);
        var notes = Enumerable.Range(0, 80).ToDictionary(i => "w" + i, i => new string('x', 100));
        var view = await Svc(s => s.SaveAsync(_me, Today, LingoKind.Sentences, 1, Right(p), 0, false, notes));
        Assert.Equal(LingoProgress.MaxNotes, view.Notes.Count);
        Assert.All(view.Notes.Values, v => Assert.Equal(LingoProgress.NoteMaxLength, v.Length));
    }
}
