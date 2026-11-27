using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

/// <summary>A user's answer to a ping. Owned by the <see cref="Ping"/> aggregate.</summary>
public sealed class PingResponse : Entity<Guid>
{
    private PingResponse() { }

    internal PingResponse(UserId user, ResponseKind kind, DateTimeOffset now) : base(Guid.NewGuid())
    {
        UserId = user;
        Kind = kind;
        RespondedAt = now;
    }

    public UserId UserId { get; private set; }
    public ResponseKind Kind { get; private set; }
    public DateTimeOffset RespondedAt { get; private set; }

    internal void Change(ResponseKind kind, DateTimeOffset now)
    {
        Kind = kind;
        RespondedAt = now;
    }
}
