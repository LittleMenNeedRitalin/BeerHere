using BeerHere.Application.Pings;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Badges;
using BeerHere.Domain.Pings;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure.Tests;

public class StampFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<PingId> PingAtBarAsync(Domain.Users.UserId creator, params Domain.Users.UserId[] going)
    {
        var id = await _app.RunAsync(sp => sp.GetRequiredService<PingService>().CreateAsync(creator,
            new CreatePingCommand("Pelikan", null, _app.Clock.GetUtcNow().AddHours(2), null, PingAudience.Friends,
                VenueExternalId: "osm:node/1")));
        foreach (var user in going)
            await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(user, id, ResponseKind.Going));
        return id;
    }

    private Task AwardAsync() => _app.RunAsync(sp =>
        sp.GetRequiredService<StampService>().AwardForStartedPingsAsync(_app.Clock.GetUtcNow()));

    private Task<IReadOnlyList<BarStamp>> StampsOf(Domain.Users.UserId user) =>
        _app.RunAsync(sp => sp.GetRequiredService<IBarStampRepository>().ListForUserAsync(user));

    [Fact]
    public async Task Everyone_who_was_in_gets_a_stamp_once_the_ping_has_started()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        await PingAtBarAsync(anna, bosse);

        await AwardAsync();                                  // not started yet
        Assert.Empty(await StampsOf(anna));

        _app.Clock.Advance(TimeSpan.FromHours(3));
        await AwardAsync();
        await AwardAsync();                                  // running again must not duplicate

        Assert.Single(await StampsOf(anna));
        Assert.Single(await StampsOf(bosse));
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title.Contains("Första stämpeln"));
    }

    [Fact]
    public async Task Nobody_stamps_a_bar_alone()
    {
        var anna = await _app.AddUserAsync("Anna");
        await PingAtBarAsync(anna);

        _app.Clock.Advance(TimeSpan.FromHours(3));
        await AwardAsync();

        Assert.Empty(await StampsOf(anna));
    }

    [Fact]
    public async Task Only_friends_can_see_a_collectors_profile()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        await Assert.ThrowsAsync<Domain.SharedKernel.DomainException>(() => _app.RunAsync(sp =>
            sp.GetRequiredService<StampService>().GetProfileAsync(bosse, anna)));
    }

    [Fact]
    public void Level_and_badges_follow_the_stamps()
    {
        var stats = new CollectorStats(Stamps: 6, DistinctBars: 5, MostVisitsOneBar: 2, InvitedFriends: 0, IsSuperAdmin: false);

        Assert.Equal(85, stats.Points);                       // 60 + 25
        Assert.Equal("Törstig", BadgeCatalog.LevelFor(stats.Points).Name);
        Assert.Contains(BadgeCatalog.Evaluate(stats), b => b.Key == "explorer" && b.Earned);
        Assert.DoesNotContain(BadgeCatalog.Evaluate(stats), b => b.Key == "regular" && b.Earned);
    }
}
