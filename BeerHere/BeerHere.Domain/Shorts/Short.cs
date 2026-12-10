using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Shorts;

/// <summary>A short film from a night out. The film itself is a file; this is what is known about it. It is shown to the author's friends only.</summary>
public sealed class Short
{
    public const int MaxBytes = 30_000_000;
    public const int MaxSeconds = 30;
    public const int CaptionMaxLength = 140;
    public const int BarNameMaxLength = 100;
    public const int MaxPerDay = 10;

    private Short() { }

    public Guid Id { get; private set; }
    public UserId AuthorId { get; private set; }
    /// <summary>"mp4" or "webm".</summary>
    public string Extension { get; private set; } = "";
    public long SizeBytes { get; private set; }
    public int DurationMs { get; private set; }
    public string Caption { get; private set; } = "";
    public string? BarName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public string ContentType => Extension == "webm" ? "video/webm" : "video/mp4";

    public static Short Create(UserId author, string extension, long size, int durationMs, string? caption, string? barName, DateTimeOffset now)
    {
        if (extension is not ("mp4" or "webm")) throw new DomainException("Det där filformatet går inte att visa. Filma i appen eller välj en mp4- eller webm-film.");
        if (size <= 0) throw new DomainException("Filmen är tom.");
        if (size > MaxBytes) throw new DomainException("Filmen är för stor. Testa en kortare.");
        if (durationMs is <= 0 or > MaxSeconds * 1000 + 1500) throw new DomainException($"Filmen får vara högst {MaxSeconds} sekunder.");
        caption = (caption ?? "").Trim();
        if (caption.Length > CaptionMaxLength) throw new DomainException($"Texten får vara högst {CaptionMaxLength} tecken.");
        barName = string.IsNullOrWhiteSpace(barName) ? null : barName.Trim();
        if (barName is { Length: > BarNameMaxLength }) barName = barName[..BarNameMaxLength];
        return new Short { Id = Guid.NewGuid(), AuthorId = author, Extension = extension, SizeBytes = size, DurationMs = durationMs, Caption = caption, BarName = barName, CreatedAt = now };
    }
}

/// <summary>One person's "skål" on a short film.</summary>
public sealed class ShortLike
{
    private ShortLike() { }

    public Guid ShortId { get; private set; }
    public UserId UserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ShortLike Create(Guid shortId, UserId user, DateTimeOffset now) => new() { ShortId = shortId, UserId = user, CreatedAt = now };
}

public interface IShortRepository
{
    Task AddAsync(Short film, CancellationToken ct = default);
    Task<Short?> GetAsync(Guid id, CancellationToken ct = default);
    void Remove(Short film);

    /// <summary>The newest films by these people, older than <paramref name="before"/> when given.</summary>
    Task<IReadOnlyList<Short>> ListByAsync(IReadOnlyCollection<UserId> authors, DateTimeOffset? before, int take, CancellationToken ct = default);
    Task<int> CountByAuthorSinceAsync(UserId author, DateTimeOffset since, CancellationToken ct = default);

    Task<ShortLike?> FindLikeAsync(Guid shortId, UserId user, CancellationToken ct = default);
    Task AddLikeAsync(ShortLike like, CancellationToken ct = default);
    void RemoveLike(ShortLike like);
    Task<IReadOnlyDictionary<Guid, int>> CountLikesAsync(IReadOnlyCollection<Guid> shortIds, CancellationToken ct = default);
    Task<IReadOnlySet<Guid>> LikedByAsync(UserId user, IReadOnlyCollection<Guid> shortIds, CancellationToken ct = default);
    Task RemoveLikesOfAsync(Guid shortId, CancellationToken ct = default);
}
