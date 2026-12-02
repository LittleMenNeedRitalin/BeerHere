using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Social;

/// <summary>A reaction (one emoji) on a check-in photo. One per person and photo; pressing the same emoji again removes it.</summary>
public sealed class StampReaction
{
    public static readonly IReadOnlyList<string> Allowed = ["🍻", "❤️", "😂", "🔥", "👍"];
    public const int EmojiMaxLength = 16;

    private StampReaction() { }

    public Guid StampId { get; private set; }
    public UserId UserId { get; private set; }
    public string Emoji { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }

    public static StampReaction Create(Guid stampId, UserId user, string emoji, DateTimeOffset now)
    {
        if (!Allowed.Contains(emoji)) throw new DomainException("Den reaktionen finns inte.");
        return new StampReaction { StampId = stampId, UserId = user, Emoji = emoji, CreatedAt = now };
    }

    public void Change(string emoji, DateTimeOffset now)
    {
        if (!Allowed.Contains(emoji)) throw new DomainException("Den reaktionen finns inte.");
        Emoji = emoji;
        CreatedAt = now;
    }
}

public interface IStampReactionRepository
{
    Task<IReadOnlyList<StampReaction>> ListForStampsAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default);
    Task<StampReaction?> FindAsync(Guid stampId, UserId user, CancellationToken ct = default);
    Task AddAsync(StampReaction reaction, CancellationToken ct = default);
    void Remove(StampReaction reaction);
}

public enum ArrivalKind { OnTheWay, Here }

/// <summary>"I'm on my way" / "I'm here" for someone taking part in a ping. One per person and ping.</summary>
public sealed class PingArrival
{
    private PingArrival() { }

    public Guid PingId { get; private set; }
    public UserId UserId { get; private set; }
    public ArrivalKind Kind { get; private set; }
    public DateTimeOffset At { get; private set; }

    public static PingArrival Create(Guid pingId, UserId user, ArrivalKind kind, DateTimeOffset now) =>
        new() { PingId = pingId, UserId = user, Kind = kind, At = now };

    public void Change(ArrivalKind kind, DateTimeOffset now) { Kind = kind; At = now; }
}

public interface IPingArrivalRepository
{
    Task<IReadOnlyList<PingArrival>> ListForPingsAsync(IReadOnlyCollection<Guid> pingIds, CancellationToken ct = default);
    Task<PingArrival?> FindAsync(Guid pingId, UserId user, CancellationToken ct = default);
    Task AddAsync(PingArrival arrival, CancellationToken ct = default);
    void Remove(PingArrival arrival);
}

/// <summary>A person in a friend group.</summary>
public sealed class FriendGroupMember : Entity<Guid>
{
    private FriendGroupMember() { }
    internal FriendGroupMember(UserId user) : base(Guid.NewGuid()) => UserId = user;
    public UserId UserId { get; private set; }
}

/// <summary>A named set of friends ("Torsdagsgänget") that can be picked in one tap when pinging. Private to its owner.</summary>
public sealed class FriendGroup : AggregateRoot<Guid>
{
    public const int NameMaxLength = 30;
    public const int MaxMembers = 50;
    public const int MaxPerOwner = 20;

    private readonly List<FriendGroupMember> _members = [];

    private FriendGroup() { }
    private FriendGroup(UserId owner, string name, DateTimeOffset now) : base(Guid.NewGuid())
    {
        OwnerId = owner;
        Name = name;
        CreatedAt = now;
    }

    public UserId OwnerId { get; private set; }
    public string Name { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyCollection<FriendGroupMember> Members => _members.AsReadOnly();

    public static FriendGroup Create(UserId owner, string name, IReadOnlyCollection<UserId> members, DateTimeOffset now)
    {
        var group = new FriendGroup(owner, Guard.NotBlank(name, "Gruppens namn", NameMaxLength), now);
        group.SetMembers(members);
        return group;
    }

    public void Update(string name, IReadOnlyCollection<UserId> members)
    {
        Name = Guard.NotBlank(name, "Gruppens namn", NameMaxLength);
        SetMembers(members);
    }

    private void SetMembers(IReadOnlyCollection<UserId> members)
    {
        var wanted = members.Distinct().ToList();
        if (wanted.Contains(OwnerId)) throw new DomainException("Du kan inte lägga dig själv i gruppen.");
        if (wanted.Count == 0) throw new DomainException("Välj minst en vän till gruppen.");
        if (wanted.Count > MaxMembers) throw new DomainException($"En grupp får ha högst {MaxMembers} vänner.");

        _members.RemoveAll(m => !wanted.Contains(m.UserId));
        foreach (var user in wanted.Where(u => _members.All(m => m.UserId != u)))
            _members.Add(new FriendGroupMember(user));
    }
}

public interface IFriendGroupRepository
{
    Task<IReadOnlyList<FriendGroup>> ListForOwnerAsync(UserId owner, CancellationToken ct = default);
    Task<FriendGroup?> GetAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(FriendGroup group, CancellationToken ct = default);
    void Remove(FriendGroup group);
}
