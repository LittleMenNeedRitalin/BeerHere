using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Pings;

public sealed record PingCreated(PingId PingId, UserId Creator, PingAudience Audience, DateTimeOffset OccurredOn) : IDomainEvent;
public sealed record PingResponded(PingId PingId, UserId Responder, ResponseKind Kind, DateTimeOffset OccurredOn) : IDomainEvent;
public sealed record PingCancelled(PingId PingId, DateTimeOffset OccurredOn) : IDomainEvent;
