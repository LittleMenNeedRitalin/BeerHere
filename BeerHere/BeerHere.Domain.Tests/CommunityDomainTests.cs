using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Tests;

public class NotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_trims_and_truncates_long_text()
    {
        var n = Notification.Create(UserId.New(), NotificationKind.PingNearby,
            new string('t', 500), new string('b', 1000), "/pings", Now);
        Assert.Equal(Notification.TitleMaxLength, n.Title.Length);
        Assert.Equal(Notification.BodyMaxLength, n.Body.Length);
        Assert.False(n.IsRead);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("pings")]
    public void Links_must_be_internal(string link) =>
        Assert.Throws<DomainException>(() =>
            Notification.Create(UserId.New(), NotificationKind.PingNearby, "t", "b", link, Now));

    [Fact]
    public void Blank_title_is_rejected() =>
        Assert.Throws<DomainException>(() =>
            Notification.Create(UserId.New(), NotificationKind.PingNearby, "  ", "b", "/", Now));

    [Fact]
    public void MarkRead_keeps_the_first_read_time()
    {
        var n = Notification.Create(UserId.New(), NotificationKind.PingNearby, "t", "b", "/", Now);
        n.MarkRead(Now.AddMinutes(1));
        n.MarkRead(Now.AddMinutes(9));
        Assert.True(n.IsRead);
        Assert.Equal(Now.AddMinutes(1), n.ReadAt);
    }
}

public class SafetyDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cannot_block_yourself()
    {
        var me = UserId.New();
        Assert.Throws<DomainException>(() => Block.Create(me, me, Now));
    }

    [Fact]
    public void Cannot_report_yourself()
    {
        var me = UserId.New();
        Assert.Throws<DomainException>(() => Report.Create(me, me, ReportReason.Spam, null, Now));
    }

    [Fact]
    public void Report_details_are_trimmed_and_limited()
    {
        var r = Report.Create(UserId.New(), UserId.New(), ReportReason.Other, "   ", Now);
        Assert.Null(r.Details);
        Assert.Throws<DomainException>(() =>
            Report.Create(UserId.New(), UserId.New(), ReportReason.Other, new string('x', Report.DetailsMaxLength + 1), Now));
    }
}

public class PushSubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("http://push.example/x")]
    [InlineData("not a url")]
    [InlineData("")]
    public void Endpoint_must_be_https(string endpoint) =>
        Assert.Throws<DomainException>(() => PushSubscription.Create(UserId.New(), endpoint, "k", "a", Now));

    [Fact]
    public void Keys_are_required() =>
        Assert.Throws<DomainException>(() => PushSubscription.Create(UserId.New(), "https://push.example/x", "", "a", Now));
}

public class RandomReachabilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly GeoPosition Venue = new(59.3100, 18.0700);

    private static User UserAt(double lat, double lon, bool open = true, DateTimeOffset? positionTime = null)
    {
        var u = User.Register(UserId.New(), "Test", new DateOnly(1990, 1, 1), new DateOnly(2026, 11, 27));
        u.SetOpenToRandom(open);
        u.UpdatePosition(new GeoPosition(lat, lon), positionTime ?? Now);
        return u;
    }

    [Fact]
    public void Nearby_opted_in_user_with_fresh_position_is_reachable() =>
        Assert.True(UserAt(59.32, 18.07).IsReachableForRandom(Venue, Now));

    [Fact]
    public void Not_opted_in_is_never_reachable() =>
        Assert.False(UserAt(59.32, 18.07, open: false).IsReachableForRandom(Venue, Now));

    [Fact]
    public void Outside_own_radius_is_not_reachable()
    {
        var u = UserAt(59.40, 18.07); // about 10 km
        Assert.False(u.IsReachableForRandom(Venue, Now));
        u.SetRandomRadius(15);
        Assert.True(u.IsReachableForRandom(Venue, Now));
    }

    [Fact]
    public void Old_position_is_not_trusted()
    {
        var u = UserAt(59.32, 18.07, positionTime: Now);
        Assert.True(u.IsReachableForRandom(Venue, Now + User.PositionMaxAge));
        Assert.False(u.IsReachableForRandom(Venue, Now + User.PositionMaxAge + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void User_without_position_is_not_reachable()
    {
        var u = User.Register(UserId.New(), "Test", new DateOnly(1990, 1, 1), new DateOnly(2026, 11, 27));
        u.SetOpenToRandom(true);
        Assert.False(u.IsReachableForRandom(Venue, Now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(26)]
    public void Radius_must_be_within_limits(int km) =>
        Assert.Throws<DomainException>(() => UserAt(59.3, 18.0).SetRandomRadius(km));

    [Fact]
    public void Restriction_can_be_set_and_lifted()
    {
        var u = UserAt(59.3, 18.0);
        u.RestrictRandomPings();
        Assert.True(u.RandomPingsRestricted);
        u.LiftRandomRestriction();
        Assert.False(u.RandomPingsRestricted);
    }

    [Fact]
    public void Coarsen_rounds_to_grid_and_stays_close()
    {
        var p = new GeoPosition(59.312345, 18.067891).Coarsen(0.005);
        Assert.Equal(59.31, p.Latitude, 6);
        Assert.Equal(18.07, p.Longitude, 6);
    }
}
