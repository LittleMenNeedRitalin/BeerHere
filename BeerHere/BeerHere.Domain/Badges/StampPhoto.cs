using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Badges;

/// <summary>
/// The photo (or a short film clip) taken at a bar when checking in, kept with the stamp. The browser shrinks it before
/// upload; this checks that what arrives really is a small JPEG, WebM or MP4 file. Seen only by the people who were at
/// that ping, and by its owner. The clip has no sound.
/// </summary>
public sealed class StampPhoto
{
    public const int MaxPhotoBytes = 400_000;
    public const int MaxVideoBytes = 3_000_000;

    /// <summary>Kept for older callers: the size limit of a still photo.</summary>
    public const int MaxBytes = MaxPhotoBytes;

    private StampPhoto() { }

    /// <summary>Same id as the stamp it belongs to.</summary>
    public Guid Id { get; private set; }
    public UserId UserId { get; private set; }
    public Guid PingId { get; private set; }
    public byte[] Data { get; private set; } = [];
    public string ContentType { get; private set; } = "image/jpeg";
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>A small JPEG preview made by the browser, so lists don't have to load the whole picture. Older photos have none.</summary>
    public byte[]? Thumb { get; private set; }

    public const int MaxThumbBytes = 60_000;

    public void SetThumbnail(byte[] data)
    {
        if (data is null || data.Length == 0 || data.Length > MaxThumbBytes || Sniff(data) != "image/jpeg")
            throw new DomainException("Förhandsbilden blev inte riktigt rätt. Testa ta bilden igen.");
        Thumb = data;
    }

    public bool IsVideo => ContentType.StartsWith("video/", StringComparison.Ordinal);

    public static StampPhoto Create(Guid stampId, UserId user, Guid pingId, byte[] data, DateTimeOffset now)
    {
        if (data is null || data.Length == 0) throw new DomainException("Ta en bild eller filma en liten snutt, så är du incheckad.");

        var type = Sniff(data) ?? throw new DomainException("Vi vill gärna ha en bild eller film direkt från kameran.");
        var max = type.StartsWith("video/", StringComparison.Ordinal) ? MaxVideoBytes : MaxPhotoBytes;
        if (data.Length > max) throw new DomainException(type == "image/jpeg" ? "Bilden blev lite för stor. Testa ta en ny." : "Filmen är för lång eller för stor. Testa igen med en kortare film.");

        return new StampPhoto { Id = stampId, UserId = user, PingId = pingId, Data = data, ContentType = type, CreatedAt = now };
    }

    /// <summary>Decides the type from the file's first bytes, never from a name or a claimed type.</summary>
    public static string? Sniff(byte[] d)
    {
        if (d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d.Length > 4 && d[0] == 0x1A && d[1] == 0x45 && d[2] == 0xDF && d[3] == 0xA3) return "video/webm";
        if (d.Length > 12 && d[4] == 'f' && d[5] == 't' && d[6] == 'y' && d[7] == 'p') return "video/mp4";
        return null;
    }
}

/// <summary>Who a photo belongs to and which ping it was taken at, without loading the file.</summary>
public sealed record StampPhotoInfo(UserId UserId, Guid PingId, string ContentType);

public interface IStampPhotoRepository
{
    Task<StampPhoto?> GetAsync(Guid stampId, CancellationToken ct = default);

    Task<StampPhotoInfo?> GetInfoAsync(Guid stampId, CancellationToken ct = default);

    /// <summary>The preview picture only (null when the photo has none).</summary>
    Task<byte[]?> GetThumbAsync(Guid stampId, CancellationToken ct = default);

    /// <summary>The given stamps that have a preview picture.</summary>
    Task<IReadOnlySet<Guid>> WithThumbnailAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default);

    /// <summary>The photo, tracked so that it can be changed and saved.</summary>
    Task<StampPhoto?> GetForUpdateAsync(Guid stampId, CancellationToken ct = default);

    /// <summary>The kind (content type) of the given stamps' media, without loading the files.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ContentTypesAsync(IReadOnlyCollection<Guid> stampIds, CancellationToken ct = default);

    Task AddAsync(StampPhoto photo, CancellationToken ct = default);
}
