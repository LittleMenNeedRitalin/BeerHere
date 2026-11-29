using BeerHere.Domain.Users;

namespace BeerHere.Domain.Notifications;

public interface INotificationRepository
{
    Task AddAsync(Notification notification, CancellationToken ct = default);
    Task<IReadOnlyList<Notification>> ListForUserAsync(UserId user, int take, CancellationToken ct = default);
    Task<int> CountUnreadAsync(UserId user, CancellationToken ct = default);
    Task MarkAllReadAsync(UserId user, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Marks the user's unread notifications that point at <paramref name="link"/> as read (e.g. a chat that was just opened).</summary>
    Task MarkReadForLinkAsync(UserId user, string link, DateTimeOffset now, CancellationToken ct = default);
}
