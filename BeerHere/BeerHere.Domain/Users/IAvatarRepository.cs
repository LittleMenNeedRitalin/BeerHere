namespace BeerHere.Domain.Users;

public interface IAvatarRepository
{
    Task<UserAvatar?> GetAsync(UserId user, CancellationToken ct = default);

    /// <summary>Creates the picture or replaces the existing one.</summary>
    Task SaveAsync(UserId user, byte[] data, DateTimeOffset now, CancellationToken ct = default);

    Task RemoveAsync(UserId user, CancellationToken ct = default);
}
