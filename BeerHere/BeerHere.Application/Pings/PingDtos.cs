using BeerHere.Application.Friends;
using BeerHere.Domain.Pings;

namespace BeerHere.Application.Pings;

public sealed record CreatePingCommand(
    string VenueName,
    string? VenueAddress,
    DateTimeOffset StartsAt,
    string? Message,
    PingAudience Audience,
    double? VenueLatitude = null,
    double? VenueLongitude = null,
    string? VenueExternalId = null);

/// <summary>Why the viewer sees a ping.</summary>
public enum PingOrigin { Mine, Friend, Nearby }

public sealed record PingView(
    PingId Id,
    UserSummary Creator,
    bool IsMine,
    PingOrigin Origin,
    string VenueName,
    string? VenueAddress,
    double? VenueLatitude,
    double? VenueLongitude,
    DateTimeOffset StartsAt,
    string? Message,
    PingAudience Audience,
    IReadOnlyList<string> GoingNames,
    int MaybeCount,
    ResponseKind? MyResponse);
