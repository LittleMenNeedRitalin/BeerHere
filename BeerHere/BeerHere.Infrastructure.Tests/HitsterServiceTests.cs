using BeerHere.Application.Hitster;
using BeerHere.Domain.Hitster;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class HitsterServiceTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _anna, _bosse, _cilla, _stranger;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _anna = await _app.AddUserAsync("Anna");
        _bosse = await _app.AddUserAsync("Bosse");
        _cilla = await _app.AddUserAsync("Cilla");
        _stranger = await _app.AddUserAsync("Stina");
        await _app.BefriendAsync(_anna, _bosse);
        await _app.BefriendAsync(_anna, _cilla);
        await _app.RunAsync(async sp =>
        {
            (await sp.GetRequiredService<IUserRepository>().GetAsync(_anna))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Hitster<T>(Func<HitsterService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<HitsterService>()));
    private Task Hitster(Func<HitsterService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<HitsterService>()));
    private Task Library(Func<HitsterLibraryService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<HitsterLibraryService>()));

    private async Task<Guid> StartedGame()
    {
        var id = await Hitster(s => s.CreateAsync(_anna, [_bosse, _cilla]));
        await Hitster(s => s.JoinAsync(_bosse, id));
        await Hitster(s => s.JoinAsync(_cilla, id));
        await Hitster(s => s.StartAsync(_anna, id, includeUnlinked: true));
        return id;
    }

    private UserId Who(HitsterTableView v, int seat) => v.Seats[seat].User.Id;

    [Fact]
    public async Task Only_friends_can_be_asked_and_only_the_asked_can_answer()
    {
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.CreateAsync(_anna, [_stranger])));
        var id = await Hitster(s => s.CreateAsync(_anna, [_bosse]));
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.JoinAsync(_cilla, id)));
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.GetAsync(_stranger, id)));
        await Hitster(s => s.JoinAsync(_bosse, id));
        Assert.True((await Hitster(s => s.GetAsync(_bosse, id))).IJoined);
    }

    [Fact]
    public async Task Only_the_host_starts_and_a_game_with_too_few_linked_songs_says_so()
    {
        var id = await Hitster(s => s.CreateAsync(_anna, [_bosse]));
        await Hitster(s => s.JoinAsync(_bosse, id));
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.StartAsync(_bosse, id, true)));
        var ex = await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.StartAsync(_anna, id, includeUnlinked: false)));
        Assert.Contains("länk", ex.Message);
        await Hitster(s => s.StartAsync(_anna, id, includeUnlinked: true));
        var view = await Hitster(s => s.GetAsync(_anna, id));
        Assert.Equal(HitsterPhase.Place, view.Phase);
        Assert.Equal(2, view.Seats.Count);
        Assert.All(view.Seats, s => { Assert.Equal(3, s.Tokens); Assert.Single(s.Timeline); });
    }

    [Fact]
    public async Task Only_the_one_who_plays_the_music_gets_to_know_the_song_before_it_is_shown()
    {
        var id = await StartedGame();
        var asHost = await Hitster(s => s.GetAsync(_anna, id));
        Assert.True(asHost.IAmDj);
        Assert.NotNull(asHost.DjTrack);
        Assert.False(string.IsNullOrWhiteSpace(asHost.DjTrack!.SearchFor));      // no links yet: the host searches by hand
        Assert.Null((await Hitster(s => s.GetAsync(_bosse, id))).DjTrack);
        Assert.Null((await Hitster(s => s.GetAsync(_cilla, id))).DjTrack);

        await Hitster(s => s.TakeMusicAsync(_bosse, id));
        Assert.Null((await Hitster(s => s.GetAsync(_anna, id))).DjTrack);
        Assert.NotNull((await Hitster(s => s.GetAsync(_bosse, id))).DjTrack);
    }

    [Fact]
    public async Task A_whole_turn_can_be_played_and_only_the_player_on_turn_can_place()
    {
        var id = await StartedGame();
        var v = await Hitster(s => s.GetAsync(_anna, id));
        var turn = Who(v, v.TurnSeat);
        var other = new[] { _anna, _bosse, _cilla }.First(u => u != turn);
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.PlaceAsync(other, id, 0, null, null)));
        Assert.True((await Hitster(s => s.GetAsync(turn, id))).CanPlace);
        Assert.False((await Hitster(s => s.GetAsync(other, id))).CanPlace);

        await Hitster(s => s.PlaceAsync(turn, id, 0, null, null));
        v = await Hitster(s => s.GetAsync(turn, id));
        Assert.Equal(HitsterPhase.Challenge, v.Phase);
        foreach (var u in new[] { _anna, _bosse, _cilla }.Where(u => u != turn)) await Hitster(s => s.PassAsync(u, id));
        v = await Hitster(s => s.GetAsync(turn, id));
        Assert.Equal(HitsterPhase.Reveal, v.Phase);
        Assert.NotNull(v.Last);
        Assert.InRange(v.Last!.Song.Year, 1950, 2025);

        var before = v.TurnSeat;
        await Hitster(s => s.NextAsync(other, id));
        v = await Hitster(s => s.GetAsync(turn, id));
        Assert.Equal((before + 1) % 3, v.TurnSeat);
        Assert.Equal(HitsterPhase.Place, v.Phase);
    }

    [Fact]
    public async Task Cancelling_closes_the_game_and_nobody_can_move_in_it()
    {
        var id = await StartedGame();
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.CancelAsync(_bosse, id)));
        await Hitster(s => s.CancelAsync(_anna, id));
        await Assert.ThrowsAsync<DomainException>(() => Hitster(s => s.SkipAsync(_anna, id)));
        Assert.Empty(await Hitster(s => s.ListAsync(_anna)));
    }

    [Fact]
    public async Task Only_the_owner_can_add_links_and_songs_and_a_linked_song_can_be_played_from_the_player()
    {
        var song = HitsterCatalog.All[0];
        await Assert.ThrowsAsync<DomainException>(() => Library(s => s.SetLinkAsync(_bosse, song.Key, "spotify:track:4PTG3Z6ehGkBFwjybzWkR8")));
        await Assert.ThrowsAsync<DomainException>(() => Library(s => s.SetLinkAsync(_anna, song.Key, "https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M")));
        await Library(s => s.SetLinkAsync(_anna, song.Key, "https://open.spotify.com/track/4PTG3Z6ehGkBFwjybzWkR8?si=x"));
        await Library(s => s.AddOwnAsync(_anna, "Min Artist", "Min Låt", 2001, "spotify:track:4PTG3Z6ehGkBFwjybzWkR9"));
        await Assert.ThrowsAsync<DomainException>(() => Library(s => s.AddOwnAsync(_anna, "Min Artist", "Fel år", 1700, null)));

        var rows = await _app.RunAsync(sp => sp.GetRequiredService<HitsterLibraryService>().ListAsync(_anna));
        Assert.Equal("4PTG3Z6ehGkBFwjybzWkR8", rows.Single(r => r.Key == song.Key).SpotifyId);
        Assert.Contains(rows, r => r.Custom && r.Title == "Min Låt" && r.Year == 2001);
        Assert.Equal(HitsterCatalog.All.Count + 1, rows.Count);

        // the link is gone when it is emptied
        await Library(s => s.SetLinkAsync(_anna, song.Key, ""));
        rows = await _app.RunAsync(sp => sp.GetRequiredService<HitsterLibraryService>().ListAsync(_anna));
        Assert.Null(rows.Single(r => r.Key == song.Key).SpotifyId);

        var own = rows.Single(r => r.Custom);
        await Library(s => s.RemoveOwnAsync(_anna, own.Key));
        Assert.Equal(HitsterCatalog.All.Count, (await _app.RunAsync(sp => sp.GetRequiredService<HitsterLibraryService>().ListAsync(_anna))).Count);
    }
}
