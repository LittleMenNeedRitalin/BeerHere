using BeerHere.Domain.Users;

namespace BeerHere.Domain.Friendships;

public interface IFriendshipRepository
{
    Task<Friendship?> GetAsync(FriendshipId id, CancellationToken ct = default);

    /// <summary>Finds a non-declined friendship between two users, in either direction.</summary>
    Task<Friendship?> FindActiveBetweenAsync(UserId a, UserId b, CancellationToken ct = default);

    Task<IReadOnlyList<Friendship>> ListForUserAsync(UserId user, CancellationToken ct = default);
    Task<IReadOnlyList<UserId>> ListFriendIdsAsync(UserId user, CancellationToken ct = default);
    Task AddAsync(Friendship friendship, CancellationToken ct = default);
}
