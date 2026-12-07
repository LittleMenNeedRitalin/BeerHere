using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

public sealed class Ping : AggregateRoot<PingId>
{
    public const int MessageMaxLength = 280;
    public const int MaxRecipients = 50;

    private readonly List<PingResponse> _responses = [];
    private readonly List<PingRecipient> _recipients = [];

    private Ping() { }

    private Ping(PingId id, UserId creator, Venue venue, DateTimeOffset startsAt, string? message,
        PingAudience audience, DateTimeOffset now) : base(id)
    {
        CreatorId = creator;
        Venue = venue;
        StartsAt = startsAt;
        Message = message;
        Audience = audience;
        Status = PingStatus.Open;
        CreatedAt = now;
    }

    public UserId CreatorId { get; private set; }
    public Venue Venue { get; private set; } = null!;
    public DateTimeOffset StartsAt { get; private set; }
    public string? Message { get; private set; }
    public PingAudience Audience { get; private set; }
    public PingStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the "check in now" reminder was sent to the people going. Null = not yet.</summary>
    public DateTimeOffset? CheckInPromptedAt { get; private set; }

    /// <summary>Check-in is possible from this long before the start until this long after it.</summary>
    public static readonly TimeSpan CheckInBefore = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CheckInAfter = TimeSpan.FromHours(3);
    public IReadOnlyCollection<PingResponse> Responses => _responses.AsReadOnly();

    /// <summary>The friends picked for this ping. Empty means all of the creator's friends.</summary>
    public IReadOnlyCollection<PingRecipient> Recipients => _recipients.AsReadOnly();

    public static Ping Create(UserId creator, Venue venue, DateTimeOffset startsAt, string? message,
        PingAudience audience, DateTimeOffset now, IReadOnlyCollection<UserId>? recipients = null)
    {
        if (startsAt <= now)
            throw new DomainException("Välj en tid som inte redan har varit.");

        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MessageMaxLength })
            throw new DomainException($"Meddelandet får vara högst {MessageMaxLength} tecken.");

        if (audience is PingAudience.Random or PingAudience.FriendsAndRandom && venue.Position is null)
            throw new DomainException("Välj en bar på kartan, så kan vi pinga folk i närheten.");

        var picked = (recipients ?? []).Distinct().ToList();
        if (picked.Count > 0)
        {
            if (audience != PingAudience.Friends)
                throw new DomainException("Välj antingen utvalda vänner eller folk i närheten, inte båda.");
            if (picked.Contains(creator))
                throw new DomainException("Du är redan med, välj någon annan.");
            if (picked.Count > MaxRecipients)
                throw new DomainException($"Du kan välja högst {MaxRecipients} vänner.");
        }

        var ping = new Ping(PingId.New(), creator, venue, startsAt, message, audience, now);
        ping._recipients.AddRange(picked.Select(u => new PingRecipient(u)));
        ping.Raise(new PingCreated(ping.Id, creator, audience, now));
        return ping;
    }

    public bool SentToFriends => Audience is PingAudience.Friends or PingAudience.FriendsAndRandom;
    /// <summary>Was the ping sent to this particular friend? Whether they really are friends is checked by the caller.</summary>
    public bool IsSentToFriend(UserId friend) =>
        SentToFriends && (_recipients.Count == 0 || _recipients.Any(r => r.UserId == friend));

    public bool SentToRandom => Audience is PingAudience.Random or PingAudience.FriendsAndRandom;

    public bool IsActive(DateTimeOffset now) => Status == PingStatus.Open && StartsAt > now;

    public bool IsCheckInOpen(DateTimeOffset now) =>
        Status == PingStatus.Open && Venue.ExternalId is not null && now >= StartsAt - CheckInBefore && now <= StartsAt + CheckInAfter;

    /// <summary>The creator and everyone who said "Going" are the ones who can check in.</summary>
    public bool IsParticipant(UserId user) =>
        user == CreatorId || _responses.Any(r => r.UserId == user && r.Kind == ResponseKind.Going);

    public IReadOnlyList<UserId> Participants() =>
        _responses.Where(r => r.Kind == ResponseKind.Going).Select(r => r.UserId).Append(CreatorId).Distinct().ToList();

    public void MarkCheckInPrompted(DateTimeOffset now) => CheckInPromptedAt ??= now;

    public ResponseKind? ResponseOf(UserId user) =>
        _responses.FirstOrDefault(r => r.UserId == user)?.Kind;

    public string? CommentOf(UserId user) =>
        _responses.FirstOrDefault(r => r.UserId == user)?.Comment;

    /// <summary>Records or replaces the user's answer. Whether the user may see the ping is decided by the caller.</summary>
    public void Respond(UserId responder, ResponseKind kind, DateTimeOffset now, string? comment = null)
    {
        if (responder == CreatorId)
            throw new DomainException("Det är din egen ping, så du är redan på väg.");
        if (!IsActive(now))
            throw new DomainException("Pingen är över.");

        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (comment is { Length: > PingResponse.CommentMaxLength })
            throw new DomainException($"Svaret får vara högst {PingResponse.CommentMaxLength} tecken.");

        var existing = _responses.FirstOrDefault(r => r.UserId == responder);
        if (existing is null) _responses.Add(new PingResponse(responder, kind, now, comment));
        else existing.Change(kind, now, comment);

        Raise(new PingResponded(Id, responder, kind, now, comment));
    }

    public void Cancel(UserId actor, DateTimeOffset now)
    {
        if (actor != CreatorId)
            throw new DomainException("Det är bara den som skapade pingen som kan avbryta den.");
        if (Status == PingStatus.Cancelled)
            throw new DomainException("Pingen är redan avbruten.");
        Status = PingStatus.Cancelled;
        Raise(new PingCancelled(Id, now));
    }
}
