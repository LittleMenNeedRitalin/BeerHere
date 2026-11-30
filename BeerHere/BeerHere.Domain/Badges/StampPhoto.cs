using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Badges;

/// <summary>
/// The photo taken at a bar when checking in, kept with the stamp. The browser shrinks it before upload; this checks
/// that what arrives really is a small JPEG. Seen only by the people who were at that ping, and by its owner.
/// </summary>
public sealed class StampPhoto
{
    public const int MaxBytes = 400_000;

    private StampPhoto() { }

    /// <summary>Same id as the stamp it belongs to.</summary>
    public Guid Id { get; private set; }
    public UserId UserId { get; private set; }
    public Guid PingId { get; private set; }
    public byte[] Data { get; private set; } = [];
    public string ContentType { get; private set; } = "image/jpeg";
    public DateTimeOffset CreatedAt { get; private set; }

    public static StampPhoto Create(Guid stampId, UserId user, Guid pingId, byte[] data, DateTimeOffset now)
    {
        if (data is null || data.Length == 0) throw new DomainException("Du måste ta en bild för att checka in.");
        if (data.Length > MaxBytes) throw new DomainException("Bilden är för stor. Försök igen.");
        if (!(data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF))
            throw new DomainException("Bilden måste vara en JPEG-bild från kameran.");

        return new StampPhoto { Id = stampId, UserId = user, PingId = pingId, Data = data, CreatedAt = now };
    }
}

public interface IStampPhotoRepository
{
    Task<StampPhoto?> GetAsync(Guid stampId, CancellationToken ct = default);
    Task AddAsync(StampPhoto photo, CancellationToken ct = default);
}
