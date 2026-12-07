using BeerHere.Domain.Pings;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class PingRepository(AppDbContext db) : IPingRepository
{
    public Task<Ping?> GetAsync(PingId id, CancellationToken ct = default) =>
        db.Pings.Include(p => p.Responses)
            .Include(p => p.Recipients).Include(p => p.Guests).FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Ping>> ListActiveByCreatorsAsync(
        IReadOnlyCollection<UserId> creators, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Pings
            .Include(p => p.Responses)
            .Include(p => p.Recipients).Include(p => p.Guests)
            .Where(p => creators.Contains(p.CreatorId) && p.Status == PingStatus.Open && p.StartsAt > now)
            .OrderBy(p => p.StartsAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Ping>> ListActiveRandomAsync(DateTimeOffset now, CancellationToken ct = default) =>
        await db.Pings
            .Include(p => p.Responses)
            .Include(p => p.Recipients).Include(p => p.Guests)
            .Where(p => (p.Audience == PingAudience.Random || p.Audience == PingAudience.FriendsAndRandom)
                        && p.Status == PingStatus.Open && p.StartsAt > now)
            .OrderBy(p => p.StartsAt)
            .ToListAsync(ct);

    public Task<int> CountRandomByCreatorSinceAsync(UserId creator, DateTimeOffset since, CancellationToken ct = default) =>
        db.Pings.CountAsync(p => p.CreatorId == creator && p.CreatedAt >= since
                                 && (p.Audience == PingAudience.Random || p.Audience == PingAudience.FriendsAndRandom), ct);

    public async Task<IReadOnlyList<Ping>> ListDueForCheckInPromptAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var earliest = now - Ping.CheckInAfter;
        return await db.Pings
            .Include(p => p.Responses)
            .Where(p => p.Status == PingStatus.Open && p.CheckInPromptedAt == null && p.Venue.ExternalId != null
                        && p.StartsAt <= now && p.StartsAt >= earliest)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Ping>> ListForParticipantStartingBetweenAsync(
        UserId user, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
        await db.Pings
            .Include(p => p.Responses)
            .Where(p => p.Status == PingStatus.Open && p.Venue.ExternalId != null && p.StartsAt >= from && p.StartsAt <= to
                        && (p.CreatorId == user || p.Responses.Any(r => r.UserId == user && r.Kind == ResponseKind.Going)))
            .OrderBy(p => p.StartsAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Ping>> ListActiveForGuestAsync(UserId user, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Pings
            .Include(p => p.Responses).Include(p => p.Recipients).Include(p => p.Guests)
            .Where(p => p.Guests.Any(g => g.UserId == user) && p.Status == PingStatus.Open && p.StartsAt > now)
            .OrderBy(p => p.StartsAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListIdsInvolvingAsync(UserId user, CancellationToken ct = default) =>
        (await db.Pings.AsNoTracking()
            .Where(p => p.CreatorId == user
                        || p.Responses.Any(r => r.UserId == user && (r.Kind == ResponseKind.Going || r.Kind == ResponseKind.Maybe))
                        || p.Recipients.Any(r => r.UserId == user)
                        || p.Guests.Any(g => g.UserId == user))
            .Select(p => p.Id).ToListAsync(ct)).Select(id => id.Value).ToList();

    public async Task AddAsync(Ping ping, CancellationToken ct = default) =>
        await db.Pings.AddAsync(ping, ct);
}
