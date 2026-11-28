using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Tests;

public class PingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly UserId _creator = UserId.New();
    private readonly UserId _friend = UserId.New();

    private Ping NewPing(DateTimeOffset? startsAt = null, PingAudience audience = PingAudience.Friends) =>
        Ping.Create(_creator, new Venue("Pub Anchor", null, new GeoPosition(59.31, 18.07)), startsAt ?? Now.AddHours(2), "Öl?", audience, Now);

    [Fact]
    public void Create_raises_event_and_is_active()
    {
        var p = NewPing();
        Assert.True(p.IsActive(Now));
        Assert.Single(p.DomainEvents.OfType<PingCreated>());
    }

    [Fact]
    public void Random_audience_requires_a_venue_position()
    {
        Assert.Throws<DomainException>(() =>
            Ping.Create(_creator, new Venue("Pub"), Now.AddHours(1), null, PingAudience.Random, Now));
        Assert.Throws<DomainException>(() =>
            Ping.Create(_creator, new Venue("Pub"), Now.AddHours(1), null, PingAudience.FriendsAndRandom, Now));
        // Friends only: a free-text venue without position is fine.
        Assert.NotNull(Ping.Create(_creator, new Venue("Pub"), Now.AddHours(1), null, PingAudience.Friends, Now));
    }

    [Fact]
    public void Create_in_the_past_throws() =>
        Assert.Throws<DomainException>(() => NewPing(Now.AddMinutes(-1)));

    [Fact]
    public void Create_with_too_long_message_throws() =>
        Assert.Throws<DomainException>(() =>
            Ping.Create(_creator, new Venue("Bar"), Now.AddHours(1), new string('x', Ping.MessageMaxLength + 1), PingAudience.Friends, Now));

    [Fact]
    public void Venue_requires_name() =>
        Assert.Throws<DomainException>(() => new Venue("  "));

    [Fact]
    public void Respond_adds_then_replaces_answer()
    {
        var p = NewPing();
        p.Respond(_friend, ResponseKind.Maybe, Now);
        p.Respond(_friend, ResponseKind.Going, Now.AddMinutes(1));
        Assert.Single(p.Responses);
        Assert.Equal(ResponseKind.Going, p.ResponseOf(_friend));
    }

    [Fact]
    public void Creator_cannot_respond() =>
        Assert.Throws<DomainException>(() => NewPing().Respond(_creator, ResponseKind.Going, Now));

    [Fact]
    public void Cannot_respond_after_start()
    {
        var p = NewPing(Now.AddHours(1));
        Assert.Throws<DomainException>(() => p.Respond(_friend, ResponseKind.Going, Now.AddHours(1)));
    }

    [Fact]
    public void Only_creator_can_cancel_and_only_once()
    {
        var p = NewPing();
        Assert.Throws<DomainException>(() => p.Cancel(_friend, Now));
        p.Cancel(_creator, Now);
        Assert.False(p.IsActive(Now));
        Assert.Throws<DomainException>(() => p.Cancel(_creator, Now));
    }

    [Fact]
    public void Cannot_respond_to_cancelled_ping()
    {
        var p = NewPing();
        p.Cancel(_creator, Now);
        Assert.Throws<DomainException>(() => p.Respond(_friend, ResponseKind.Going, Now));
    }

    [Theory]
    [InlineData(PingAudience.Friends, true, false)]
    [InlineData(PingAudience.Random, false, true)]
    [InlineData(PingAudience.FriendsAndRandom, true, true)]
    public void Audience_flags(PingAudience audience, bool friends, bool random)
    {
        var p = NewPing(audience: audience);
        Assert.Equal(friends, p.SentToFriends);
        Assert.Equal(random, p.SentToRandom);
    }

    private Ping PingTo(IReadOnlyCollection<UserId>? recipients, PingAudience audience = PingAudience.Friends) =>
        Ping.Create(_creator, new Venue("Pub Anchor", null, new GeoPosition(59.31, 18.07)), Now.AddHours(2), null, audience, Now, recipients);

    [Fact]
    public void Without_chosen_friends_the_ping_goes_to_every_friend()
    {
        var p = PingTo(null);
        Assert.Empty(p.Recipients);
        Assert.True(p.IsSentToFriend(_friend));
        Assert.True(p.IsSentToFriend(UserId.New()));
    }

    [Fact]
    public void With_chosen_friends_only_those_are_recipients()
    {
        var other = UserId.New();
        var p = PingTo([_friend]);
        Assert.True(p.IsSentToFriend(_friend));
        Assert.False(p.IsSentToFriend(other));
    }

    [Fact]
    public void Chosen_friends_are_counted_once()
    {
        Assert.Single(PingTo([_friend, _friend]).Recipients);
    }

    [Fact]
    public void Chosen_friends_cannot_include_yourself_or_mix_with_strangers_or_exceed_the_limit()
    {
        Assert.Throws<DomainException>(() => PingTo([_creator]));
        Assert.Throws<DomainException>(() => PingTo([_friend], PingAudience.FriendsAndRandom));
        Assert.Throws<DomainException>(() => PingTo([_friend], PingAudience.Random));
        var tooMany = Enumerable.Range(0, Ping.MaxRecipients + 1).Select(_ => UserId.New()).ToList();
        Assert.Throws<DomainException>(() => PingTo(tooMany));
    }

    [Fact]
    public void An_answer_can_carry_a_trimmed_comment_that_is_replaced_by_the_next_answer()
    {
        var p = NewPing();
        p.Respond(_friend, ResponseKind.Maybe, Now, "  Kommer 20 min sent  ");
        Assert.Equal("Kommer 20 min sent", p.CommentOf(_friend));
        Assert.Equal("Kommer 20 min sent", p.DomainEvents.OfType<PingResponded>().Single().Comment);

        p.Respond(_friend, ResponseKind.Going, Now.AddMinutes(1), "   ");
        Assert.Null(p.CommentOf(_friend));
        Assert.Equal(ResponseKind.Going, p.ResponseOf(_friend));
    }

    [Fact]
    public void An_answer_comment_has_a_length_limit()
    {
        var p = NewPing();
        p.Respond(_friend, ResponseKind.Going, Now, new string('x', PingResponse.CommentMaxLength));
        Assert.Throws<DomainException>(() => p.Respond(_friend, ResponseKind.Going, Now, new string('x', PingResponse.CommentMaxLength + 1)));
    }
}
