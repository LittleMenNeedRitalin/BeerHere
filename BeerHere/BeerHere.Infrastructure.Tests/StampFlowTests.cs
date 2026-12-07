using BeerHere.Application.Pings;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Badges;
using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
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

    /// <summary>A tiny stand-in for a camera photo: it only has to look like a JPEG.</summary>
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9];

    private Task CheckIn(Domain.Users.UserId user, PingId ping, byte[]? photo = null) =>
        _app.RunAsync(sp => sp.GetRequiredService<StampService>().CheckInAsync(user, ping, photo ?? Jpeg));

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
    public async Task A_check_in_is_told_to_the_friends_who_were_not_there_only_if_the_person_allows_it()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        var cilla = await _app.AddUserAsync("Cilla");
        var dan = await _app.AddUserAsync("Dan");
        await _app.BefriendAsync(bosse, cilla);
        await _app.BefriendAsync(bosse, dan);
        _app.Clock.Advance(TimeSpan.FromHours(2));

        await CheckIn(anna, ping);                                   // Bosse has not said yes, and Anna is the one checking in
        Assert.DoesNotContain(await _app.InboxAsync(cilla), n => n.Kind == Domain.Notifications.NotificationKind.FriendAtBar);

        await _app.RunAsync(sp => sp.GetRequiredService<Application.Notifications.NotificationService>()
            .SetPreferencesAsync(bosse, Domain.Notifications.NotificationCategory.None, null, null, true));
        await CheckIn(bosse, ping);

        var told = Assert.Single(await _app.InboxAsync(cilla), n => n.Kind == Domain.Notifications.NotificationKind.FriendAtBar);
        Assert.Contains("Bosse är på Pelikan", told.Title);
        Assert.Single(await _app.InboxAsync(dan), n => n.Kind == Domain.Notifications.NotificationKind.FriendAtBar);
        Assert.DoesNotContain(await _app.InboxAsync(anna), n => n.Kind == Domain.Notifications.NotificationKind.FriendAtBar);   // she was at the ping
    }

    [Fact]
    public async Task Checking_in_near_the_bar_gives_a_stamp_and_elo_once_per_day()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));

        await CheckIn(bosse, ping);

        Assert.Single(await StampsOf(bosse));
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Title.Contains("+50 elo"));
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
    public async Task A_camera_photo_is_required_and_must_be_a_jpeg()
    {
        var (_, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));

        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping, []));                                  // no photo
        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping, "not an image"u8.ToArray()));          // not a JPEG
        await Assert.ThrowsAsync<DomainException>(() => CheckIn(bosse, ping, new byte[StampPhoto.MaxBytes + 1]));   // far too big
        Assert.Empty(await StampsOf(bosse));

        await CheckIn(bosse, ping);
        Assert.Single(await StampsOf(bosse));
    }

    [Fact]
    public async Task The_photo_is_seen_by_the_people_at_the_ping_and_nobody_else()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        var cia = await _app.AddUserAsync("Cia");
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(bosse, ping);

        var stampId = (await StampsOf(bosse)).Single().Id;
        Task<StampPhoto?> Photo(Domain.Users.UserId viewer) => _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetPhotoAsync(viewer, stampId));

        Assert.NotNull(await Photo(bosse));    // the one who took it
        Assert.NotNull(await Photo(anna));     // someone else at the same ping
        Assert.Null(await Photo(cia));         // a stranger to that evening

        // the check-in list shows the evening's photos to the participants
        var option = Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetCheckInsAsync(anna)));
        Assert.Contains(option.Photos!, p => p.StampId == stampId && p.Name == "Bosse");
    }

    [Fact]
    public async Task A_memory_is_kept_for_everyone_who_was_on_the_ping_not_only_the_one_who_took_it()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        var cilla = await _app.AddUserAsync("Cilla");
        var utanför = await _app.AddUserAsync("Utanför");
        await _app.BefriendAsync(anna, cilla);
        await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(cilla, ping, ResponseKind.Going));
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(bosse, ping);

        var stampId = (await StampsOf(bosse)).Single().Id;
        var bosses = Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(bosse)));
        Assert.Equal(stampId, bosses.StampId);
        Assert.Null(bosses.By);                                                     // his own

        // Anna and Cilla were there and did not check in themselves: they get it too, with Bosse's name on it
        foreach (var who in new[] { anna, cilla })
        {
            var memory = Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(who)));
            Assert.Equal((stampId, "Bosse"), (memory.StampId, memory.By));
            Assert.NotNull(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetPhotoAsync(who, stampId)));   // and may open the picture
        }

        // someone who was not on the ping gets nothing
        Assert.Empty(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(utanför)));
    }

    [Fact]
    public async Task A_memory_from_someone_who_is_blocked_is_left_out()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(bosse, ping);
        await _app.RunAsync(sp => sp.GetRequiredService<Application.Safety.SafetyService>().BlockAsync(anna, bosse));

        Assert.Empty(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetMemoriesAsync(anna)));
    }

    [Fact]
    public async Task More_friends_on_the_ping_gives_more_elo_for_the_check_in_up_to_a_limit()
    {
        var pair = await _app.AddUserAsync("Par");
        var partner = await _app.AddUserAsync("Partner");
        await _app.BefriendAsync(pair, partner);
        var smallPing = await PingAtBarAsync(pair, partner);

        var anna = await _app.AddUserAsync("Anna");
        var crowd = new List<Domain.Users.UserId>();
        for (var i = 0; i < 8; i++) { var f = await _app.AddUserAsync("Vän" + i); await _app.BefriendAsync(anna, f); crowd.Add(f); }
        var bigPing = await PingAtBarAsync(anna, crowd.ToArray());

        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(pair, smallPing);     // two on the ping
        await CheckIn(anna, bigPing);       // nine on the ping

        async Task<CollectorStats> StatsOf(Domain.Users.UserId u) =>
            Ranking.StatsFrom(await StampsOf(u), 0);
        var (small, big) = (await StatsOf(pair), await StatsOf(anna));

        // a stamp each at one new bar; Anna's check-in had 7 friends beyond the first two, but only 6 count
        Assert.Equal((0, CollectorStats.MaxGroupExtras), (small.GroupExtras, big.GroupExtras));
        Assert.Equal(CollectorStats.GroupPoints * CollectorStats.MaxGroupExtras, big.Points - small.Points);
        Assert.Contains(big.Parts(_app.Clock.GetUtcNow()), p => p.Label == "Fler på pingen" && p.Elo == CollectorStats.GroupPoints * CollectorStats.MaxGroupExtras * Ranking.RatingPerPoint);
    }

    [Fact]
    public async Task A_short_film_can_be_used_instead_of_a_photo()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));

        byte[] webm = [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81, 0x01];
        byte[] mp4 = [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0x00, 0x00];

        await CheckIn(bosse, ping, webm);
        await CheckIn(anna, ping, mp4);

        var stamps = new[] { (await StampsOf(bosse)).Single().Id, (await StampsOf(anna)).Single().Id };
        var kinds = await _app.RunAsync(sp => sp.GetRequiredService<IStampPhotoRepository>().ContentTypesAsync(stamps));
        Assert.Equal("video/webm", kinds[stamps[0]]);
        Assert.Equal("video/mp4", kinds[stamps[1]]);

        var option = Assert.Single(await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetCheckInsAsync(anna)));
        Assert.All(option.Photos!, p => Assert.True(p.IsVideo));
    }

    [Fact]
    public void Size_limits_differ_for_photos_and_films()
    {
        var user = Domain.Users.UserId.New();
        var now = DateTimeOffset.UtcNow;
        byte[] Padded(byte[] header, int size) { var d = new byte[size]; header.CopyTo(d, 0); return d; }
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        byte[] webm = [0x1A, 0x45, 0xDF, 0xA3];

        Assert.NotNull(StampPhoto.Create(Guid.NewGuid(), user, Guid.NewGuid(), Padded(webm, StampPhoto.MaxPhotoBytes + 10), now));   // a film may be bigger than a photo
        Assert.Throws<DomainException>(() => StampPhoto.Create(Guid.NewGuid(), user, Guid.NewGuid(), Padded(jpeg, StampPhoto.MaxPhotoBytes + 1), now));
        Assert.Throws<DomainException>(() => StampPhoto.Create(Guid.NewGuid(), user, Guid.NewGuid(), Padded(webm, StampPhoto.MaxVideoBytes + 1), now));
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
    public void Rating_and_rank_follow_the_stamps()
    {
        var stats = new CollectorStats(Stamps: 10, DistinctBars: 5, InvitedFriends: 0);

        Assert.Equal(175, stats.Points);                      // 100 + 75
        Assert.Equal(1150, stats.RatingAt(DateTimeOffset.UtcNow));                     // 800 + 175 * 2
        Assert.Equal("Törstig", Ranking.RankFor(stats.RatingAt(DateTimeOffset.UtcNow)).Name);
        Assert.Equal("Sista", Ranking.NextRank(stats.RatingAt(DateTimeOffset.UtcNow))!.Name);
    }

    [Fact]
    public async Task Being_active_gives_elo_even_without_checking_in()
    {
        var (anna, bosse, _) = await AnnaAndBosseGoingAsync();   // friends, and Anna has made a ping

        var summaries = await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetSummariesAsync(anna, [anna, bosse]));

        Assert.True(summaries[anna].Rating > Ranking.StartRating);   // a ping and a friend
        Assert.True(summaries[anna].Rating > summaries[bosse].Rating - 1);
        Assert.True(summaries[bosse].Rating > Ranking.StartRating);  // a friend, and said "Going"
    }

    [Fact]
    public void Everyday_activity_is_capped_so_it_cannot_be_farmed()
    {
        var spam = new CollectorStats(0, 0, 0, new ActivityCounts(MessagesSent: 100_000));
        var cap = new CollectorStats(0, 0, 0, new ActivityCounts(MessagesSent: 100));

        Assert.Equal(cap.EarnedElo, spam.EarnedElo);
    }

    [Fact]
    public void Being_away_costs_elo_but_never_more_than_half_of_what_was_earned()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var stats = new CollectorStats(10, 5, 0, LastStampAt: now.AddDays(-10));   // 100 + 75 points = 350 elo earned

        Assert.Equal(0, stats.DecayAt(now));                                       // inside the grace period
        Assert.Equal(0, new CollectorStats(10, 5, 0, LastStampAt: now.AddDays(-21)).DecayAt(now));

        var away = new CollectorStats(10, 5, 0, LastStampAt: now.AddDays(-49));    // four weeks past the grace
        Assert.InRange(away.DecayAt(now), 90, 112);
        Assert.True(away.RatingAt(now) < stats.RatingAt(now));

        var gone = new CollectorStats(10, 5, 0, LastStampAt: now.AddYears(-3));
        Assert.Equal(gone.EarnedElo / 2, gone.DecayAt(now));                       // the floor
        Assert.Contains(gone.Parts(now), p => p.Elo < 0);
        Assert.Equal(0, new CollectorStats(0, 0, 0).DecayAt(now));
    }

    [Fact]
    public async Task The_leaderboard_has_me_and_my_friends_with_the_highest_elo_first()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(bosse, ping);

        var rows = await _app.RunAsync(sp => sp.GetRequiredService<StampService>().GetLeaderboardAsync(anna));

        Assert.Equal(2, rows.Count);
        Assert.Equal(bosse, rows[0].UserId);                    // checked in, so ahead
        Assert.True(rows.Single(r => r.IsMe).UserId == anna);
    }

    [Fact]
    public async Task Everyday_activity_that_raises_the_rank_is_announced_once_and_first_run_is_silent()
    {
        var anna = await _app.AddUserAsync("Anna");
        await _app.RunAsync(sp => sp.GetRequiredService<StampService>().AnnounceRankChangesAsync());   // first run: silent
        Assert.DoesNotContain(await _app.InboxAsync(anna), n => n.Title.StartsWith("Ny rank"));

        // a fresh account sits at Bonde, so pretending they were told "rank 0" makes the next run announce Bonde
        await _app.RunAsync(async sp =>
        {
            var u = (await sp.GetRequiredService<IUserRepository>().GetAsync(anna))!;
            u.SetAnnouncedRank(0);                                                                       // pretend they were told "below Bonde"
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            return 0;
        });
        await _app.RunAsync(sp => sp.GetRequiredService<StampService>().AnnounceRankChangesAsync());
        Assert.Contains(await _app.InboxAsync(anna), n => n.Title.StartsWith("Ny rank"));

        await _app.RunAsync(sp => sp.GetRequiredService<StampService>().AnnounceRankChangesAsync());
        Assert.Single(await _app.InboxAsync(anna), n => n.Title.StartsWith("Ny rank"));                  // not twice
    }

    [Fact]
    public async Task A_check_in_finds_a_closed_item_that_can_be_opened_and_sold()
    {
        var (anna, bosse, ping) = await AnnaAndBosseGoingAsync();
        _app.Clock.Advance(TimeSpan.FromHours(2));
        await CheckIn(bosse, ping);

        Task<T> Inv<T>(Func<Application.Items.InventoryService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<Application.Items.InventoryService>()));
        var inventory = await Inv(s => s.GetAsync(bosse));

        var item = Assert.Single(inventory.Items);
        Assert.False(item.IsOpen);
        Assert.Null(item.Float);                            // nothing is given away before it is opened
        Assert.Null(item.Wear);
        Assert.Equal("Okänt föremål", item.Name);
        Assert.Equal(1, inventory.Unopened);
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Link == "/inventory");
        Assert.Empty((await Inv(s => s.GetAsync(anna))).Items);   // only the one who checked in found something

        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.SellAsync(bosse, item.Id)));     // not before it is opened
        await Assert.ThrowsAsync<DomainException>(() => Inv(s => s.OpenAsync(anna, item.Id)));      // and not someone else's

        var opened = await Inv(s => s.OpenAsync(bosse, item.Id));
        Assert.True(opened.IsOpen);
        Assert.InRange(opened.Float!.Value, 0, 0.9999);
        Assert.Equal(Domain.Items.WearTiers.FromFloat(opened.Float!.Value), opened.Wear);
        Assert.Contains(Domain.Items.BarItems.Kinds, k => opened.Name.EndsWith(k.Name.ToLowerInvariant()));

        var before = (await Inv(s => s.GetAsync(bosse))).Coins;
        var price = await Inv(s => s.SellAsync(bosse, item.Id));
        var after = await Inv(s => s.GetAsync(bosse));
        Assert.Equal(Domain.Items.WearTiers.Value(opened.Wear!.Value), price);
        Assert.Equal(before + price, after.Coins);
        Assert.Empty(after.Items);
    }
}
