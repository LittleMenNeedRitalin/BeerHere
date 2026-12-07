using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Friendships;

public sealed class Friendship : AggregateRoot<FriendshipId>
{
    private Friendship() { }

    private Friendship(FriendshipId id, UserId requester, UserId addressee, DateTimeOffset now) : base(id)
    {
        RequesterId = requester;
        AddresseeId = addressee;
        Status = FriendshipStatus.Pending;
        CreatedAt = now;
    }

    public UserId RequesterId { get; private set; }
    public UserId AddresseeId { get; private set; }
    public FriendshipStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Friendship Request(UserId requester, UserId addressee, DateTimeOffset now)
    {
        if (requester == addressee)
            throw new DomainException("Du är redan din egen vän. Hitta någon annan att lägga till!");
        var f = new Friendship(FriendshipId.New(), requester, addressee, now);
        f.Raise(new FriendRequestSent(f.Id, requester, addressee, now));
        return f;
    }

    /// <summary>
    /// A friendship that starts as accepted, because the inviter shared a personal invite link and the
    /// other person chose to use it. Only the "accepted" event is raised (the inviter hears about it).
    /// </summary>
    public static Friendship CreateAccepted(UserId inviter, UserId invitee, DateTimeOffset now)
    {
        if (inviter == invitee)
            throw new DomainException("Du är redan din egen vän. Hitta någon annan att lägga till!");
        var f = new Friendship(FriendshipId.New(), inviter, invitee, now) { Status = FriendshipStatus.Accepted };
        f.Raise(new FriendRequestAccepted(f.Id, inviter, invitee, now));
        return f;
    }

    /// <summary>A pending request between the two exists, and one of them just used the other's invite link.</summary>
    public void AcceptViaInvite(DateTimeOffset now)
    {
        if (Status != FriendshipStatus.Pending)
            throw new DomainException("Den förfrågan är redan besvarad.");
        Status = FriendshipStatus.Accepted;
        Raise(new FriendRequestAccepted(Id, RequesterId, AddresseeId, now));
    }

    public bool Involves(UserId user) => RequesterId == user || AddresseeId == user;

    public UserId OtherParty(UserId user) =>
        user == RequesterId ? AddresseeId :
        user == AddresseeId ? RequesterId :
        throw new DomainException("Den personen är inte med i den här vänskapen.");

    public void Accept(UserId actor, DateTimeOffset now)
    {
        EnsureAddresseeCanRespond(actor);
        Status = FriendshipStatus.Accepted;
        Raise(new FriendRequestAccepted(Id, RequesterId, AddresseeId, now));
    }

    public void Decline(UserId actor)
    {
        EnsureAddresseeCanRespond(actor);
        Status = FriendshipStatus.Declined;
    }

    private void EnsureAddresseeCanRespond(UserId actor)
    {
        if (actor != AddresseeId)
            throw new DomainException("Det är den som fått förfrågan som svarar på den.");
        if (Status != FriendshipStatus.Pending)
            throw new DomainException("Den förfrågan är redan besvarad.");
    }
}
