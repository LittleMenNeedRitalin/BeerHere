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

    /// <summary>The app owner. Shown on the profile, and hands out the free beers for inviting friends.</summary>
    /// <summary>The highest rank number the user has been told about (null until the first check, which stays silent).</summary>
    public int? AnnouncedRank { get; private set; }
    public void SetAnnouncedRank(int rank) => AnnouncedRank = rank;

    /// <summary>Coins for betting on games between friends. They have no value outside the app and cannot be bought or paid out.</summary>
    public const int StartingCoins = 100;

    /// <summary>The computer opponent in pool plays as this user. It is not a real person, cannot be found or befriended and has no login.</summary>
    public static readonly UserId BotId = new(new Guid("b07b07b0-0000-4000-8000-00000000b07b"));
    public int Coins { get; private set; } = StartingCoins;

    public bool CanAfford(int coins) => coins <= Coins;

    public void TakeCoins(int coins)
    {
        if (coins < 0 || coins > Coins) throw new DomainException("Du har inte tillräckligt med mynt.");
        Coins -= coins;
    }

    /// <summary>The cue and the table cloth the user plays with (ids of items in their inventory).</summary>
    public Guid? CueItemId { get; private set; }
    public Guid? FeltItemId { get; private set; }
    public void EquipCue(Guid? itemId) => CueItemId = itemId;
    public void EquipFelt(Guid? itemId) => FeltItemId = itemId;

    /// <summary>Up to three items the user shows off on their profile (ids separated by commas).</summary>
    public const int MaxShowcase = 3;
    public string Showcase { get; private set; } = "";
    public IReadOnlyList<Guid> ShowcaseIds => Showcase.Length == 0 ? [] : Showcase.Split(',').Select(Guid.Parse).ToList();

    public void SetShowcase(IEnumerable<Guid> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count > MaxShowcase) throw new DomainException($"Du kan ha högst {MaxShowcase} favoriter.");
        Showcase = string.Join(',', list);
    }

    public void GiveCoins(int coins)
    {
        if (coins < 0) throw new DomainException("Beloppet blev konstigt. Testa ett annat.");
        Coins += coins;
    }

    public bool IsSuperAdmin { get; private set; }
    public void MakeSuperAdmin() => IsSuperAdmin = true;

    /// <summary>Part of the owner's inner circle: the dookie joke, the secret map and the gothic look. Only the owner can change it (never decided by a display name).</summary>
    public bool InnerCircle { get; private set; }
    public void SetInnerCircle(bool value) { InnerCircle = value; if (!value) GothicFromStart = false; }

    /// <summary>Has the gothic look switched on from the start, until they choose otherwise. Only for people in the inner circle.</summary>
    public bool GothicFromStart { get; private set; }
    public void SetGothicFromStart(bool value) => GothicFromStart = value && InnerCircle;

    /// <summary>Has the dachshund look (a drawn-only theme, see app.css). Only the owner can give it, by id, never by display name.</summary>
    public bool DachshundTheme { get; private set; }
    public void SetDachshundTheme(bool value) => DachshundTheme = value;

    /// <summary>May play the daily language puzzles ("Dagens språk", Lingo). Only the owner can give it, by id, never by display name.</summary>
    public bool LingoAccess { get; private set; }
    public void SetLingoAccess(bool value) => LingoAccess = value;

    public GeoPosition? LastKnownPosition { get; private set; }
    public DateTimeOffset? PositionUpdatedAt { get; private set; }

    /// <summary>Short code in the user's personal invite link, e.g. /invite/k3m9x2ab. Created when first needed.</summary>
    public string? InviteCode { get; private set; }

    /// <summary>"Sugen!" and similar. Only counts while <see cref="StatusExpiresAt"/> is in the future; use <see cref="ActiveStatus"/>.</summary>
    public UserStatus Status { get; private set; }
    public DateTimeOffset? StatusExpiresAt { get; private set; }

    /// <summary>When the profile picture last changed. Null = no picture. The image itself is stored separately.</summary>
    public DateTimeOffset? AvatarUpdatedAt { get; private set; }

    public static readonly TimeSpan StatusLifetime = TimeSpan.FromHours(6);
    public const int InviteCodeLength = 8;

    public static User Register(UserId id, string displayName, DateOnly dateOfBirth, DateOnly today)
    {
        if (AgeOn(dateOfBirth, today) < MinimumAge)
            throw new DomainException($"Du måste vara minst {MinimumAge} år.");
        var user = new User(id, Guard.NotBlank(displayName, "Visningsnamn", DisplayNameMaxLength), dateOfBirth);
        user.InviteCode = GenerateInviteCode();
        return user;
    }

    /// <summary>Random code without easily confused characters (no 0/o, 1/l/i).</summary>
    public static string GenerateInviteCode()
    {
        const string alphabet = "23456789abcdefghjkmnpqrstuvwxyz";
        return string.Create(InviteCodeLength, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        });
    }

    /// <summary>Gives users created before invite links existed a code.</summary>
    public string EnsureInviteCode()
    {
        InviteCode ??= GenerateInviteCode();
        return InviteCode;
    }

    /// <summary>When the user last set "Sugen!". Used so friends are not notified over and over.</summary>
    public DateTimeOffset? LastThirstyAt { get; private set; }

    /// <summary>Minimum time between two "X is thirsty" announcements to friends.</summary>
    public static readonly TimeSpan ThirstyAnnounceCooldown = TimeSpan.FromHours(2);

    /// <summary>Sets the status. Returns true when friends should be told (thirsty, and not announced recently).</summary>
    public bool SetStatus(UserStatus status, DateTimeOffset now)
    {
        Status = status;
        StatusExpiresAt = status == UserStatus.None ? null : now + StatusLifetime;

        if (status != UserStatus.Thirsty) return false;
        var announce = LastThirstyAt is null || now - LastThirstyAt >= ThirstyAnnounceCooldown;
        if (announce) LastThirstyAt = now;
        return announce;
    }

    public UserStatus ActiveStatus(DateTimeOffset now) =>
        Status != UserStatus.None && StatusExpiresAt is { } until && until > now ? Status : UserStatus.None;

    public void MarkAvatarChanged(DateTimeOffset now) => AvatarUpdatedAt = now;
    public void ClearAvatar() => AvatarUpdatedAt = null;
    public long? AvatarVersion => AvatarUpdatedAt?.UtcTicks;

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
