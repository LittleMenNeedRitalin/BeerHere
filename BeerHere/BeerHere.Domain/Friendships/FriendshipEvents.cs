using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Friendships;

public sealed record FriendRequestSent(FriendshipId FriendshipId, UserId Requester, UserId Addressee, DateTimeOffset OccurredOn) : IDomainEvent;
public sealed record FriendRequestAccepted(FriendshipId FriendshipId, UserId Requester, UserId Addressee, DateTimeOffset OccurredOn) : IDomainEvent;
