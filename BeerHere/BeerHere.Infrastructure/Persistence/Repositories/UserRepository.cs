using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetAsync(UserId id, CancellationToken ct = default) =>
        db.DomainUsers.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> SearchByNameAsync(string term, int take, CancellationToken ct = default)
    {
        var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
        return await db.DomainUsers
            .Where(u => EF.Functions.Like(u.DisplayName, pattern, "\\"))
            .OrderBy(u => u.DisplayName)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task AddAsync(User user, CancellationToken ct = default) =>
        await db.DomainUsers.AddAsync(user, ct);
}
