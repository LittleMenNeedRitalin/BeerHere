using BeerHere.Application.Trivia;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Trivia;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class TriviaServiceTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _host, _friend, _stranger;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _host = await _app.AddUserAsync("Lisa");
        _friend = await _app.AddUserAsync("Kalle");
        _stranger = await _app.AddUserAsync("Olle");
        await _app.BefriendAsync(_host, _friend);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Svc<T>(Func<TriviaService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<TriviaService>()));
    private Task Svc(Func<TriviaService, Task> f) => _app.RunAsync(async sp => { await f(sp.GetRequiredService<TriviaService>()); return 0; });

    private async Task<Guid> StartedTable()
    {
        var id = await Svc(s => s.CreateAsync(_host, [_friend]));
        await Svc(s => s.JoinAsync(_friend, id));
        await Svc(s => s.StartAsync(_host, id));
        return id;
    }

    private UserId WhoseTurn(TriviaTableView v) => v.Seats[v.Turn].User.Id;

    /// <summary>The right answer lives only on the server; the test reads it from the saved game.</summary>
    private Task<int> CorrectIndex(Guid id) => _app.RunAsync(async sp => (await sp.GetRequiredService<ITriviaTableRepository>().GetAsync(id))!.Game().CorrectIndex);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public async Task The_host_picks_the_difficulty_before_the_game_starts(int level)
    {
        var id = await Svc(s => s.CreateAsync(_host, [_friend]));
        await Svc(s => s.JoinAsync(_friend, id));
        await Svc(s => s.StartAsync(_host, id, level));
        Assert.Equal(level, (await Svc(s => s.GetAsync(_friend, id))).Level);
    }

    [Fact]
    public async Task Only_friends_can_be_invited()
    {
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.CreateAsync(_host, [_stranger])));
    }

    [Fact]
    public async Task The_lobby_starts_only_for_the_host_with_enough_players()
    {
        var id = await Svc(s => s.CreateAsync(_host, [_friend]));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.StartAsync(_host, id)));      // nobody has joined
        await Svc(s => s.JoinAsync(_friend, id));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.StartAsync(_friend, id)));    // not the host
        await Svc(s => s.StartAsync(_host, id));

        var view = await Svc(s => s.GetAsync(_friend, id));
        Assert.Equal(TriviaTableStatus.Playing, view.Status);
        Assert.Equal(2, view.Seats.Count);
        Assert.Equal(TriviaPhase.Roll, view.Phase);
    }

    [Fact]
    public async Task A_stranger_cannot_look_at_or_play_at_the_table()
    {
        var id = await StartedTable();
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.GetAsync(_stranger, id)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.RollAsync(_stranger, id)));
    }

    [Fact]
    public async Task Only_the_player_whose_turn_it_is_can_roll()
    {
        var id = await StartedTable();
        var v = await Svc(s => s.GetAsync(_host, id));
        var other = WhoseTurn(v) == _host ? _friend : _host;
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.RollAsync(other, id)));
        await Svc(s => s.RollAsync(WhoseTurn(v), id));
        Assert.Equal(TriviaPhase.Move, (await Svc(s => s.GetAsync(other, id))).Phase);
    }

    [Fact]
    public async Task The_question_view_never_contains_the_right_answer_until_it_is_answered()
    {
        var id = await StartedTable();
        for (var i = 0; i < 20; i++)
        {
            var v = await Svc(s => s.GetAsync(_host, id));
            var me = WhoseTurn(v);
            if (v.Phase == TriviaPhase.Roll) { await Svc(s => s.RollAsync(me, id)); continue; }
            if (v.Phase == TriviaPhase.Move) { await Svc(s => s.StepAsync(me, id, true)); continue; }
            Assert.NotNull(v.Question);
            Assert.Equal(4, v.Question!.Options.Count);
            var right = await CorrectIndex(id);
            await Svc(s => s.AnswerAsync(me, id, right));
            var after = await Svc(s => s.GetAsync(_friend, id));
            Assert.True(after.Last!.WasRight);
            Assert.Equal(v.Question.Options[right], after.Last.Right);
            return;
        }
        Assert.Fail("never reached a question");
    }

    [Fact]
    public async Task A_wrong_answer_passes_the_turn_to_the_other_player()
    {
        var id = await StartedTable();
        for (var i = 0; i < 20; i++)
        {
            var v = await Svc(s => s.GetAsync(_host, id));
            var me = WhoseTurn(v);
            if (v.Phase == TriviaPhase.Roll) { await Svc(s => s.RollAsync(me, id)); continue; }
            if (v.Phase == TriviaPhase.Move) { await Svc(s => s.StepAsync(me, id, true)); continue; }
            var wrong = (await CorrectIndex(id) + 1) % 4;
            await Svc(s => s.AnswerAsync(me, id, wrong));
            var after = await Svc(s => s.GetAsync(_host, id));
            Assert.NotEqual(me, WhoseTurn(after));
            Assert.False(after.Last!.WasRight);
            return;
        }
        Assert.Fail("never reached a question");
    }

    [Fact]
    public async Task Cancelling_closes_the_table_and_it_disappears_from_the_list()
    {
        var id = await Svc(s => s.CreateAsync(_host, [_friend]));
        Assert.Single(await Svc(s => s.ListAsync(_friend)));
        await Svc(s => s.CancelAsync(_host, id));
        Assert.Empty(await Svc(s => s.ListAsync(_friend)));
    }
}
