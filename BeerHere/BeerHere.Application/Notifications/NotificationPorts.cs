using BeerHere.Domain.Notifications;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Notifications;

public sealed record NotificationDto(
    NotificationId Id,
    NotificationKind Kind,
    string Title,
    string Body,
    string Link,
    DateTimeOffset CreatedAt,
    bool IsRead);

public sealed record NotificationPrefsView(NotificationCategory Muted, int? QuietFromHour, int? QuietToHour, bool ShareCheckIns);

/// <summary>Delivers notifications instantly to users that are online right now (implemented in-process / SignalR).</summary>
public interface IRealtimeHub
{
    void Publish(UserId user, NotificationDto notification);

    /// <summary>True while the user has the app open somewhere (a live connection exists).</summary>
    bool IsOnline(UserId user);

    /// <summary>
    /// Records whether one open app instance (<paramref name="viewer"/>, e.g. a circuit) is in the foreground.
    /// A tab in the background or a locked phone is online but not being looked at.
    /// </summary>
    void SetVisible(UserId user, object viewer, bool visible);

    /// <summary>True if at least one of the user's open tabs is in the foreground right now.</summary>
    bool IsViewing(UserId user);

    /// <summary>Calls <paramref name="onNotification"/> for each notification to the user until disposed.</summary>
    IDisposable Subscribe(UserId user, Func<NotificationDto, Task> onNotification);
}

public sealed record PushTarget(string Endpoint, string P256dh, string Auth);
public sealed record PushPayload(string Title, string Body, string Url);
public enum PushResult { Delivered, Gone, Failed }

/// <summary>Sends web-push messages to a browser, also when the app is closed.</summary>
public interface IPushSender
{
    /// <summary>The VAPID public key browsers need to subscribe. Null if push is not configured.</summary>
    string? PublicKey { get; }

    Task<PushResult> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct = default);
}
