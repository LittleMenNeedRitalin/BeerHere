using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Clips;

public enum ClipStatus { Pending, Approved, Hidden }

/// <summary>
/// A short film from the internet (a YouTube Short or other short video) that is shown in the app's feed with the site's own player.
/// Nothing is copied: only the address of the video is kept. A film is shown only after the owner has approved it.
/// </summary>
public sealed class Clip
{
    public const int TitleMaxLength = 150;
    /// <summary>This many different people reporting a film hides it until the owner has looked at it.</summary>
    public const int HideAfterReports = 3;

    private Clip() { }

    public Guid Id { get; private set; }
    /// <summary>"youtube".</summary>
    public string Provider { get; private set; } = "";
    /// <summary>The video's id on that site (11 characters on YouTube).</summary>
    public string ExternalId { get; private set; } = "";
    public string Title { get; private set; } = "";
    public UserId AddedBy { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }
    public ClipStatus Status { get; private set; }

    public static Clip Create(string provider, string externalId, string? title, UserId by, bool approved, DateTimeOffset now)
    {
        if (provider != "youtube" || externalId.Length != 11 || !externalId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) throw new DomainException("Det där är inte en länk vi kan visa.");
        title = (title ?? "").Trim();
        if (title.Length > TitleMaxLength) title = title[..TitleMaxLength];
        return new Clip { Id = Guid.NewGuid(), Provider = provider, ExternalId = externalId, Title = title, AddedBy = by, AddedAt = now, Status = approved ? ClipStatus.Approved : ClipStatus.Pending };
    }

    public void Approve() => Status = ClipStatus.Approved;
    public void Hide() => Status = ClipStatus.Hidden;
}

public sealed class ClipCheer
{
    private ClipCheer() { }
    public Guid ClipId { get; private set; }
    public UserId UserId { get; private set; }
    public static ClipCheer Create(Guid clipId, UserId user) => new() { ClipId = clipId, UserId = user };
}

public sealed class ClipReport
{
    private ClipReport() { }
    public Guid ClipId { get; private set; }
    public UserId UserId { get; private set; }
    public static ClipReport Create(Guid clipId, UserId user) => new() { ClipId = clipId, UserId = user };
}

public interface IClipRepository
{
    Task AddAsync(Clip clip, CancellationToken ct = default);
    Task<Clip?> GetAsync(Guid id, CancellationToken ct = default);
    Task<Clip?> FindAsync(string provider, string externalId, CancellationToken ct = default);
    void Remove(Clip clip);
    Task<IReadOnlyList<Clip>> ListAsync(ClipStatus status, CancellationToken ct = default);

    Task<ClipCheer?> FindCheerAsync(Guid clipId, UserId user, CancellationToken ct = default);
    Task AddCheerAsync(ClipCheer cheer, CancellationToken ct = default);
    void RemoveCheer(ClipCheer cheer);
    Task<IReadOnlyDictionary<Guid, int>> CountCheersAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlySet<Guid>> CheeredByAsync(UserId user, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    Task<bool> HasReportedAsync(Guid clipId, UserId user, CancellationToken ct = default);
    Task AddReportAsync(ClipReport report, CancellationToken ct = default);
    Task<int> CountReportsAsync(Guid clipId, CancellationToken ct = default);
    Task RemoveAllOfAsync(Guid clipId, CancellationToken ct = default);
}
