using BeerHere.Domain.Friendships;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Friends;

/// <summary>How another person is shown: name, profile picture (version used for the image URL) and current status.</summary>
public sealed record UserSummary(UserId Id, string DisplayName, long? AvatarVersion = null, UserStatus Status = UserStatus.None)
{
    public static UserSummary From(User user, DateTimeOffset now) =>
        new(user.Id, user.DisplayName, user.AvatarVersion, user.ActiveStatus(now));

    public static UserSummary Unknown(UserId id) => new(id, "Okänd");
}

public sealed record FriendRequestView(FriendshipId Id, UserSummary From, DateTimeOffset SentAt);

public sealed record FriendsOverview(
    IReadOnlyList<UserSummary> Friends,
    IReadOnlyList<FriendRequestView> Incoming,
    IReadOnlyList<UserSummary> Outgoing);
