using BeerHere.Application.Pings;
using BeerHere.Application.Safety;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class PingGuestTests : IAsyncLifetime
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9];

    private TestApp _app = null!;
    private UserId _anna, _bosse, _cilla, _dina, _eva;   // Anna makes the ping; Bosse and Cilla are her friends; Dina and Eva are Bosse's friends only

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        (_anna, _bosse, _cilla, _dina, _eva) = (await _app.AddUserAsync("Anna"), await _app.AddUserAsync("Bosse"), await _app.AddUserAsync("Cilla"), await _app.AddUserAsync("Dina"), await _app.AddUserAsync("Eva"));
        await _app.BefriendAsync(_anna, _bosse);
        await _app.BefriendAsync(_anna, _cilla);
        await _app.BefriendAsync(_bosse, _dina);
        await _app.BefriendAsync(_bosse, _eva);
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> P<T>(Func<PingService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PingService>()));
    private Task P(Func<PingService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PingService>()));

    private async Task<PingId> PingAsync()
    {
        var id = await P(s => s.CreateAsync(_anna, new CreatePingCommand("Pelikan", null, _app.Clock.GetUtcNow().AddHours(2), null, PingAudience.Friends,
            VenueLatitude: 59.3140, VenueLongitude: 18.0720, VenueExternalId: "osm:node/1")));
        await P(s => s.RespondAsync(_bosse, id, ResponseKind.Going));
        return id;
    }

    private Task<IReadOnlyList<UserId>> Invite(UserId who, PingId ping, params UserId[] friends) =>
        P(s => s.InviteMoreAsync(who, ping, friends.Select(f => f.Value).ToList()));

    [Fact]
    public async Task Someone_on_the_ping_can_bring_friends_who_then_see_it_and_get_a_notification()
    {
        var ping = await PingAsync();
        Assert.Empty(await P(s => s.GetFeedAsync(_dina)));                         // she is not Anna's friend

        var added = await Invite(_bosse, ping, _dina, _eva);

        Assert.Equal(2, added.Count);
        foreach (var guest in new[] { _dina, _eva })
        {
            var seen = Assert.Single(await P(s => s.GetFeedAsync(guest)));
            Assert.Equal("Pelikan", seen.VenueName);
            Assert.Contains(await _app.InboxAsync(guest), n => n.Title.Contains("Bosse tog med dig"));
        }

        await P(s => s.RespondAsync(_dina, ping, ResponseKind.Going));   // and she can answer
        var view = Assert.Single(await P(s => s.GetFeedAsync(_anna)));
        Assert.Contains("Dina", view.GoingNames);
        Assert.Contains("Eva", view.GuestNames!);
        Assert.True(view.CanInvite);                                                // Anna can bring more too
    }

    [Fact]
    public async Task Only_people_on_the_ping_can_bring_friends_and_only_their_own_friends()
    {
        var ping = await PingAsync();

        await Assert.ThrowsAsync<DomainException>(() => Invite(_cilla, ping, _dina));   // Cilla has not said she is coming
        await Assert.ThrowsAsync<DomainException>(() => Invite(_bosse, ping, _cilla));  // Cilla is not Bosse's friend
        await Assert.ThrowsAsync<DomainException>(() => P(s => s.InviteMoreAsync(_bosse, ping, [])));

        Assert.False(Assert.Single(await P(s => s.GetFeedAsync(_cilla))).CanInvite);
    }

    [Fact]
    public async Task Someone_who_has_blocked_the_creator_is_left_out_without_a_word_and_nobody_is_added_twice()
    {
        var ping = await PingAsync();
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(_dina, _anna));

        var added = await Invite(_bosse, ping, _dina, _eva);
        Assert.Equal([_eva], added);
        Assert.Empty(await P(s => s.GetFeedAsync(_dina)));

        Assert.Empty(await Invite(_bosse, ping, _eva));                                 // already on it
    }

    [Fact]
    public async Task Everyone_who_is_on_the_ping_gets_the_memory_also_those_added_who_never_answered()
    {
        var ping = await PingAsync();
        await Invite(_bosse, ping, _dina, _eva);
        await P(s => s.RespondAsync(_dina, ping, ResponseKind.Maybe));
        // Cilla was pinged as Anna's friend but never answered, and Eva was brought along and never answered either

        _app.Clock.Advance(TimeSpan.FromHours(2));
        await _app.RunAsync(sp => sp.GetRequiredService<StampService>().CheckInAsync(_bosse, ping, Jpeg));
        var stampId = (await _app.RunAsync(sp => sp.GetRequiredService<BeerHere.Domain.Badges.IBarStampRepository>().ListForUserAsync(_bosse))).Single().Id;

        foreach (var who in new[] { _anna, _dina, _eva })
        {
            var memory = Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(who)));
            Assert.Equal((stampId, "Bosse"), (memory.StampId, memory.By));
            Assert.NotNull(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetPhotoAsync(who, stampId)));
        }

        // a friend of Anna who was pinged but never answered, and was not brought along by name, is not part of the evening
        Assert.Empty(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(_cilla)));
    }
}
