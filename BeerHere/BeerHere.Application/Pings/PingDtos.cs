using BeerHere.Application.Friends;
using BeerHere.Application.Stamps;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Social;

namespace BeerHere.Application.Pings;

public sealed record CreatePingCommand(
    string VenueName,
    string? VenueAddress,
    DateTimeOffset StartsAt,
    string? Message,
    PingAudience Audience,
    double? VenueLatitude = null,
    double? VenueLongitude = null,
    string? VenueExternalId = null,
    /// <summary>Pick specific friends. Empty or null sends to all friends (when the audience includes friends).</summary>
    IReadOnlyList<Guid>? RecipientIds = null);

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
    ResponseKind? MyResponse,
    /// <summary>For pings from strangers: roughly how far the bar is from the viewer's last shared position.</summary>
    double? DistanceKm = null,
    /// <summary>For your own pings sent to chosen friends: their names. Empty when it went to all friends.</summary>
    IReadOnlyList<string>? RecipientNames = null,
    /// <summary>The viewer's own answer text, if any.</summary>
    string? MyComment = null,
    /// <summary>Everyone's answers. "No" answers are only shown to the creator and to the person who gave them.</summary>
    IReadOnlyList<PingReply>? Replies = null,
    /// <summary>Who is on their way / here. Only filled in for people taking part in the ping.</summary>
    IReadOnlyList<ArrivalView>? Arrivals = null,
    ArrivalKind? MyArrival = null,
    /// <summary>The viewer takes part and it is time to say "on my way" / "here".</summary>
    bool CanArrive = false,
    /// <summary>The viewer is on the ping and can add friends of their own to it.</summary>
    bool CanInvite = false,
    /// <summary>Who was added afterwards, for the people on the ping.</summary>
    IReadOnlyList<string>? GuestNames = null);

/// <summary>What a calendar file for a ping is made of.</summary>
public sealed record CalendarEntry(Guid PingId, string Title, string Location, string? Description, DateTimeOffset Start, DateTimeOffset End);

/// <summary>ProfileId is set when the answerer is one of the viewer's friends, so their profile can be opened.</summary>
public sealed record PingReply(string Name, ResponseKind Kind, string? Comment, Guid? ProfileId = null);

/// <summary>What the answer buttons send: Going / Maybe / No, with an optional text of your own.</summary>
public sealed record PingAnswer(ResponseKind Kind, string? Comment);
