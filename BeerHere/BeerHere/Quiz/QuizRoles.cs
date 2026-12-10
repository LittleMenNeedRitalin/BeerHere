using BeerHere.Domain.Users;

namespace BeerHere.Quiz;

/// <summary>Who may run the quiz: superadmins always, plus the hosts a superadmin has named.</summary>
public sealed class QuizRoles(IUserRepository users, QuizHub hub)
{
    public enum Role { Player, Host, Owner }

    public async Task<Role> RoleOfAsync(UserId id, CancellationToken ct = default)
    {
        var u = await users.GetAsync(id, ct);
        if (u is null) return Role.Player;
        if (u.IsSuperAdmin) return Role.Owner;
        return hub.IsHost(id.Value) ? Role.Host : Role.Player;
    }

    public async Task<IReadOnlyList<User>> SearchAsync(string term, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(term) ? [] : await users.SearchByNameAsync(term.Trim(), 8, ct);

    public async Task<IReadOnlyList<User>> HostsAsync(CancellationToken ct = default) =>
        await users.GetManyAsync(hub.Hosts().Select(g => new UserId(g)).ToList(), ct);
}
