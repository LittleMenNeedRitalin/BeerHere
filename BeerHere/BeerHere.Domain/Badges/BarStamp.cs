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

    /// <summary>How many were on the ping when this check-in was made. More friends along is worth more elo (see <see cref="CollectorStats"/>). Older stamps count as one.</summary>
    public int GroupSize { get; private set; } = 1;

    public static BarStamp Create(UserId user, string barId, string barName, DateOnly day, DateTimeOffset now, Guid? pingId = null, int groupSize = 1)
    {
        var stamp = new BarStamp(user, Guard.NotBlank(barId, "Bar", BarIdMaxLength), Guard.NotBlank(barName, "Barens namn", BarNameMaxLength), day, now, pingId);
        stamp.GroupSize = Math.Max(1, groupSize);
        return stamp;
    }
}

public interface IBarStampRepository
{
    Task<IReadOnlyList<BarStamp>> ListForUserAsync(UserId user, CancellationToken ct = default);
    Task<IReadOnlyList<BarStamp>> ListForUsersAsync(IReadOnlyCollection<UserId> users, CancellationToken ct = default);
    Task<bool> ExistsAsync(UserId user, string barId, DateOnly day, CancellationToken ct = default);
    Task<IReadOnlyList<BarStamp>> ListForPingAsync(Guid pingId, CancellationToken ct = default);
    Task<IReadOnlyList<BarStamp>> ListForPingsAsync(IReadOnlyCollection<Guid> pingIds, CancellationToken ct = default);
    Task AddAsync(BarStamp stamp, CancellationToken ct = default);
}
