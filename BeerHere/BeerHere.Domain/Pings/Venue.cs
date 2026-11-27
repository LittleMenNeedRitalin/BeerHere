using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Pings;

/// <summary>A snapshot of where the beer should be had. Bars come from an external map source, so we copy what we need.</summary>
public sealed record Venue
{
    public const int NameMaxLength = 100;
    public const int AddressMaxLength = 200;
    public const int ExternalIdMaxLength = 60;

    public string Name { get; private set; } = string.Empty;
    public string? Address { get; private set; }
    public GeoPosition? Position { get; private set; }

    /// <summary>Identifier in the external source, e.g. "osm:node/123". Null for free-text venues.</summary>
    public string? ExternalId { get; private set; }

    private Venue() { } // EF Core

    public Venue(string name, string? address = null, GeoPosition? position = null, string? externalId = null)
    {
        Name = Guard.NotBlank(name, "Barens namn", NameMaxLength);
        Address = string.IsNullOrWhiteSpace(address) ? null : Guard.NotBlank(address, "Adress", AddressMaxLength);
        Position = position;
        ExternalId = string.IsNullOrWhiteSpace(externalId) ? null : Guard.NotBlank(externalId, "Externt id", ExternalIdMaxLength);
    }
}
