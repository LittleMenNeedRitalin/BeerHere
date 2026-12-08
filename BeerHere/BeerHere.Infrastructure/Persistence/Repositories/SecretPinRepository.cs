using BeerHere.Domain.Fun;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class SecretPinRepository(AppDbContext db) : ISecretPinRepository
{
    public async Task<IReadOnlyList<SecretPin>> ListAsync(CancellationToken ct = default) => await db.SecretPins.AsNoTracking().ToListAsync(ct);
    public Task<SecretPin?> GetAsync(Guid id, CancellationToken ct = default) => db.SecretPins.FirstOrDefaultAsync(p => p.Id == id, ct);
    public Task<int> CountByAsync(UserId user, CancellationToken ct = default) => db.SecretPins.CountAsync(p => p.CreatedBy == user, ct);
    public async Task AddAsync(SecretPin pin, CancellationToken ct = default) => await db.SecretPins.AddAsync(pin, ct);
    public void Remove(SecretPin pin) => db.SecretPins.Remove(pin);
}
