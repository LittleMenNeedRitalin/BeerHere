using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

/// <summary>A friend of someone on the ping who was added to it afterwards. Owned by the <see cref="Ping"/> aggregate.</summary>
public sealed class PingGuest : Entity<Guid>
{
    private PingGuest() { }

    internal PingGuest(UserId user, UserId invitedBy, DateTimeOffset at) : base(Guid.NewGuid()) => (UserId, InvitedBy, At) = (user, invitedBy, at);

    public UserId UserId { get; private set; }
    public UserId InvitedBy { get; private set; }
    public DateTimeOffset At { get; private set; }
}
