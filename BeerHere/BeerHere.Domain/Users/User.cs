using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Users;

public sealed class User : AggregateRoot<UserId>
{
    public const int MinimumAge = 18;
    public const int DisplayNameMaxLength = 50;
    public const int DefaultRandomRadiusKm = 5;
    public const int MinRandomRadiusKm = 1;
    public const int MaxRandomRadiusKm = 25;

    /// <summary>Stored positions are rounded to about 500 m, so exact whereabouts are never kept.</summary>
    public const double PositionGridDegrees = 0.005;
    public static readonly TimeSpan PositionMaxAge = TimeSpan.FromHours(12);

    private User() { }

    private User(UserId id, string displayName, DateOnly dateOfBirth) : base(id)
    {
        DisplayName = displayName;
        DateOfBirth = dateOfBirth;
    }

    public string DisplayName { get; private set; } = string.Empty;
    public DateOnly DateOfBirth { get; private set; }

    /// <summary>Opt-in: whether the user may receive pings from non-friends.</summary>
    public bool OpenToRandom { get; private set; }

    /// <summary>How far from a bar the user is willing to be pinged by strangers.</summary>
    public int RandomRadiusKm { get; private set; } = DefaultRandomRadiusKm;

    /// <summary>Set automatically when several people report the user. Blocks sending pings to strangers.</summary>
    public bool RandomPingsRestricted { get; private set; }

    public GeoPosition? LastKnownPosition { get; private set; }
    public DateTimeOffset? PositionUpdatedAt { get; private set; }

    public static User Register(UserId id, string displayName, DateOnly dateOfBirth, DateOnly today)
    {
        if (AgeOn(dateOfBirth, today) < MinimumAge)
            throw new DomainException($"Du måste vara minst {MinimumAge} år.");
        return new User(id, Guard.NotBlank(displayName, "Visningsnamn", DisplayNameMaxLength), dateOfBirth);
    }

    public void Rename(string displayName) =>
        DisplayName = Guard.NotBlank(displayName, "Visningsnamn", DisplayNameMaxLength);

    public void SetOpenToRandom(bool open) => OpenToRandom = open;

    public void SetRandomRadius(int km)
    {
        if (km is < MinRandomRadiusKm or > MaxRandomRadiusKm)
            throw new DomainException($"Avståndet måste vara mellan {MinRandomRadiusKm} och {MaxRandomRadiusKm} km.");
        RandomRadiusKm = km;
    }

    public void RestrictRandomPings() => RandomPingsRestricted = true;
    public void LiftRandomRestriction() => RandomPingsRestricted = false;

    public void UpdatePosition(GeoPosition position, DateTimeOffset now)
    {
        LastKnownPosition = position.Coarsen(PositionGridDegrees);
        PositionUpdatedAt = now;
    }

    /// <summary>
    /// Whether a ping at the venue may reach this user as a random ping: they opted in,
    /// shared a recent position, and are within the distance they chose.
    /// </summary>
    public bool IsReachableForRandom(GeoPosition venue, DateTimeOffset now) =>
        OpenToRandom
        && LastKnownPosition is not null
        && PositionUpdatedAt is { } at && now - at <= PositionMaxAge
        && LastKnownPosition.DistanceKmTo(venue) <= RandomRadiusKm;

    public static int AgeOn(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        return dateOfBirth > today.AddYears(-age) ? age - 1 : age;
    }
}
