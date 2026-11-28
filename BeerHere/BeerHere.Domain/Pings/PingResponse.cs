using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

/// <summary>A user's answer to a ping. Owned by the <see cref="Ping"/> aggregate.</summary>
public sealed class PingResponse : Entity<Guid>
{
    public const int CommentMaxLength = 140;

    private PingResponse() { }

    internal PingResponse(UserId user, ResponseKind kind, DateTimeOffset now, string? comment) : base(Guid.NewGuid())
    {
        UserId = user;
        Kind = kind;
        RespondedAt = now;
        Comment = comment;
    }

    public UserId UserId { get; private set; }
    public ResponseKind Kind { get; private set; }
    public DateTimeOffset RespondedAt { get; private set; }

    /// <summary>A short answer in the user's own words, next to Going / Maybe / No.</summary>
    public string? Comment { get; private set; }

    internal void Change(ResponseKind kind, DateTimeOffset now, string? comment)
    {
        Kind = kind;
        RespondedAt = now;
        Comment = comment;
    }
}
