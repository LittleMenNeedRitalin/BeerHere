using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

public sealed class Ping : AggregateRoot<PingId>
{
    public const int MessageMaxLength = 280;

    private readonly List<PingResponse> _responses = [];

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
    public IReadOnlyCollection<PingResponse> Responses => _responses.AsReadOnly();

    public static Ping Create(UserId creator, Venue venue, DateTimeOffset startsAt, string? message,
        PingAudience audience, DateTimeOffset now)
    {
        if (startsAt <= now)
            throw new DomainException("Tiden måste ligga i framtiden.");

        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MessageMaxLength })
            throw new DomainException($"Meddelandet får vara högst {MessageMaxLength} tecken.");

        if (audience is PingAudience.Random or PingAudience.FriendsAndRandom && venue.Position is null)
            throw new DomainException("Välj en bar på kartan för att pinga andra i närheten.");

        var ping = new Ping(PingId.New(), creator, venue, startsAt, message, audience, now);
        ping.Raise(new PingCreated(ping.Id, creator, audience, now));
        return ping;
    }

    public bool SentToFriends => Audience is PingAudience.Friends or PingAudience.FriendsAndRandom;
    public bool SentToRandom => Audience is PingAudience.Random or PingAudience.FriendsAndRandom;

    public bool IsActive(DateTimeOffset now) => Status == PingStatus.Open && StartsAt > now;

    public ResponseKind? ResponseOf(UserId user) =>
        _responses.FirstOrDefault(r => r.UserId == user)?.Kind;

    /// <summary>Records or replaces the user's answer. Whether the user may see the ping is decided by the caller.</summary>
    public void Respond(UserId responder, ResponseKind kind, DateTimeOffset now)
    {
        if (responder == CreatorId)
            throw new DomainException("Du kan inte svara på din egen ping.");
        if (!IsActive(now))
            throw new DomainException("Pingen är inte längre aktiv.");

        var existing = _responses.FirstOrDefault(r => r.UserId == responder);
        if (existing is null) _responses.Add(new PingResponse(responder, kind, now));
        else existing.Change(kind, now);

        Raise(new PingResponded(Id, responder, kind, now));
    }

    public void Cancel(UserId actor, DateTimeOffset now)
    {
        if (actor != CreatorId)
            throw new DomainException("Bara skaparen kan avbryta pingen.");
        if (Status == PingStatus.Cancelled)
            throw new DomainException("Pingen är redan avbruten.");
        Status = PingStatus.Cancelled;
        Raise(new PingCancelled(Id, now));
    }
}
