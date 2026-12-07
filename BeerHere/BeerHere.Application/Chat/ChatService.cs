
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Chat;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Chat;

public sealed record ChatLine(Guid Id, bool Mine, string Text, DateTimeOffset SentAt, bool IsRead);

public sealed record ConversationSummary(UserSummary Friend, string? LastText, bool LastWasMine, DateTimeOffset? LastAt, int Unread);

public sealed class ChatService(
    IChatRepository chat,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>At most this many messages per minute from one person (stops floods).</summary>
    public const int MaxMessagesPerMinute = 20;
    public const int ThreadSize = 100;

    public async Task SendAsync(UserId sender, UserId recipient, string text, CancellationToken ct = default)
    {
        await EnsureMayChatAsync(sender, recipient, ct);
        var now = clock.GetUtcNow();
        if (await chat.CountSentSinceAsync(sender, now.AddMinutes(-1), ct) >= MaxMessagesPerMinute)
            throw new DomainException("Oj, vilken fart! Ta en liten paus innan du skriver mer.");

        var message = ChatMessage.Send(sender, recipient, text, now);
        await chat.AddAsync(message, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var name = (await users.GetAsync(sender, ct))?.DisplayName ?? "Någon";
        var preview = message.Text.Length <= 140 ? message.Text : message.Text[..140] + "…";
        await notifications.NotifyAsync(recipient, NotificationKind.Chat, name, preview, $"/chat/{sender.Value}", ct);
    }

    /// <summary>The conversation with a friend. Opening it marks their messages as read.</summary>
    public async Task<IReadOnlyList<ChatLine>> OpenAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        await EnsureMayChatAsync(me, friend, ct);
        await chat.MarkReadAsync(me, friend, clock.GetUtcNow(), ct);
        await notifications.MarkReadForLinkAsync(me, $"/chat/{friend.Value}", ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (await chat.ListConversationAsync(me, friend, ThreadSize, ct))
            .Select(m => new ChatLine(m.Id, m.SenderId == me, m.Text, m.SentAt, m.IsRead)).ToList();
    }

    /// <summary>All friends, with the conversations that have messages first (newest on top).</summary>
    public async Task<IReadOnlyList<ConversationSummary>> ListConversationsAsync(UserId me, CancellationToken ct = default)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        var friendIds = (await friendships.ListFriendIdsAsync(me, ct)).Where(f => !blocked.Contains(f)).ToList();
        var now = clock.GetUtcNow();
        var people = (await users.GetManyAsync(friendIds, ct)).ToDictionary(u => u.Id);

        var last = (await chat.ListRecentAsync(me, 500, ct))
            .GroupBy(m => m.SenderId == me ? m.RecipientId : m.SenderId)
            .ToDictionary(g => g.Key, g => g.First());   // newest first, so First is the latest
        var unread = await chat.UnreadBySenderAsync(me, ct);

        return friendIds.Where(people.ContainsKey).Select(id =>
            {
                last.TryGetValue(id, out var m);
                return new ConversationSummary(UserSummary.From(people[id], now), m?.Text, m?.SenderId == me, m?.SentAt,
                    unread.GetValueOrDefault(id));
            })
            .OrderByDescending(c => c.LastAt is not null).ThenByDescending(c => c.LastAt).ThenBy(c => c.Friend.DisplayName)
            .ToList();
    }

    public async Task<UserSummary> GetFriendAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        await EnsureMayChatAsync(me, friend, ct);
        var user = await users.GetAsync(friend, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        return UserSummary.From(user, clock.GetUtcNow());
    }

    /// <summary>Chat is for friends who have not blocked each other.</summary>
    private async Task EnsureMayChatAsync(UserId a, UserId b, CancellationToken ct)
    {
        if (a == b) throw new DomainException("Det blir lite ensamt att skriva till sig själv. Välj någon annan!");
        var friendship = await friendships.FindActiveBetweenAsync(a, b, ct);
        if (friendship?.Status != FriendshipStatus.Accepted)
            throw new DomainException("Chatten är till för dina vänner. Lägg till personen först.");
        if (await safety.IsBlockedEitherWayAsync(a, b, ct))
            throw new DomainException("Den här chatten går tyvärr inte att öppna.");
    }
}
