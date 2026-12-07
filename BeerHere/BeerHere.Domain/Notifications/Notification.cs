using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Notifications;

public readonly record struct NotificationId(Guid Value)
{
    public static NotificationId New() => new(Guid.NewGuid());
}

public enum NotificationKind { FriendRequest, FriendAccepted, PingFromFriend, PingNearby, PingResponse, FriendStatus, System, Chat, FriendAtBar }

/// <summary>An in-app notification. The same content is also pushed in real time and, if enabled, as a web push.</summary>
public sealed class Notification : AggregateRoot<NotificationId>
{
    public const int TitleMaxLength = 100;
    public const int BodyMaxLength = 300;
    public const int LinkMaxLength = 200;

    private Notification() { }

    private Notification(NotificationId id, UserId recipient, NotificationKind kind, string title, string body, string link, DateTimeOffset now) : base(id)
    {
        RecipientId = recipient;
        Kind = kind;
        Title = title;
        Body = body;
        Link = link;
        CreatedAt = now;
    }

    public UserId RecipientId { get; private set; }
    public NotificationKind Kind { get; private set; }
    public string Title { get; private set; } = "";
    public string Body { get; private set; } = "";

    /// <summary>App-relative link such as "/friends".</summary>
    public string Link { get; private set; } = "/";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public bool IsRead => ReadAt is not null;

    public static Notification Create(UserId recipient, NotificationKind kind, string title, string body, string link, DateTimeOffset now)
    {
        if (!link.StartsWith('/') || link.StartsWith("//") || link.StartsWith("/\\"))
            throw new DomainException("Länken måste vara en intern sökväg.");
        return new Notification(NotificationId.New(), recipient, kind,
            Truncate(Guard.NotBlank(title, "Rubrik", int.MaxValue), TitleMaxLength),
            Truncate(body?.Trim() ?? "", BodyMaxLength),
            Truncate(link, LinkMaxLength), now);
    }

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
