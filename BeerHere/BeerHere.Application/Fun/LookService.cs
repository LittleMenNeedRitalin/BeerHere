using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>One person who has the dachshund look, as the owner sees them.</summary>
public sealed record LookMember(UserId Id, string DisplayName, bool HasDachshund);

/// <summary>
/// Personal looks that only the owner of the app can hand out. Stored on the user by id, so a display name never gives access.
/// Today there is one: the dachshund look.
/// </summary>
public sealed class LookService(IUserRepository users, IUnitOfWork unitOfWork)
{
    /// <summary>Whether this person has the dachshund look (it is theirs alone: nobody else sees it).</summary>
    public async Task<bool> HasDachshundAsync(UserId me, CancellationToken ct = default) =>
        await users.GetAsync(me, ct) is { } self && self.DachshundTheme;

    public async Task<IReadOnlyList<LookMember>> ListDachshundAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        return (await users.ListDachshundAsync(ct)).OrderBy(u => u.DisplayName).Select(u => new LookMember(u.Id, u.DisplayName, true)).ToList();
    }

    public async Task<IReadOnlyList<LookMember>> SearchAsync(UserId admin, string term, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        if (term.Trim().Length < 2) return [];
        return (await users.SearchByNameAsync(term.Trim(), 12, ct)).Where(u => u.Id != User.BotId)
            .Select(u => new LookMember(u.Id, u.DisplayName, u.DachshundTheme)).ToList();
    }

    public async Task SetDachshundAsync(UserId admin, UserId target, bool on, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var user = await users.GetAsync(target, ct) ?? throw new DomainException("Vi hittar inte personen.");
        if (user.Id == User.BotId) throw new DomainException("Det går inte för den personen.");
        user.SetDachshundTheme(on);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RequireOwnerAsync(UserId admin, CancellationToken ct)
    {
        if (await users.GetAsync(admin, ct) is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
    }
}
