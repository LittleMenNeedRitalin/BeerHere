using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>One person in the inner circle, as the owner sees them.</summary>
public sealed record CircleMember(UserId Id, string DisplayName, bool GothicFromStart);

/// <summary>
/// The owner of the app decides who is in the inner circle (the dookie joke, the secret map and the gothic look).
/// It is stored on the user by id, so a display name can never give anyone access.
/// </summary>
public sealed class InnerCircleService(IUserRepository users, IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<CircleMember>> ListAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        return (await users.ListInnerCircleAsync(ct)).OrderBy(u => u.DisplayName).Select(u => new CircleMember(u.Id, u.DisplayName, u.GothicFromStart)).ToList();
    }

    public async Task<IReadOnlyList<CircleMember>> SearchAsync(UserId admin, string term, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        if (term.Trim().Length < 2) return [];
        return (await users.SearchByNameAsync(term.Trim(), 12, ct)).Where(u => u.Id != User.BotId && !u.IsSuperAdmin)
            .Select(u => new CircleMember(u.Id, u.DisplayName, u.GothicFromStart)).ToList();
    }

    public async Task SetAsync(UserId admin, UserId target, bool inCircle, bool gothicFromStart, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var user = await users.GetAsync(target, ct) ?? throw new DomainException("Vi hittar inte personen.");
        if (user.Id == User.BotId || user.IsSuperAdmin) throw new DomainException("Det går inte för den personen.");
        user.SetInnerCircle(inCircle);
        user.SetGothicFromStart(gothicFromStart);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RequireOwnerAsync(UserId admin, CancellationToken ct)
    {
        if (await users.GetAsync(admin, ct) is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
    }
}
