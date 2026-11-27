namespace BeerHere.Domain.Friendships;

public readonly record struct FriendshipId(Guid Value)
{
    public static FriendshipId New() => new(Guid.NewGuid());
}
