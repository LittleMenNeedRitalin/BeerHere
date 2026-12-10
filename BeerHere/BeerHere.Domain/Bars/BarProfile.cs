using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Bars;

/// <summary>
/// What is known about one bar, kept when it has been read from the bar's own website: contact details, opening hours, a text about the place and its menu.
/// The menu is kept as JSON (a list of rows with a section, a name and a price), since it is only ever shown whole.
/// </summary>
public sealed class BarProfile
{
    public const int TextMaxLength = 6000;

    private BarProfile() { }

    public Guid Id { get; private set; }
    /// <summary>The bar's external id, e.g. "osm:node/123". One profile per bar.</summary>
    public string BarId { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Website { get; private set; }
    public string? Instagram { get; private set; }
    public string? OpeningHours { get; private set; }
    /// <summary>The words on the front page of the bar's site, cut short.</summary>
    public string? About { get; private set; }
    public string MenuJson { get; private set; } = "[]";
    public DateTimeOffset FetchedAt { get; private set; }

    public static BarProfile Create(string barId, string name, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(barId) || string.IsNullOrWhiteSpace(name)) throw new DomainException("Baren behöver ett id och ett namn.");
        return new BarProfile { Id = Guid.NewGuid(), BarId = barId.Trim(), Name = name.Trim(), FetchedAt = now };
    }

    public void Update(string name, string? address, string? phone, string? email, string? website, string? instagram, string? openingHours, string? about, string menuJson, DateTimeOffset now)
    {
        Name = name.Trim();
        (Address, Phone, Email, Website, Instagram, OpeningHours) = (address, phone, email, website, instagram, openingHours);
        About = about is { Length: > TextMaxLength } ? about[..TextMaxLength] : about;
        MenuJson = string.IsNullOrWhiteSpace(menuJson) ? "[]" : menuJson;
        FetchedAt = now;
    }
}

public interface IBarProfileRepository
{
    Task<BarProfile?> GetAsync(string barId, CancellationToken ct = default);
    Task<IReadOnlyList<BarProfile>> ListAsync(CancellationToken ct = default);
    Task AddAsync(BarProfile profile, CancellationToken ct = default);
}
