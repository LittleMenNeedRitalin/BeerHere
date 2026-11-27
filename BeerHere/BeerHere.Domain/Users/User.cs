using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Users;

public sealed class User : AggregateRoot<UserId>
{
    public const int MinimumAge = 18;
    public const int DisplayNameMaxLength = 50;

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

    public void UpdatePosition(GeoPosition position, DateTimeOffset now)
    {
        LastKnownPosition = position;
        PositionUpdatedAt = now;
    }

    public static int AgeOn(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        return dateOfBirth > today.AddYears(-age) ? age - 1 : age;
    }
}
