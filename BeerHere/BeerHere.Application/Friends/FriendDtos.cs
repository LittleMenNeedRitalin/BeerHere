using BeerHere.Domain.Friendships;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Friends;

public sealed record UserSummary(UserId Id, string DisplayName);

public sealed record FriendRequestView(FriendshipId Id, UserSummary From, DateTimeOffset SentAt);

public sealed record FriendsOverview(
    IReadOnlyList<UserSummary> Friends,
    IReadOnlyList<FriendRequestView> Incoming,
    IReadOnlyList<UserSummary> Outgoing);
