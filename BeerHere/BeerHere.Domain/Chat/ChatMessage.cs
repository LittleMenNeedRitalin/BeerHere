using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Chat;

/// <summary>A message between two friends. Only one-to-one chat; whether the two may talk is checked by the application layer.</summary>
public sealed class ChatMessage : AggregateRoot<Guid>
{
    public const int TextMaxLength = 1000;

    private ChatMessage() { }

    private ChatMessage(UserId sender, UserId recipient, string text, DateTimeOffset now) : base(Guid.NewGuid())
    {
        SenderId = sender;
        RecipientId = recipient;
        Text = text;
        SentAt = now;
    }

    public UserId SenderId { get; private set; }
    public UserId RecipientId { get; private set; }
    public string Text { get; private set; } = "";
    public DateTimeOffset SentAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    public bool IsRead => ReadAt is not null;

    public static ChatMessage Send(UserId sender, UserId recipient, string text, DateTimeOffset now)
    {
        if (sender == recipient) throw new DomainException("Det blir lite ensamt att skriva till sig själv. Välj någon annan!");
        return new ChatMessage(sender, recipient, Guard.NotBlank(text, "Meddelandet", TextMaxLength), now);
    }

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;
}

public interface IChatRepository
{
    /// <summary>The conversation between two people, newest last, at most <paramref name="take"/> latest messages.</summary>
    Task<IReadOnlyList<ChatMessage>> ListConversationAsync(UserId a, UserId b, int take, CancellationToken ct = default);

    /// <summary>The user's most recent messages in any conversation (sent or received), newest first.</summary>
    Task<IReadOnlyList<ChatMessage>> ListRecentAsync(UserId user, int take, CancellationToken ct = default);

    /// <summary>Unread messages to the user, as (sender, count).</summary>
    Task<IReadOnlyDictionary<UserId, int>> UnreadBySenderAsync(UserId user, CancellationToken ct = default);

    Task<int> CountSentSinceAsync(UserId sender, DateTimeOffset since, CancellationToken ct = default);

    /// <summary>Marks everything <paramref name="partner"/> sent to <paramref name="reader"/> as read.</summary>
    Task MarkReadAsync(UserId reader, UserId partner, DateTimeOffset now, CancellationToken ct = default);

    Task AddAsync(ChatMessage message, CancellationToken ct = default);
}
