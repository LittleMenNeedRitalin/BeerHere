using BeerHere.Domain.Chess;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class ChessRepository(AppDbContext db) : IChessRepository
{
    public Task<ChessGame?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.ChessGames.FirstOrDefaultAsync(g => g.Id == id, ct);

    public async Task<IReadOnlyList<ChessGame>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default)
    {
        var mine = db.ChessGames.Where(g => g.WhiteId == user || g.BlackId == user);
        var open = await mine.Where(g => g.Status == ChessGameStatus.Invited || g.Status == ChessGameStatus.Active).ToListAsync(ct);
        var done = await mine.Where(g => g.Status == ChessGameStatus.Finished).OrderByDescending(g => g.UpdatedAt).Take(finishedTake).ToListAsync(ct);
        return [.. open, .. done];
    }

    public async Task<IReadOnlyList<ChessGame>> ListOpenAsync(CancellationToken ct = default) =>
        await db.ChessGames.Where(g => g.Status == ChessGameStatus.Invited || g.Status == ChessGameStatus.Active).ToListAsync(ct);

    public async Task<IReadOnlyList<ChessGame>> ListFinishedAsync(CancellationToken ct = default) =>
        await db.ChessGames.Where(g => g.Status == ChessGameStatus.Finished).OrderBy(g => g.UpdatedAt).ToListAsync(ct);

    public Task<int> CountOpenForUserAsync(UserId user, CancellationToken ct = default) =>
        db.ChessGames.CountAsync(g => (g.WhiteId == user || g.BlackId == user)
            && (g.Status == ChessGameStatus.Invited || g.Status == ChessGameStatus.Active), ct);

    public Task<ChessGame?> FindOpenBetweenAsync(UserId a, UserId b, CancellationToken ct = default) =>
        db.ChessGames.FirstOrDefaultAsync(g => ((g.WhiteId == a && g.BlackId == b) || (g.WhiteId == b && g.BlackId == a))
            && (g.Status == ChessGameStatus.Invited || g.Status == ChessGameStatus.Active), ct);

    public async Task AddAsync(ChessGame game, CancellationToken ct = default) => await db.ChessGames.AddAsync(game, ct);
}
