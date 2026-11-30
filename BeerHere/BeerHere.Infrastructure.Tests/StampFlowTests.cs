using BeerHere.Application.Pings;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Badges;
using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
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
                VenueLatitude: 59.3140, VenueLongitude: 18.0720, VenueExternalId: "osm:node/1")));
        foreach (var user in going)
            await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(user, id, ResponseKind.Going));
        return id;
    }

    private Task Prompts() => _app.RunAsync(sp => sp.GetRequiredService<StampService>().SendCheckInPromptsAsync(_app.Clock.GetUtcNow()));

    private Task CheckIn(Domain.Users.UserId user, PingId ping) =>
        _app.RunAsync(sp => sp.GetRequiredService<StampService>().CheckInAsync(user, ping));

    private Task<IReadOnlyList<BarStamp>> StampsOf(Domain.Users.UserId user) =>
        _app.RunAsync(sp => sp.GetRequiredService<IBarStampRepository>().ListForUserAsync(user));

    private async Task<(Domain.Users.UserId Anna, Domain.Users.UserId Bosse, PingId Ping)> AnnaAndBosseGoingAsync()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        return (anna, bosse, await PingAtBarAsync(anna, bosse));
    }

    [Fact]
    public async Task Everyone_going_gets_a_check_in_reminder_once_when_the_ping_starts()
    {
        var (anna, bosse, _) = await AnnaAndBosseGoingAsync();
        await _app.RunAsync(sp => sp.GetRequiredService<Application.Profile.ProfileService>().SavePushSubscriptionAsync(bosse, "https://push.example/bosse", "k", "a"));

        await Prompts();                                     // not started yet
        Assert.DoesNotContain(await _app.InboxAsync(bosse), n => n.Title.Contains("checka in"));

        _app.Clock.Advance(TimeSpan.FromHours(2));
        await Prompts();
        await Prompts();                                     // running every minute must not remind twice

        foreach (var who in new[] { anna, bosse })
            Assert.Single(await _app.InboxAsync(who), n => n.Title.Contains("checka in") && n.Link.StartsWith("/checkin?ping="));
        Assert.Contains(_app.Push.Sent, p => p.Payload.Url.StartsWith("/checkin?ping="));   // tapping the push checks in
    }

    [Fact]
    public async Task Checking_in_near_the_bar_gives_a_stamp_and_a_badge_once_per_day()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));

        await CheckIn(bosse, ping);

        Assert.Single(await StampsOf(bosse));
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Title.Contains("First Sip"));
        Assert.Empty(await StampsOf(anna));                  // only the one who checked in

        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping));   // not twice
    }

    [Fact]
    public async Task Check_in_is_only_open_around_the_start_and_only_for_those_taking_part()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        var cia = await _app.AddUserAsync("Cia");

        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping));    // two hours early
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await Assert.ThrowsAsync<DomainException>(() => CheckIn(cia, ping));      // not going
        Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetCheckInsAsync(anna)));

        _app.Clock.Advance(TimeSpan.FromHours(4));
        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping));    // too late
    }

    [Fact]
    public async Task Nobody_checks_in_at_a_bar_alone()
    {
        var anna = await _app.AddUserAsync("Anna");
        var ping = await PingAtBarAsync(anna);               // nobody answered
        _app.Clock.Advance(TimeSpan.FromHours(2));

        await Prompts();
        Assert.DoesNotContain(await _app.InboxAsync(anna), n => n.Title.Contains("checka in"));
        await Assert.ThrowsAsync<DomainException>(() => CheckIn(anna, ping));
    }

    [Fact]
    public async Task Only_friends_can_see_a_collectors_profile()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp =>
            sp.GetRequiredService<StampService>().GetProfileAsync(bosse, anna)));
    }

    [Fact]
    public void Level_and_badges_follow_the_stamps()
    {
        var stats = new CollectorStats(Stamps: 6, DistinctBars: 5, MostVisitsOneBar: 2, InvitedFriends: 0);

        Assert.Equal(85, stats.Points);                       // 60 + 25
        Assert.Equal("Törstig", BadgeCatalog.LevelFor(stats.Points).Name);
        Assert.Contains(BadgeCatalog.Evaluate(stats), b => b.Key == "explorer" && b.Earned);
        Assert.DoesNotContain(BadgeCatalog.Evaluate(stats), b => b.Key == "regular" && b.Earned);
    }
}
