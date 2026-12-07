using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Safety;

/// <summary>"Blocker does not want to see or hear from Blocked." Hides both parties from each other.</summary>
public sealed class Block : AggregateRoot<Guid>
{
    private Block() { }

    private Block(UserId blocker, UserId blocked, DateTimeOffset now) : base(Guid.NewGuid())
    {
        BlockerId = blocker;
        BlockedId = blocked;
        CreatedAt = now;
    }

    public UserId BlockerId { get; private set; }
    public UserId BlockedId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Block Create(UserId blocker, UserId blocked, DateTimeOffset now)
    {
        if (blocker == blocked) throw new DomainException("Det går inte att blockera sig själv.");
        return new Block(blocker, blocked, now);
    }
}
