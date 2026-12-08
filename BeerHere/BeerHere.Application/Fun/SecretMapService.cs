using BeerHere.Domain.Fun;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>One marker as the map shows it.</summary>
public sealed record SecretPinView(Guid Id, double Latitude, double Longitude, string Title, string Note, bool Calm, string By, bool CanRemove, DateTimeOffset CreatedAt);

/// <summary>
/// A private map for the owner of the app and the chosen users (the same people as the dookie joke). They put markers on it with a short note.
/// Nobody else can see that it exists: every call from anyone else is refused with the same answer as the dookie button gives.
/// </summary>
public sealed class SecretMapService(IUserRepository users, ISecretPinRepository pins, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const int MaxPinsPerPerson = 300;

    private static readonly string NotForYou = "Det här är inte för dig.";

    public async Task<bool> CanAccessAsync(UserId me, CancellationToken ct = default) => await MemberAsync(me, ct) is not null;

    private async Task<User?> MemberAsync(UserId me, CancellationToken ct)
    {
        var self = await users.GetAsync(me, ct);
        return self is not null && (self.IsSuperAdmin || DookieService.PartnerNames.Any(n => string.Equals(self.DisplayName, n, StringComparison.OrdinalIgnoreCase))) ? self : null;
    }

    public async Task<IReadOnlyList<SecretPinView>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var self = await MemberAsync(me, ct) ?? throw new DomainException(NotForYou);
        var all = await pins.ListAsync(ct);
        var names = (await users.GetManyAsync(all.Select(p => p.CreatedBy).Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        return all.OrderByDescending(p => p.CreatedAt)
            .Select(p => new SecretPinView(p.Id, p.Latitude, p.Longitude, p.Title, p.Note, p.Calm, names.GetValueOrDefault(p.CreatedBy, "?"), p.CreatedBy == me || self.IsSuperAdmin, p.CreatedAt)).ToList();
    }

    public async Task<SecretPinView> AddAsync(UserId me, double latitude, double longitude, string title, string? note, bool calm, CancellationToken ct = default)
    {
        var self = await MemberAsync(me, ct) ?? throw new DomainException(NotForYou);
        if (await pins.CountByAsync(me, ct) >= MaxPinsPerPerson) throw new DomainException("Du har satt ut så många markeringar som går. Ta bort några först.");
        var pin = SecretPin.Create(me, latitude, longitude, title, note, calm, clock.GetUtcNow());
        await pins.AddAsync(pin, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new SecretPinView(pin.Id, pin.Latitude, pin.Longitude, pin.Title, pin.Note, pin.Calm, self.DisplayName, true, pin.CreatedAt);
    }

    /// <summary>A marker can be removed by the one who put it there, and by the owner.</summary>
    public async Task RemoveAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var self = await MemberAsync(me, ct) ?? throw new DomainException(NotForYou);
        var pin = await pins.GetAsync(id, ct) ?? throw new DomainException("Markeringen finns inte längre.");
        if (pin.CreatedBy != me && !self.IsSuperAdmin) throw new DomainException(NotForYou);
        pins.Remove(pin);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
