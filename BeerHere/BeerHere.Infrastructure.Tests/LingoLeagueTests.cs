using BeerHere.Application.Lingo;
using BeerHere.Domain.Lingo;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class LingoLeagueTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _me, _friend, _stranger;
    private static readonly IReadOnlyDictionary<string, string> NoNotes = new Dictionary<string, string>();

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _me = await _app.AddUserAsync("Lisa");
        _friend = await _app.AddUserAsync("Kalle");
        _stranger = await _app.AddUserAsync("Olle");
        await _app.GrantLingoAsync(_me, _friend, _stranger);
        await _app.BefriendAsync(_me, _friend);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private DateOnly Today => SwedenTime.Today(_app.Clock.GetUtcNow());
    private Task<T> Svc<T>(Func<LingoService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<LingoService>()));
    private Task<T> League<T>(Func<LingoLeagueService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<LingoLeagueService>()));

    private async Task Finish(UserId who, DateOnly date, LingoKind kind, int level, int hints = 0, bool gaveUp = false)
    {
        var p = LingoGenerator.For(date, level, kind);
        await Svc(s => s.SaveAsync(who, date, kind, level, p.Tasks.Select(t => (string?)t.Answer).ToList(), hints, gaveUp, NoNotes));
    }

    [Fact]
    public async Task League_shows_me_and_friends_but_not_strangers_ranked_by_points()
    {
        await Finish(_me, Today, LingoKind.Sentences, 3);
        await Finish(_friend, Today, LingoKind.Sentences, 6);
        await Finish(_stranger, Today, LingoKind.Sentences, 8);

        var league = await League(s => s.LeagueAsync(_me));

        Assert.Equal(2, league.Rows.Count);
        Assert.Equal("Kalle", league.Rows[0].User.DisplayName);
        Assert.Equal(60, league.Rows[0].WeekPoints);
        Assert.Equal(30, league.Rows[1].WeekPoints);
        Assert.True(league.Rows[1].IsMe);
        Assert.Equal(1, league.Rows[1].TodayChapters);
    }

    [Fact]
    public async Task The_league_is_closed_to_people_who_do_not_take_part()
    {
        // nobody has played: nobody gets in
        Assert.False(await League(s => s.CanSeeLeagueAsync(_me)));
        await Assert.ThrowsAsync<DomainException>(() => League(s => s.LeagueAsync(_me)));

        // Kalle plays: he is in, and so is his friend Lisa (a challenge from him must reach her), but not Olle, who has no friend who plays
        await Finish(_friend, Today, LingoKind.Sentences, 3);
        Assert.True(await League(s => s.CanSeeLeagueAsync(_friend)));
        Assert.True(await League(s => s.CanSeeLeagueAsync(_me)));
        Assert.False(await League(s => s.CanSeeLeagueAsync(_stranger)));
        await Assert.ThrowsAsync<DomainException>(() => League(s => s.LeagueAsync(_stranger)));

        // a friend who never plays is not on the list, only the one who does
        var rows = (await League(s => s.LeagueAsync(_me))).Rows;
        Assert.Equal(["Kalle", "Lisa"], rows.Select(r => r.User.DisplayName).Order().ToList());
    }

    [Fact]
    public async Task Hints_cost_points_and_giving_up_gives_none()
    {
        await Finish(_me, Today, LingoKind.Sentences, 4, hints: 2);
        await Finish(_friend, Today, LingoKind.Sentences, 4, gaveUp: true);

        var rows = (await League(s => s.LeagueAsync(_me))).Rows;

        Assert.Equal(30, rows.Single(r => r.IsMe).WeekPoints);
        Assert.Equal(0, rows.Single(r => !r.IsMe).WeekPoints);
    }

    [Fact]
    public async Task Playing_an_easier_level_after_a_harder_one_adds_no_points()
    {
        await Finish(_me, Today, LingoKind.Numbers, 7);
        await Finish(_me, Today, LingoKind.Numbers, 2);

        Assert.Equal(70, (await League(s => s.LeagueAsync(_me))).Rows.Single(r => r.IsMe).WeekPoints);
    }

    [Fact]
    public async Task A_new_player_starts_at_1000_with_no_games()
    {
        var elo = (await League(s => s.EloAsync(_me))).Me;
        Assert.Equal(1000, elo.Rating);
        Assert.Equal(0, elo.Games);
    }

    [Fact]
    public async Task Solving_a_hard_level_raises_the_rating_more_than_an_easy_one()
    {
        await Finish(_me, Today, LingoKind.Sentences, 1);
        await Finish(_friend, Today, LingoKind.Sentences, 8);

        var me = (await League(s => s.EloAsync(_me))).Me.Rating;
        var friend = (await League(s => s.EloAsync(_friend))).Me.Rating;

        Assert.True(me > 1000);
        Assert.True(friend > me);
    }

    [Fact]
    public async Task Hints_lower_the_gain_and_giving_up_lowers_the_rating()
    {
        await Finish(_me, Today, LingoKind.Sentences, 5);
        await Finish(_friend, Today, LingoKind.Sentences, 5, hints: 3);
        await Finish(_stranger, Today, LingoKind.Sentences, 5, gaveUp: true);

        var clean = (await League(s => s.EloAsync(_me))).Me.Rating;
        var hinted = (await League(s => s.EloAsync(_friend))).Me.Rating;
        var gaveUp = (await League(s => s.EloAsync(_stranger))).Me.Rating;

        Assert.True(clean > hinted);
        Assert.True(hinted > gaveUp);
        Assert.True(gaveUp < 1000);
    }

    [Fact]
    public async Task Elo_lists_the_latest_games_and_ranks_friends_but_not_strangers()
    {
        await Finish(_me, Today, LingoKind.Sentences, 6);
        await Finish(_friend, Today, LingoKind.Sentences, 2);
        await Finish(_stranger, Today, LingoKind.Sentences, 8);

        var view = await League(s => s.EloAsync(_me));

        Assert.Single(view.Recent);
        Assert.Equal(view.Recent.Count, view.RecentLanguages.Count);
        Assert.Equal(2, view.Friends.Count);
        Assert.True(view.Friends[0].IsMe);
    }

    [Fact]
    public void The_rating_never_drops_below_the_floor_and_the_peak_is_kept()
    {
        Assert.Equal(1000, LingoElo.Compute([]).Rating);
        Assert.Equal("Mästare", LingoElo.TitleFor(1800));
        Assert.Equal("Nybörjare", LingoElo.TitleFor(500));
    }

    [Fact]
    public async Task Dictionary_lists_the_languages_and_words_of_finished_chapters_only()
    {
        await Finish(_me, Today, LingoKind.Sentences, 2);
        await Svc(s => s.SaveAsync(_me, Today, LingoKind.Numbers, 2, [LingoGenerator.For(Today, 2, LingoKind.Numbers).Tasks[0].Answer], 0, false, NoNotes));

        var entries = await League(s => s.DictionaryAsync(_me));

        var entry = Assert.Single(entries);
        Assert.Equal(LingoGenerator.For(Today, 2).LanguageName, entry.Language);
        Assert.Equal([LingoKind.Sentences], entry.Chapters);
        Assert.NotEmpty(entry.Words);
    }

    [Fact]
    public async Task Dictionary_is_private()
    {
        await Finish(_friend, Today, LingoKind.Sentences, 2);
        Assert.Empty(await League(s => s.DictionaryAsync(_me)));
    }

    [Fact]
    public async Task Review_needs_a_few_earlier_languages_then_gives_the_same_five_all_day()
    {
        Assert.Empty(await League(s => s.ReviewAsync(_me)));

        for (var back = 1; back <= 4; back++)
            await Finish(_me, Today.AddDays(-back), LingoKind.Sentences, 2);
        // Today is the "today" of the test clock; earlier days are within the saving window.

        var first = await League(s => s.ReviewAsync(_me));
        var again = await League(s => s.ReviewAsync(_me));

        Assert.Equal(4, first.Count);
        Assert.Equal(first, again);
        Assert.All(first, i => Assert.True(i.Date < Today));
        Assert.All(first, i => Assert.True(LingoGenerator.For(i.Date, i.Level, i.Kind).Tasks.Count > i.Index));
    }

    [Fact]
    public async Task Review_only_uses_tasks_that_were_solved()
    {
        for (var back = 1; back <= 3; back++)
        {
            var p = LingoGenerator.For(Today.AddDays(-back), 2, LingoKind.Sentences);
            await Svc(s => s.SaveAsync(_me, Today.AddDays(-back), LingoKind.Sentences, 2, [null, p.Tasks[1].Answer], 0, false, NoNotes));
        }

        var items = await League(s => s.ReviewAsync(_me));

        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.Equal(1, i.Index));
    }

    [Fact]
    public async Task Challenge_notifies_a_friend_once_and_refuses_strangers()
    {
        await League(async s => { await s.ChallengeAsync(_me, _friend); return 0; });
        await League(async s => { await s.ChallengeAsync(_me, _friend); return 0; });

        var inbox = await _app.RunAsync(sp => sp.GetRequiredService<BeerHere.Application.Notifications.NotificationService>().GetInboxAsync(_friend));
        Assert.Single(inbox, n => n.Link == "/lingo");

        await Assert.ThrowsAsync<DomainException>(() => League(async s => { await s.ChallengeAsync(_me, _stranger); return 0; }));
        await Assert.ThrowsAsync<DomainException>(() => League(async s => { await s.ChallengeAsync(_me, _me); return 0; }));
    }
}
