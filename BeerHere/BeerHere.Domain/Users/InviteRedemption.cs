using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Users;

/// <summary>Records that <see cref="InviteeId"/> joined through <see cref="InviterId"/>'s personal invite link. Each invitee counts once.</summary>
public sealed class InviteRedemption : AggregateRoot<Guid>
{
    /// <summary>Invited friends needed for a free beer from the super admin.</summary>
    public const int InvitesPerFreeBeer = 3;

    private InviteRedemption() { }

    private InviteRedemption(UserId inviter, UserId invitee, DateTimeOffset now) : base(Guid.NewGuid())
    {
        InviterId = inviter;
        InviteeId = invitee;
        CreatedAt = now;
    }

    public UserId InviterId { get; private set; }
    public UserId InviteeId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static InviteRedemption Create(UserId inviter, UserId invitee, DateTimeOffset now)
    {
        if (inviter == invitee) throw new DomainException("Du är redan med! Bjud in någon annan.");
        return new InviteRedemption(inviter, invitee, now);
    }
}

public interface IInviteRedemptionRepository
{
    Task<bool> ExistsForInviteeAsync(UserId invitee, CancellationToken ct = default);
    Task<int> CountForInviterAsync(UserId inviter, CancellationToken ct = default);
    Task<IReadOnlyDictionary<UserId, int>> CountsForInvitersAsync(IReadOnlyCollection<UserId> inviters, CancellationToken ct = default);
    Task AddAsync(InviteRedemption redemption, CancellationToken ct = default);
}
