using BeerHere.Domain.Friendships;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Tests;

public class FriendshipTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly UserId _a = UserId.New();
    private readonly UserId _b = UserId.New();

    [Fact]
    public void Request_creates_pending_and_raises_event()
    {
        var f = Friendship.Request(_a, _b, Now);
        Assert.Equal(FriendshipStatus.Pending, f.Status);
        Assert.Single(f.DomainEvents.OfType<FriendRequestSent>());
    }

    [Fact]
    public void Cannot_befriend_self() =>
        Assert.Throws<DomainException>(() => Friendship.Request(_a, _a, Now));

    [Fact]
    public void Addressee_can_accept()
    {
        var f = Friendship.Request(_a, _b, Now);
        f.Accept(_b, Now);
        Assert.Equal(FriendshipStatus.Accepted, f.Status);
        Assert.Single(f.DomainEvents.OfType<FriendRequestAccepted>());
    }

    [Fact]
    public void Requester_cannot_accept_own_request()
    {
        var f = Friendship.Request(_a, _b, Now);
        Assert.Throws<DomainException>(() => f.Accept(_a, Now));
    }

    [Fact]
    public void Outsider_cannot_decline()
    {
        var f = Friendship.Request(_a, _b, Now);
        Assert.Throws<DomainException>(() => f.Decline(UserId.New()));
    }

    [Fact]
    public void Cannot_respond_twice()
    {
        var f = Friendship.Request(_a, _b, Now);
        f.Decline(_b);
        Assert.Throws<DomainException>(() => f.Accept(_b, Now));
    }

    [Fact]
    public void OtherParty_returns_counterpart()
    {
        var f = Friendship.Request(_a, _b, Now);
        Assert.Equal(_b, f.OtherParty(_a));
        Assert.Equal(_a, f.OtherParty(_b));
        Assert.Throws<DomainException>(() => f.OtherParty(UserId.New()));
    }
}
