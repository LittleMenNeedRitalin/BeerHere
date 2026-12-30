using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Lingo;

/// <summary>One person who may play the language puzzles, as the owner sees them.</summary>
public sealed record LingoMember(UserId Id, string DisplayName, bool HasAccess);

/// <summary>
/// The daily language puzzles are not for everyone: the owner of the app decides who may play them. It is stored on the user by id,
/// so a display name can never give anyone access.
/// </summary>
public sealed class LingoAccessService(IUserRepository users, IUnitOfWork unitOfWork)
{
    /// <summary>The owner always may play (to try the puzzles out); everybody else only when the owner has given them access.</summary>
    public async Task<bool> HasAccessAsync(UserId me, CancellationToken ct = default) =>
        await users.GetAsync(me, ct) is { } self && (self.LingoAccess || self.IsSuperAdmin);

    public async Task<IReadOnlyList<LingoMember>> ListAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        return (await users.ListLingoAccessAsync(ct)).OrderBy(u => u.DisplayName).Select(u => new LingoMember(u.Id, u.DisplayName, true)).ToList();
    }

    public async Task<IReadOnlyList<LingoMember>> SearchAsync(UserId admin, string term, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        if (term.Trim().Length < 2) return [];
        return (await users.SearchByNameAsync(term.Trim(), 12, ct)).Where(u => u.Id != User.BotId)
            .Select(u => new LingoMember(u.Id, u.DisplayName, u.LingoAccess)).ToList();
    }

    public async Task SetAsync(UserId admin, UserId target, bool on, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var user = await users.GetAsync(target, ct) ?? throw new DomainException("Vi hittar inte personen.");
        if (user.Id == User.BotId) throw new DomainException("Det går inte för den personen.");
        user.SetLingoAccess(on);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RequireOwnerAsync(UserId admin, CancellationToken ct)
    {
        if (await users.GetAsync(admin, ct) is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
    }
}
