using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Users;

/// <summary>
/// A user's profile picture. The browser resizes it to a small square before upload, so it stays tiny;
/// this checks that what arrives really is a small JPEG, PNG or WebP image.
/// </summary>
public sealed class UserAvatar
{
    public const int MaxBytes = 200_000;

    private UserAvatar() { }

    public UserId UserId { get; private set; }
    public byte[] Data { get; private set; } = [];
    public string ContentType { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    public static UserAvatar Create(UserId user, byte[] data, DateTimeOffset now)
    {
        if (data is null || data.Length == 0) throw new DomainException("Bilden verkar vara tom.");
        if (data.Length > MaxBytes) throw new DomainException("Bilden är lite för stor. Välj en mindre.");

        return new UserAvatar
        {
            UserId = user,
            Data = data,
            ContentType = Sniff(data) ?? throw new DomainException("Använd gärna en JPEG-, PNG- eller WebP-bild."),
            UpdatedAt = now,
        };
    }

    public void Replace(byte[] data, DateTimeOffset now)
    {
        var fresh = Create(UserId, data, now);
        Data = fresh.Data;
        ContentType = fresh.ContentType;
        UpdatedAt = now;
    }

    /// <summary>Decides the type from the file's first bytes, never from a name or a claimed type.</summary>
    private static string? Sniff(byte[] d)
    {
        if (d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d.Length > 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) return "image/png";
        if (d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F'
                          && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P') return "image/webp";
        return null;
    }
}
