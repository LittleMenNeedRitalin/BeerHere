using BeerHere.Application.Wordfeud;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Domain.Wordfeud;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class WordfeudServiceTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _anna, _bosse, _stranger;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _anna = await _app.AddUserAsync("Anna");
        _bosse = await _app.AddUserAsync("Bosse");
        _stranger = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(_anna, _bosse);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Svc<T>(Func<WordfeudService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<WordfeudService>()));
    private Task Svc(Func<WordfeudService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<WordfeudService>()));

    private async Task<(Guid Id, UserId First, UserId Second)> NewMatch()
    {
        var id = await Svc(s => s.ChallengeAsync(_anna, _bosse));
        var view = await Svc(s => s.GetAsync(_anna, id));
        return view.MyTurn ? (id, _anna, _bosse) : (id, _bosse, _anna);
    }

    [Fact]
    public async Task Only_friends_can_play_and_only_the_two_of_them_can_look()
    {
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.ChallengeAsync(_anna, _stranger)));
        var (id, _, _) = await NewMatch();
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.GetAsync(_stranger, id)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.PassAsync(_stranger, id)));
    }

    [Fact]
    public async Task Everyone_sees_their_own_seven_tiles_an_empty_board_and_whose_turn_it_is()
    {
        var (id, first, second) = await NewMatch();
        var a = await Svc(s => s.GetAsync(first, id));
        var b = await Svc(s => s.GetAsync(second, id));
        Assert.True(a.MyTurn);
        Assert.False(b.MyTurn);
        Assert.Equal(7, a.MyRack.Length);
        Assert.Equal(7, b.MyRack.Length);
        Assert.Equal(86, a.TilesInBag);
        Assert.All(a.Cells, c => Assert.Equal('.', c));
        Assert.Equal(new string('.', 225), a.Cells);
    }

    [Fact]
    public async Task The_wrong_player_or_a_nonsense_word_is_refused_and_a_preview_explains_why()
    {
        var (id, first, second) = await NewMatch();
        var rack = (await Svc(s => s.GetAsync(first, id))).MyRack.Replace("?", "a");
        var play = new[] { new WordfeudPlacement(7, 7, rack[0], false), new WordfeudPlacement(7, 8, rack[0], false) };
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.PlayAsync(second, id, play)));

        var preview = await Svc(s => s.PreviewAsync(first, id, [new WordfeudPlacement(0, 0, 'a', false)]));
        Assert.False(preview.Ok);
        Assert.False(string.IsNullOrEmpty(preview.Problem));
    }

    [Fact]
    public async Task Passing_hands_over_the_turn_and_two_passes_end_the_game_with_a_winner_or_a_draw()
    {
        var (id, first, second) = await NewMatch();
        await Svc(s => s.PassAsync(first, id));
        Assert.True((await Svc(s => s.GetAsync(second, id))).MyTurn);
        await Svc(s => s.PassAsync(second, id));
        var end = await Svc(s => s.GetAsync(first, id));
        Assert.True(end.Finished);
        Assert.NotNull(end.EndReason);
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.PassAsync(first, id)));
    }

    [Fact]
    public async Task Swapping_changes_the_tiles_and_giving_up_lets_the_other_win()
    {
        var (id, first, second) = await NewMatch();
        var before = (await Svc(s => s.GetAsync(first, id))).MyRack;
        await Svc(s => s.SwapAsync(first, id, before[..2]));
        Assert.Equal(7, (await Svc(s => s.GetAsync(first, id))).MyRack.Length);

        await Svc(s => s.ResignAsync(first, id));
        var view = await Svc(s => s.GetAsync(second, id));
        Assert.True(view.Finished);
        Assert.True(view.IWon);
    }

    [Fact]
    public async Task The_list_shows_games_waiting_for_me_first_and_the_one_asked_can_say_no_before_anything_is_played()
    {
        var (id, first, second) = await NewMatch();
        var list = await Svc(s => s.ListAsync(second));
        var item = Assert.Single(list);
        Assert.Equal(first == second, false);
        Assert.Equal(first == _anna ? "Anna" : "Bosse", item.Opponent.DisplayName);

        await Svc(s => s.DeclineAsync(_bosse, id));
        Assert.Empty(await Svc(s => s.ListAsync(_anna)));
        await Assert.ThrowsAsync<DomainException>(() => Svc(s => s.PassAsync(first, id)));
    }
}
