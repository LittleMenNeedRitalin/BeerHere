using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

/// <summary>One of the friends a ping was sent to specifically. Owned by the <see cref="Ping"/> aggregate.</summary>
public sealed class PingRecipient : Entity<Guid>
{
    private PingRecipient() { }

    internal PingRecipient(UserId user) : base(Guid.NewGuid()) => UserId = user;

    public UserId UserId { get; private set; }
}
