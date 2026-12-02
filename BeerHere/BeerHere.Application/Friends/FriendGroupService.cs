using BeerHere.Domain.Friendships;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Social;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Friends;

/// <summary>A named group of the owner's friends, shown only to the owner.</summary>
public sealed record FriendGroupView(Guid Id, string Name, IReadOnlyList<Guid> MemberIds);

public sealed class FriendGroupService(
    IFriendGroupRepository groups,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<FriendGroupView>> ListAsync(UserId owner, CancellationToken ct = default) =>
        (await groups.ListForOwnerAsync(owner, ct))
            .Select(g => new FriendGroupView(g.Id, g.Name, g.Members.Select(m => m.UserId.Value).ToList())).ToList();

    /// <summary>Creates a group (id null) or changes one of the owner's own. Only the owner's own, unblocked friends can be members.</summary>
    public async Task<Guid> SaveAsync(UserId owner, Guid? id, string name, IReadOnlyList<Guid> memberIds, CancellationToken ct = default)
    {
        var wanted = memberIds.Select(m => new UserId(m)).Distinct().ToList();
        var friendIds = (await friendships.ListFriendIdsAsync(owner, ct)).ToHashSet();
        var blocked = (await safety.ListBlockedEitherWayAsync(owner, ct)).ToHashSet();
        if (wanted.Any(w => !friendIds.Contains(w) || blocked.Contains(w)))
            throw new DomainException("Du kan bara välja dina egna vänner.");

        if (id is { } existingId)
        {
            var group = await groups.GetAsync(existingId, ct);
            if (group is null || group.OwnerId != owner) throw new DomainException("Gruppen finns inte.");
            group.Update(name, wanted);
            await unitOfWork.SaveChangesAsync(ct);
            return group.Id;
        }

        if ((await groups.ListForOwnerAsync(owner, ct)).Count >= FriendGroup.MaxPerOwner)
            throw new DomainException($"Du kan ha högst {FriendGroup.MaxPerOwner} grupper.");
        var created = FriendGroup.Create(owner, name, wanted, clock.GetUtcNow());
        await groups.AddAsync(created, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return created.Id;
    }

    public async Task DeleteAsync(UserId owner, Guid id, CancellationToken ct = default)
    {
        var group = await groups.GetAsync(id, ct);
        if (group is null || group.OwnerId != owner) throw new DomainException("Gruppen finns inte.");
        groups.Remove(group);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
