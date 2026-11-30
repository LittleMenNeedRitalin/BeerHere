using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Badges;

/// <summary>
/// A collected stamp: the user was at a bar on a given day (a ping there started, and they and someone else were in).
/// One stamp per user, bar and day.
/// </summary>
public sealed class BarStamp : AggregateRoot<Guid>
{
    public const int BarIdMaxLength = 60;
    public const int BarNameMaxLength = 100;

    private BarStamp() { }

    private BarStamp(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, Guid? pingId) : base(Guid.NewGuid())
    {
        UserId = user;
        BarId = barId;
        BarName = barName;
        Day = day;
        StampedAt = now;
        PingId = pingId;
    }

    public UserId UserId { get; private set; }

    /// <summary>The bar's external id, e.g. "osm:node/123".</summary>
    public string BarId { get; private set; } = "";
    public string BarName { get; private set; } = "";
    public DateOnly Day { get; private set; }
    public DateTimeOffset StampedAt { get; private set; }

    /// <summary>The ping the check-in belongs to (so the photos of that evening can be shown together). Older stamps have none.</summary>
    public Guid? PingId { get; private set; }

    public static BarStamp Create(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, Guid? pingId = null) =>
        new(user, Guard.NotBlank(barId, "Bar", BarIdMaxLength), Guard.NotBlank(barName, "Barens namn", BarNameMaxLength), day, now, pingId);
}

public interface IBarStampRepository
{
    Task<IReadOnlyList<BarStamp>> ListForUserAsync(UserId user, CancellationToken ct = default);
    Task<IReadOnlyList<BarStamp>> ListForUsersAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
    Task<bool> ExistsAsync(UserId user, string barId, DateOnly day, CancellationToken ct = default);
    Task<IReadOnlyList<BarStamp>> ListForPingAsync(Guid pingId, CancellationToken ct = default);
    Task AddAsync(BarStamp stamp, CancellationToken ct = default);
}
