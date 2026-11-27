namespace BeerHere.Domain.Users;

public interface IUserRepository
{
    Task<User?> GetAsync(UserId id, CancellationToken ct = default);
    Task<IReadOnlyList<User>> SearchByNameAsync(string term, int take, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
}
