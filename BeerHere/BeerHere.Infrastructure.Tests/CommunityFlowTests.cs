using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Application.Pings;
using BeerHere.Application.Profile;
using BeerHere.Application.Safety;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure.Tests;

public sealed class CommunityFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<PingId> CreatePingAsync(UserId creator, PingAudience audience, bool withPosition = true) =>
        _app.RunAsync(sp => sp.GetRequiredService<PingService>().CreateAsync(creator, new CreatePingCommand(
            "Pub Anchor", "Götgatan 1", _app.Clock.GetUtcNow().AddHours(3), "Öl?", audience,
            withPosition ? TestApp.VenueLat : null, withPosition ? TestApp.VenueLon : null, "osm:node/1")));

    private Task<IReadOnlyList<PingView>> FeedAsync(UserId user) =>
        _app.RunAsync(sp => sp.GetRequiredService<PingService>().GetFeedAsync(user));

    // ---- Notifications ----

    [Fact]
    public async Task Friend_request_and_acceptance_create_notifications()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        await _app.BefriendAsync(anna, bosse);

        var forBosse = Assert.Single(await _app.InboxAsync(bosse));
        Assert.Equal(NotificationKind.FriendRequest, forBosse.Kind);
        Assert.Contains("Anna", forBosse.Title);
        Assert.Equal("/friends", forBosse.Link);

        var forAnna = Assert.Single(await _app.InboxAsync(anna));
        Assert.Equal(NotificationKind.FriendAccepted, forAnna.Kind);
        Assert.Contains("Bosse", forAnna.Title);
    }

    [Fact]
    public async Task Online_users_get_notifications_in_real_time_until_they_unsubscribe()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        var received = new List<NotificationDto>();
        var hub = _app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<IRealtimeHub>())).Result;
        Assert.False(hub.IsOnline(bosse));
        var subscription = hub.Subscribe(bosse, n => { lock (received) received.Add(n); return Task.CompletedTask; });
        Assert.True(hub.IsOnline(bosse));
        Assert.False(hub.IsOnline(anna));

        await _app.RunAsync(sp => sp.GetRequiredService<FriendshipService>().SendRequestAsync(anna, bosse));
        await Task.Delay(100);
        Assert.Single(received);

        subscription.Dispose();
        Assert.False(hub.IsOnline(bosse)); // offline again once the last connection is gone
        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>()
            .NotifyAsync(bosse, NotificationKind.PingFromFriend, "x", "y", "/pings"));
        await Task.Delay(100);
        Assert.Single(received); // nothing new after unsubscribing
    }

    [Fact]
    public async Task Ping_notifies_friends_but_not_blocked_friends_or_strangers()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var cilla = await _app.AddUserAsync("Cilla");
        var stranger = await _app.AddUserAsync("Stranger");
        await _app.BefriendAsync(anna, bosse);
        await _app.BefriendAsync(anna, cilla);
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(cilla, anna));

        await CreatePingAsync(anna, PingAudience.Friends);

        Assert.Contains(await _app.InboxAsync(bosse), n => n.Kind == NotificationKind.PingFromFriend && n.Title.Contains("Anna"));
        Assert.DoesNotContain(await _app.InboxAsync(cilla), n => n.Kind == NotificationKind.PingFromFriend);
        Assert.Empty(await _app.InboxAsync(stranger));
    }

    [Fact]
    public async Task Responding_notifies_the_creator_but_a_no_does_not()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        var ping = await CreatePingAsync(anna, PingAudience.Friends);

        await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(bosse, ping, ResponseKind.No));
        Assert.DoesNotContain(await _app.InboxAsync(anna), n => n.Kind == NotificationKind.PingResponse);

        await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(bosse, ping, ResponseKind.Going));
        Assert.Contains(await _app.InboxAsync(anna), n => n.Kind == NotificationKind.PingResponse && n.Title.Contains("Bosse"));
    }

    [Fact]
    public async Task Unread_count_and_mark_all_read()
    {
        var anna = await _app.AddUserAsync("Anna");
        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>().NotifyAsync(anna, NotificationKind.PingNearby, "a", "b", "/pings"));
        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>().NotifyAsync(anna, NotificationKind.PingNearby, "c", "d", "/pings"));

        Assert.Equal(2, await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>().CountUnreadAsync(anna)));
        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>().MarkAllReadAsync(anna));
        Assert.Equal(0, await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>().CountUnreadAsync(anna)));
        Assert.All(await _app.InboxAsync(anna), n => Assert.True(n.IsRead));
    }

    // ---- Web push ----

    [Fact]
    public async Task Notification_is_sent_as_web_push_to_each_subscription_and_gone_ones_are_removed()
    {
        var anna = await _app.AddUserAsync("Anna");
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>()
            .SavePushSubscriptionAsync(anna, "https://push.example/abc", "p256dh-key", "auth-key"));
        Assert.True((await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().GetAsync(anna))).PushEnabled);

        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>()
            .NotifyAsync(anna, NotificationKind.PingFromFriend, "Hej", "Kom!", "/pings"));
        var (target, payload) = Assert.Single(_app.Push.Sent);
        Assert.Equal("https://push.example/abc", target.Endpoint);
        Assert.Equal("/pings", payload.Url);

        _app.Push.Result = PushResult.Gone; // the browser says the subscription no longer exists
        await _app.RunAsync(sp => sp.GetRequiredService<NotificationService>()
            .NotifyAsync(anna, NotificationKind.PingFromFriend, "Hej igen", "Kom!", "/pings"));
        Assert.False((await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().GetAsync(anna))).PushEnabled);
    }

    [Fact]
    public async Task Push_subscription_with_a_non_https_endpoint_is_rejected()
    {
        var anna = await _app.AddUserAsync("Anna");
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<ProfileService>()
            .SavePushSubscriptionAsync(anna, "http://insecure.example/abc", "k", "a")));
    }

    // ---- Random pings ----

    [Fact]
    public async Task Random_ping_reaches_only_opted_in_users_within_their_radius()
    {
        var creator = await _app.AddUserAsync("Creator");
        var near = await _app.AddUserAsync("Near");
        var far = await _app.AddUserAsync("Far");
        var notOptedIn = await _app.AddUserAsync("NotOptedIn");
        var wideRadius = await _app.AddUserAsync("WideRadius");

        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);
        await _app.OpenToRandomAtAsync(near, TestApp.NearLat, TestApp.NearLon);
        await _app.OpenToRandomAtAsync(far, TestApp.FarLat, TestApp.FarLon);
        await _app.OpenToRandomAtAsync(wideRadius, TestApp.FarLat, TestApp.FarLon, radiusKm: 25);
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().UpdatePositionAsync(notOptedIn, TestApp.NearLat, TestApp.NearLon));

        await CreatePingAsync(creator, PingAudience.Random);

        Assert.Contains(await _app.InboxAsync(near), n => n.Kind == NotificationKind.PingNearby);
        Assert.Contains(await _app.InboxAsync(wideRadius), n => n.Kind == NotificationKind.PingNearby);
        Assert.Empty(await _app.InboxAsync(far));          // 21 km away, default radius 5 km
        Assert.Empty(await _app.InboxAsync(notOptedIn));   // never opted in
        Assert.Empty(await _app.InboxAsync(creator));
    }

    [Fact]
    public async Task Stale_positions_do_not_receive_random_pings()
    {
        var creator = await _app.AddUserAsync("Creator");
        var near = await _app.AddUserAsync("Near");
        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);
        await _app.OpenToRandomAtAsync(near, TestApp.NearLat, TestApp.NearLon);

        _app.Clock.Advance(User.PositionMaxAge + TimeSpan.FromMinutes(1)); // their position is now too old to trust
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().UpdatePositionAsync(creator, TestApp.VenueLat, TestApp.VenueLon));

        await CreatePingAsync(creator, PingAudience.Random);

        Assert.Empty(await _app.InboxAsync(near));
        Assert.Empty(await FeedAsync(near));
    }

    [Fact]
    public async Task Friends_are_not_notified_twice_and_blocked_or_nearby_people_follow_the_rules()
    {
        var creator = await _app.AddUserAsync("Creator");
        var friend = await _app.AddUserAsync("Friend");
        var blocked = await _app.AddUserAsync("Blocked");
        await _app.BefriendAsync(creator, friend);
        foreach (var u in new[] { creator, friend, blocked })
            await _app.OpenToRandomAtAsync(u, TestApp.NearLat, TestApp.NearLon);
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(blocked, creator));

        await CreatePingAsync(creator, PingAudience.FriendsAndRandom);

        var forFriend = (await _app.InboxAsync(friend)).Where(n => n.Kind is NotificationKind.PingFromFriend or NotificationKind.PingNearby).ToList();
        Assert.Equal(NotificationKind.PingFromFriend, Assert.Single(forFriend).Kind);
        Assert.Empty(await _app.InboxAsync(blocked));
    }

    [Fact]
    public async Task Nearby_user_sees_the_random_ping_and_may_respond_but_a_far_user_may_not()
    {
        var creator = await _app.AddUserAsync("Creator");
        var near = await _app.AddUserAsync("Near");
        var far = await _app.AddUserAsync("Far");
        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);
        await _app.OpenToRandomAtAsync(near, TestApp.NearLat, TestApp.NearLon);
        await _app.OpenToRandomAtAsync(far, TestApp.FarLat, TestApp.FarLon);
        var ping = await CreatePingAsync(creator, PingAudience.Random);

        var view = Assert.Single(await FeedAsync(near));
        Assert.Equal(PingOrigin.Nearby, view.Origin);

        await _app.RunAsync(sp => sp.GetRequiredService<PingService>().RespondAsync(near, ping, ResponseKind.Going));
        var mine = Assert.Single(await FeedAsync(creator));
        Assert.Equal(["Near"], mine.GoingNames);

        Assert.Empty(await FeedAsync(far));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp =>
            sp.GetRequiredService<PingService>().RespondAsync(far, ping, ResponseKind.Going)));
    }

    [Fact]
    public async Task Users_who_are_not_open_to_random_do_not_see_them_even_when_nearby()
    {
        var creator = await _app.AddUserAsync("Creator");
        var quiet = await _app.AddUserAsync("Quiet");
        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().UpdatePositionAsync(quiet, TestApp.NearLat, TestApp.NearLon));
        await CreatePingAsync(creator, PingAudience.Random);

        Assert.Empty(await FeedAsync(quiet));
    }

    [Fact]
    public async Task You_must_be_open_to_random_pings_yourself_to_send_one()
    {
        var creator = await _app.AddUserAsync("Creator");
        await Assert.ThrowsAsync<DomainException>(() => CreatePingAsync(creator, PingAudience.Random));
    }

    [Fact]
    public async Task A_random_ping_needs_a_bar_with_a_position()
    {
        var creator = await _app.AddUserAsync("Creator");
        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);
        await Assert.ThrowsAsync<DomainException>(() => CreatePingAsync(creator, PingAudience.Random, withPosition: false));
    }

    [Fact]
    public async Task Random_pings_are_rate_limited_per_hour()
    {
        var creator = await _app.AddUserAsync("Creator");
        await _app.OpenToRandomAtAsync(creator, TestApp.VenueLat, TestApp.VenueLon);

        for (var i = 0; i < PingService.MaxRandomPingsPerHour; i++)
            await CreatePingAsync(creator, PingAudience.Random);

        await Assert.ThrowsAsync<DomainException>(() => CreatePingAsync(creator, PingAudience.Random));
        await CreatePingAsync(creator, PingAudience.Friends); // pings to friends are not limited

        _app.Clock.Advance(TimeSpan.FromMinutes(61));
        await CreatePingAsync(creator, PingAudience.Random);   // allowed again after an hour
    }

    [Fact]
    public async Task Stored_position_is_coarsened_so_exact_whereabouts_are_not_kept()
    {
        var anna = await _app.AddUserAsync("Anna");
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().UpdatePositionAsync(anna, 59.312345, 18.067891));

        var stored = await _app.RunAsync(async sp => (await sp.GetRequiredService<IUserRepository>().GetAsync(anna))!.LastKnownPosition!);
        Assert.NotEqual(59.312345, stored.Latitude);
        Assert.InRange(Math.Abs(stored.Latitude - 59.312345), 0, User.PositionGridDegrees);
        Assert.InRange(Math.Abs(stored.Longitude - 18.067891), 0, User.PositionGridDegrees);
    }

    // ---- Safety ----

    [Fact]
    public async Task Blocking_hides_pings_both_ways_and_stops_responses_and_friend_requests()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        var ping = await CreatePingAsync(anna, PingAudience.Friends);
        Assert.Single(await FeedAsync(bosse));

        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(bosse, anna));

        Assert.Empty(await FeedAsync(bosse));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp =>
            sp.GetRequiredService<PingService>().RespondAsync(bosse, ping, ResponseKind.Going)));

        var bossePing = await CreatePingAsync(bosse, PingAudience.Friends);
        Assert.DoesNotContain(await FeedAsync(anna), p => p.Id == bossePing); // the blocked person cannot see the blocker's pings either

        var cilla = await _app.AddUserAsync("Cilla");
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(cilla, anna));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp =>
            sp.GetRequiredService<FriendshipService>().SendRequestAsync(anna, cilla)));
        Assert.Empty(await _app.RunAsync(sp => sp.GetRequiredService<FriendshipService>().SearchUsersAsync(anna, "Cilla")));
    }

    [Fact]
    public async Task Unblocking_restores_visibility_and_blocks_are_listed()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        await CreatePingAsync(anna, PingAudience.Friends);

        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(bosse, anna));
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(bosse, anna)); // twice is fine
        var list = await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().ListBlockedAsync(bosse));
        Assert.Equal("Anna", Assert.Single(list).DisplayName);

        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().UnblockAsync(bosse, anna));
        Assert.Single(await FeedAsync(bosse));
    }

    [Fact]
    public async Task Enough_different_reporters_restrict_a_user_from_pinging_strangers()
    {
        var bad = await _app.AddUserAsync("Bad");
        await _app.OpenToRandomAtAsync(bad, TestApp.VenueLat, TestApp.VenueLon);

        for (var i = 0; i < Report.AutoRestrictThreshold; i++)
        {
            var reporter = await _app.AddUserAsync($"Reporter{i}");
            await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>()
                .ReportAsync(reporter, bad, ReportReason.Harassment, "Obehaglig", alsoBlock: true));
        }

        Assert.True((await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().GetAsync(bad))).RandomPingsRestricted);
        await Assert.ThrowsAsync<DomainException>(() => CreatePingAsync(bad, PingAudience.Random));
        await CreatePingAsync(bad, PingAudience.Friends); // friends can still be pinged
    }

    [Fact]
    public async Task The_same_person_reporting_repeatedly_does_not_trigger_the_restriction()
    {
        var bad = await _app.AddUserAsync("Bad");
        var reporter = await _app.AddUserAsync("Reporter");
        for (var i = 0; i < Report.AutoRestrictThreshold + 2; i++)
            await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>()
                .ReportAsync(reporter, bad, ReportReason.Spam, null, alsoBlock: false));

        Assert.False((await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().GetAsync(bad))).RandomPingsRestricted);
    }

    [Fact]
    public async Task Old_reports_do_not_count_towards_the_restriction()
    {
        var bad = await _app.AddUserAsync("Bad");
        for (var i = 0; i < Report.AutoRestrictThreshold - 1; i++)
        {
            var r = await _app.AddUserAsync($"Old{i}");
            await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().ReportAsync(r, bad, ReportReason.Spam, null, false));
        }

        _app.Clock.Advance(Report.AutoRestrictWindow + TimeSpan.FromDays(1));
        var fresh = await _app.AddUserAsync("Fresh");
        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().ReportAsync(fresh, bad, ReportReason.Spam, null, false));

        Assert.False((await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().GetAsync(bad))).RandomPingsRestricted);
    }

    [Fact]
    public async Task Cannot_block_or_report_yourself_or_unknown_users()
    {
        var anna = await _app.AddUserAsync("Anna");
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(anna, anna)));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(anna, UserId.New())));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<SafetyService>()
            .ReportAsync(anna, anna, ReportReason.Other, null, false)));
    }
}
