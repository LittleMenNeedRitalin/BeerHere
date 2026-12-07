using BeerHere.Application.Bars;
using BeerHere.Application.Items;
using BeerHere.Application.Stout;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Users;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class ChallengeTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private const double Lat = 59.3, Lon = 18.0;
    private static readonly SkinInfo Knife = new("knife", "★ Karambit | Fade", "Karambit", "Fade", "Knives", SkinGrade.RareSpecial, "Extraordinary", "#eb4b4b", 0, 1, "https://x/k");

    private sealed class OneBar : IBarFinder
    {
        public Task<AreaMatch?> FindAreaAsync(string area, CancellationToken ct = default) => Task.FromResult<AreaMatch?>(null);
        public Task<BarSearchResult> SearchByAreaAsync(string area, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult(new BarSearchResult(null, null, []));
        public Task<IReadOnlyList<BarInfo>> SearchInBoundsAsync(GeoBounds bounds, BarSearchOptions options, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<BarInfo>>([]);
        public Task<IReadOnlyList<BarInfo>> SearchNearbyAsync(GeoPosition center, int radiusMeters, BarSearchOptions options, CancellationToken ct = default)
        {
            var bar = new BarInfo("osm:node/1", "Southside", BarKind.Pub, null, new GeoPosition(Lat, Lon), true, null, null);
            IReadOnlyList<BarInfo> list = center.DistanceKmTo(bar.Position) * 1000 <= radiusMeters ? [bar] : [];
            return Task.FromResult(list);
        }
    }

    private static Task<TestApp> NewApp() => TestApp.CreateAsync(s =>
    {
        s.AddScoped<IBarFinder, OneBar>();
        s.AddSingleton<ISkinCatalog>(new FakeSkinCatalog(Knife));
    });

    private static Task<T> With<T>(TestApp app, Func<StoutService, Task<T>> action) => app.RunAsync(sp => action(sp.GetRequiredService<StoutService>()));

    [Fact]
    public void The_same_week_always_gives_the_same_bar_and_trusted_bars_come_first()
    {
        var now = DateTimeOffset.UtcNow;
        StoutBar Bar(string id, int reports) { var b = StoutBar.Create(id, id, 0, 0, now); for (var i = 1; i < reports; i++) b.Confirm(now); return b; }
        var bars = new[] { Bar("a", 1), Bar("b", 3), Bar("c", 1), Bar("d", 2) };

        Assert.Equal(WeeklyChallenge.Pick(bars, "2026-50")!.BarId, WeeklyChallenge.Pick(bars.Reverse().ToArray(), "2026-50")!.BarId);
        Assert.All(Enumerable.Range(1, 30), w => Assert.Contains(WeeklyChallenge.Pick(bars, $"2026-{w}")!.BarId, new[] { "b", "d" }));
        Assert.Null(WeeklyChallenge.Pick([], "2026-50"));
    }

    [Fact]
    public async Task No_challenge_until_a_bar_is_known_then_one_bar_for_the_week_that_needs_you_to_be_there()
    {
        await using var app = await NewApp();
        var me = await app.AddUserAsync("Abbe");
        Assert.Null(await With(app, s => s.ChallengeAsync(me)));

        await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));   // makes it a stout bar (the week has no challenge yet)
        var view = (await With(app, s => s.ChallengeAsync(me)))!;
        Assert.Equal("osm:node/1", view.BarId);

        // now that it is the challenge bar, a split without a position, or from far away, does not count
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4)));
        await Assert.ThrowsAsync<DomainException>(() => With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4, Lat + 0.02, Lon)));
        var ok = await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.4, Lat + 0.0003, Lon));
        Assert.Equal(100, ok.Score);

        Assert.Equal(100, (await With(app, s => s.ChallengeAsync(me)))!.MyBest);
    }

    [Fact]
    public async Task The_best_split_wins_a_skin_when_the_week_is_over_and_only_once()
    {
        await using var app = await NewApp();
        var (anna, bosse) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));
        var challenge = (await With(app, s => s.ChallengeAsync(anna)))!;

        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.5, Lat, Lon));    // 25 off
        await With(app, s => s.SubmitAsync(bosse, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.41, Lat, Lon));  // almost the middle

        Assert.False(await With(app, s => s.AwardAsync()));   // not over yet

        app.Clock.Advance(challenge.EndsAt - app.Clock.GetUtcNow() + TimeSpan.FromHours(1));
        Assert.True(await With(app, s => s.AwardAsync()));
        Assert.False(await With(app, s => s.AwardAsync()));   // never twice

        var prize = Assert.Single((await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(bosse))).Items);
        Assert.False(prize.IsOpen);
        Assert.Empty((await app.RunAsync(sp => sp.GetRequiredService<InventoryService>().GetAsync(anna))).Items);
        Assert.Contains(await app.InboxAsync(bosse), n => n.Title.Contains("Guinness-utmaning"));

        var next = (await With(app, s => s.ChallengeAsync(anna)));
        Assert.Equal("Bosse", next!.LastWinner!.Who.DisplayName);
    }

    [Fact]
    public async Task The_week_is_announced_a_friend_who_is_overtaken_is_told_and_everyone_gets_one_reminder_before_the_end()
    {
        await using var app = await NewApp();
        var (anna, bosse) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        await app.BefriendAsync(anna, bosse);
        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));   // makes it a stout bar
        var challenge = (await With(app, s => s.ChallengeAsync(anna)))!;

        foreach (var who in new[] { anna, bosse })
            Assert.Single(await app.InboxAsync(who), n => n.Title.Contains("Veckans Guinness-utmaning"));

        await With(app, s => s.SubmitAsync(anna, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.5, Lat, Lon));    // 50 points
        Assert.DoesNotContain(await app.InboxAsync(anna), n => n.Title.Contains("omkörd"));
        await With(app, s => s.SubmitAsync(bosse, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.41, Lat, Lon));  // 95 points: Bosse passes Anna

        Assert.Single(await app.InboxAsync(anna), n => n.Title.Contains("omkörd") && n.Body.Contains("Bosse"));
        Assert.DoesNotContain(await app.InboxAsync(bosse), n => n.Title.Contains("omkörd"));

        Assert.False(await With(app, s => s.RemindAsync()));                                   // far from the end
        app.Clock.Advance(challenge.EndsAt - app.Clock.GetUtcNow() - TimeSpan.FromHours(10));
        Assert.True(await With(app, s => s.RemindAsync()));
        Assert.False(await With(app, s => s.RemindAsync()));                                   // only once

        Assert.Single(await app.InboxAsync(bosse), n => n.Title.Contains("slutar snart") && n.Body.Contains("Du leder"));
        Assert.Single(await app.InboxAsync(anna), n => n.Title.Contains("slutar snart") && n.Body.Contains("2:a"));
    }

    [Fact]
    public async Task A_week_nobody_took_part_in_is_settled_without_a_prize()
    {
        await using var app = await NewApp();
        var me = await app.AddUserAsync("Abbe");
        await With(app, s => s.SubmitAsync(me, "osm:node/1", "Southside", Lat, Lon, Jpeg, 0.2, 0.6, 0.45));
        var challenge = (await With(app, s => s.ChallengeAsync(me)))!;
        // the only split was made before the challenge existed, but at that same bar in that week, so it counts: remove that by moving past two weeks
        app.Clock.Advance(challenge.EndsAt - app.Clock.GetUtcNow() + TimeSpan.FromDays(7) + TimeSpan.FromHours(1));
        Assert.False(await With(app, s => s.AwardAsync()));   // the week before had no challenge at all
    }
}

public class SmartNotificationTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private static Task<T> Notes<T>(TestApp app, Func<BeerHere.Application.Notifications.NotificationService, Task<T>> f) =>
        app.RunAsync(sp => f(sp.GetRequiredService<BeerHere.Application.Notifications.NotificationService>()));

    private static async Task Subscribe(TestApp app, UserId user) =>
        await app.RunAsync(sp => sp.GetRequiredService<BeerHere.Application.Profile.ProfileService>().SavePushSubscriptionAsync(user, "https://push.example/" + user.Value, "k", "a"));

    [Theory]
    [InlineData(NotificationKind.Chat, "/chat/1", NotificationCategory.Chat)]
    [InlineData(NotificationKind.FriendAtBar, "/pings", NotificationCategory.FriendsAtBars)]
    [InlineData(NotificationKind.System, "/pool/abc", NotificationCategory.Games)]
    [InlineData(NotificationKind.System, "/chess", NotificationCategory.Games)]
    [InlineData(NotificationKind.System, "/inventory", NotificationCategory.Items)]
    [InlineData(NotificationKind.System, "/splitg", NotificationCategory.Challenge)]
    [InlineData(NotificationKind.PingNearby, "/pings", NotificationCategory.Pings)]
    [InlineData(NotificationKind.System, "/settings", NotificationCategory.None)]
    public void A_notification_belongs_to_a_category(NotificationKind kind, string link, NotificationCategory expected) =>
        Assert.Equal(expected, NotificationCategories.For(kind, link));

    [Theory]
    [InlineData(23, 8, 23, true)]
    [InlineData(23, 8, 3, true)]
    [InlineData(23, 8, 8, false)]
    [InlineData(23, 8, 12, false)]
    [InlineData(1, 6, 3, true)]
    [InlineData(1, 6, 6, false)]
    public void Quiet_hours_can_run_over_midnight(int from, int to, int swedishHour, bool quiet)
    {
        var pref = NotificationPreference.Default(UserId.New());
        pref.Set(NotificationCategory.None, from, to, false);
        // Swedish time is an hour ahead of UTC in winter
        var winter = new DateTimeOffset(2026, 1, 15, swedishHour, 30, 0, TimeSpan.FromHours(1));
        Assert.Equal(quiet, pref.IsQuiet(winter));
    }

    [Fact]
    public async Task A_muted_category_is_not_delivered_and_quiet_hours_only_hold_back_the_push()
    {
        await using var app = await TestApp.CreateAsync();
        var anna = await app.AddUserAsync("Anna");
        await Subscribe(app, anna);

        await Notes(app, s => s.SetPreferencesAsync(anna, NotificationCategory.Games, null, null, false).ContinueWith(_ => 0));
        await Notes(app, s => s.NotifyAsync(anna, NotificationKind.System, "Din tur", "Pool", "/pool/1").ContinueWith(_ => 0));
        Assert.Empty(await app.InboxAsync(anna));            // games are off
        Assert.Empty(app.Push.Sent);

        await Notes(app, s => s.NotifyAsync(anna, NotificationKind.System, "Nytt föremål", "Öppna", "/inventory").ContinueWith(_ => 0));
        Assert.Single(await app.InboxAsync(anna));
        Assert.Single(app.Push.Sent);                         // items are on

        // quiet from 12 to 14 Swedish time (the test clock says 12:00 UTC, which is 13:00 in Sweden)
        await Notes(app, s => s.SetPreferencesAsync(anna, NotificationCategory.None, 12, 14, false).ContinueWith(_ => 0));
        app.Push.Sent.Clear();
        await Notes(app, s => s.NotifyAsync(anna, NotificationKind.System, "En till", "Öppna", "/inventory").ContinueWith(_ => 0));
        Assert.Equal(2, (await app.InboxAsync(anna)).Count);  // still in the inbox
        Assert.Empty(app.Push.Sent);                          // but no buzz
    }

    [Fact]
    public async Task The_same_message_twice_in_a_row_is_sent_once_and_too_many_pushes_in_an_hour_stay_in_the_inbox()
    {
        await using var app = await TestApp.CreateAsync();
        var anna = await app.AddUserAsync("Anna");
        await Subscribe(app, anna);

        for (var i = 0; i < 3; i++) await Notes(app, s => s.NotifyAsync(anna, NotificationKind.System, "Samma", "Samma text", "/inventory").ContinueWith(_ => 0));
        Assert.Single(await app.InboxAsync(anna));

        for (var i = 0; i < 10; i++) await Notes(app, s => s.NotifyAsync(anna, NotificationKind.System, $"Nr {i}", "Text", "/inventory").ContinueWith(_ => 0));
        Assert.Equal(11, (await app.InboxAsync(anna)).Count);
        Assert.Equal(BeerHere.Application.Notifications.NotificationService.MaxPushesPerHour, app.Push.Sent.Count);   // the rest only in the inbox
    }

    [Fact]
    public async Task Friends_hear_about_a_check_in_only_if_the_person_has_said_yes()
    {
        await using var app = await TestApp.CreateAsync();
        var (anna, bosse, cilla, dan) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"), await app.AddUserAsync("Cilla"), await app.AddUserAsync("Dan"));
        await app.BefriendAsync(anna, bosse);
        await app.BefriendAsync(anna, cilla);
        await app.BefriendAsync(anna, dan);

        var sharing = await Notes(app, s => s.SharingCheckInsAsync([anna, bosse]));
        Assert.Empty(sharing);                                                     // off until turned on
        await Notes(app, s => s.SetPreferencesAsync(anna, NotificationCategory.None, null, null, true).ContinueWith(_ => 0));
        Assert.Contains(anna, await Notes(app, s => s.SharingCheckInsAsync([anna, bosse])));

        await Notes(app, s => s.SetPreferencesAsync(cilla, NotificationCategory.FriendsAtBars, null, null, false).ContinueWith(_ => 0));   // Cilla does not want these

        await app.RunAsync(sp => sp.GetRequiredService<BeerHere.Application.Notifications.NotificationService>()
            .NotifyManyAsync([bosse, cilla, dan], NotificationKind.FriendAtBar, "Anna är på Pelikan 🍻", "Titta in?", "/pings", default, TimeSpan.FromHours(3)));
        Assert.Single(await app.InboxAsync(bosse), n => n.Kind == NotificationKind.FriendAtBar);
        Assert.DoesNotContain(await app.InboxAsync(cilla), n => n.Kind == NotificationKind.FriendAtBar);
        Assert.Single(await app.InboxAsync(dan), n => n.Kind == NotificationKind.FriendAtBar);
    }
}
