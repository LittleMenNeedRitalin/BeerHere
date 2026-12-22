using System.Globalization;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Notifications;

/// <summary>The kinds of notifications a person can turn off one by one.</summary>
[Flags]
public enum NotificationCategory
{
    None = 0,
    Friends = 1,          // friend requests, friends who accepted, and statuses
    Pings = 2,            // pings and the answers to them, check-ins
    Games = 4,            // chess and pool
    Items = 8,            // finds, trades and gifts
    Chat = 16,
    FriendsAtBars = 32,   // a friend who is at a bar
    Challenge = 64,       // the weekly Guinness challenge and duels
    Fun = 128,            // jokes between friends (the dookie alert)
    All = Friends | Pings | Games | Items | Chat | FriendsAtBars | Challenge | Fun,
}

public static class NotificationCategories
{
    /// <summary>Which category a notification belongs to, worked out from its kind and where it links. None means it always gets through.</summary>
    public static NotificationCategory For(NotificationKind kind, string link)
    {
        switch (kind)
        {
            case NotificationKind.Chat: return NotificationCategory.Chat;
            case NotificationKind.FriendAtBar: return NotificationCategory.FriendsAtBars;
            case NotificationKind.PingFromFriend or NotificationKind.PingNearby or NotificationKind.PingResponse: return NotificationCategory.Pings;
            case NotificationKind.FriendRequest or NotificationKind.FriendAccepted or NotificationKind.FriendStatus: return NotificationCategory.Friends;
        }

        static bool At(string link, string prefix) => link == prefix || link.StartsWith(prefix + "/", StringComparison.Ordinal) || link.StartsWith(prefix + "?", StringComparison.Ordinal);
        if (At(link, "/pool") || At(link, "/chess") || At(link, "/chicago") || At(link, "/hitster") || At(link, "/ordspel") || At(link, "/trivia") || At(link, "/spray")) return NotificationCategory.Games;
        if (At(link, "/inventory") || At(link, "/trades") || At(link, "/tradeup")) return NotificationCategory.Items;
        if (At(link, "/splitg")) return NotificationCategory.Challenge;
        if (At(link, "/dookie")) return NotificationCategory.Fun;
        if (At(link, "/checkin") || At(link, "/pings")) return NotificationCategory.Pings;
        if (At(link, "/friends")) return NotificationCategory.Friends;
        return NotificationCategory.None;
    }
}

/// <summary>What a person wants to hear about, and when. A person with no saved choices gets everything, except that friends are not told where they check in.</summary>
public sealed class NotificationPreference
{
    private NotificationPreference() { }

    public UserId UserId { get; private set; }
    /// <summary>The categories that are turned off.</summary>
    public NotificationCategory Muted { get; private set; }
    /// <summary>Quiet hours (Swedish time): no push, only the inbox. Both null means no quiet hours.</summary>
    public int? QuietFromHour { get; private set; }
    public int? QuietToHour { get; private set; }
    /// <summary>Whether friends are told when this person checks in at a bar. Off until the person turns it on.</summary>
    public bool ShareCheckIns { get; private set; }

    public static NotificationPreference Default(UserId user) => new() { UserId = user };

    public void Set(NotificationCategory muted, int? quietFrom, int? quietTo, bool shareCheckIns)
    {
        Muted = muted & NotificationCategory.All & ~NotificationCategory.Fun;   // the jokes cannot be turned off
        var both = quietFrom is >= 0 and <= 23 && quietTo is >= 0 and <= 23 && quietFrom != quietTo;
        (QuietFromHour, QuietToHour) = both ? (quietFrom, quietTo) : (null, null);
        ShareCheckIns = shareCheckIns;
    }

    public bool IsMuted(NotificationCategory category) => category != NotificationCategory.None && category != NotificationCategory.Fun && (Muted & category) != 0;

    /// <summary>True inside the quiet hours. They may run over midnight, such as 23 to 8.</summary>
    public bool IsQuiet(DateTimeOffset now)
    {
        if (QuietFromHour is not { } from || QuietToHour is not { } to) return false;
        var hour = SwedenTime.Hour(now);
        return from < to ? hour >= from && hour < to : hour >= from || hour < to;
    }
}

/// <summary>Swedish clock time, which is what people mean by "at night".</summary>
public static class SwedenTime
{
    private static readonly TimeZoneInfo Zone = Find();

    public static int Hour(DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, Zone).Hour;

    /// <summary>The calendar year in Sweden, which is what people mean by "this year" (a game won just after midnight on New Year's Day is the new year's).</summary>
    public static int Year(DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, Zone).Year;

    /// <summary>The moment as Swedish wall-clock time, for showing to people.</summary>
    public static DateTimeOffset Local(DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, Zone);

    /// <summary>Today's date in Sweden.</summary>
    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);

    private static TimeZoneInfo Find()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm"); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    public static string Label(int hour) => hour.ToString("00", CultureInfo.InvariantCulture) + ":00";
}

public interface INotificationPreferenceRepository
{
    Task<NotificationPreference?> GetAsync(UserId user, CancellationToken ct = default);
    Task AddAsync(NotificationPreference preference, CancellationToken ct = default);
    Task<IReadOnlyDictionary<UserId, NotificationPreference>> GetManyAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
}
