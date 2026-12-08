using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Fun;

/// <summary>A marker on the private map that only a few chosen people can see: a place, a short title and a note, put there by one of them.</summary>
public sealed class SecretPin
{
    public const int TitleMaxLength = 60;
    public const int NoteMaxLength = 300;

    private SecretPin() { }

    public Guid Id { get; private set; }
    public UserId CreatedBy { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string Title { get; private set; } = "";
    public string Note { get; private set; } = "";
    /// <summary>Marked as a quiet place.</summary>
    public bool Calm { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static SecretPin Create(UserId by, double latitude, double longitude, string title, string? note, bool calm, DateTimeOffset now)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            throw new DomainException("Platsen är inte giltig.");
        title = (title ?? "").Trim();
        note = (note ?? "").Trim();
        if (title.Length == 0) throw new DomainException("Skriv en kort rubrik.");
        if (title.Length > TitleMaxLength) throw new DomainException($"Rubriken får vara högst {TitleMaxLength} tecken.");
        if (note.Length > NoteMaxLength) throw new DomainException($"Anteckningen får vara högst {NoteMaxLength} tecken.");
        return new SecretPin { Id = Guid.NewGuid(), CreatedBy = by, Latitude = latitude, Longitude = longitude, Title = title, Note = note, Calm = calm, CreatedAt = now };
    }
}

public interface ISecretPinRepository
{
    Task<IReadOnlyList<SecretPin>> ListAsync(CancellationToken ct = default);
    Task<SecretPin?> GetAsync(Guid id, CancellationToken ct = default);
    Task<int> CountByAsync(UserId user, CancellationToken ct = default);
    Task AddAsync(SecretPin pin, CancellationToken ct = default);
    void Remove(SecretPin pin);
}
