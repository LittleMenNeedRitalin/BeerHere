using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class AvatarRepository(AppDbContext db) : IAvatarRepository
{
    public Task<UserAvatar?> GetAsync(UserId user, CancellationToken ct = default) =>
        db.UserAvatars.AsNoTracking().FirstOrDefaultAsync(a => a.UserId == user, ct);

    /// <summary>Stages the picture; it is stored when the caller saves changes.</summary>
    public async Task SaveAsync(UserId user, byte[] data, DateTimeOffset now, CancellationToken ct = default)
    {
        var existing = await db.UserAvatars.FirstOrDefaultAsync(a => a.UserId == user, ct);
        if (existing is null) db.UserAvatars.Add(UserAvatar.Create(user, data, now));
        else existing.Replace(data, now);
    }

    public async Task RemoveAsync(UserId user, CancellationToken ct = default) =>
        await db.UserAvatars.Where(a => a.UserId == user).ExecuteDeleteAsync(ct);
}
