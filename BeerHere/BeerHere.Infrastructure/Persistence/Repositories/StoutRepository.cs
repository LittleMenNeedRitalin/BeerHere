using BeerHere.Domain.Stout;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence.Repositories;

internal sealed class StoutRepository(AppDbContext db) : IStoutRepository
{
    public async Task AddSplitAsync(GSplit split, CancellationToken ct = default) => await db.GSplits.AddAsync(split, ct);
    public Task<GSplit?> GetSplitAsync(Guid id, CancellationToken ct = default) => db.GSplits.FirstOrDefaultAsync(s => s.Id == id, ct);
    public async Task<IReadOnlyList<GSplitRow>> ListRowsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await Rows(db.GSplits.Where(s => ids.Contains(s.Id))).ToListAsync(ct);

    public Task<StoutBar?> GetBarAsync(string barId, CancellationToken ct = default) => db.StoutBars.FirstOrDefaultAsync(b => b.BarId == barId, ct);
    public async Task AddBarAsync(StoutBar bar, CancellationToken ct = default) => await db.StoutBars.AddAsync(bar, ct);

    public async Task<IReadOnlyList<StoutBar>> ListBarsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default) =>
        await db.StoutBars.Where(b => barIds.Contains(b.BarId)).ToListAsync(ct);

    // The photo is never loaded for lists. Dates are ticks in SQLite, so anything that sorts on them happens in memory.
    private static IQueryable<GSplitRow> Rows(IQueryable<GSplit> q) =>
        q.Select(s => new GSplitRow(s.Id, s.UserId, s.BarId, s.BarName, s.Ratio, s.Score, s.CreatedAt, s.GTop, s.GBottom, s.BeerLine));

    public async Task<IReadOnlyList<GSplitRow>> BestPerUserAsync(IReadOnlyCollection<UserId> users, int take, CancellationToken ct = default)
    {
        var all = await Rows(db.GSplits.Where(s => users.Contains(s.UserId))).ToListAsync(ct);
        return all.OrderByDescending(r => r.Score).ThenBy(r => r.CreatedAt).DistinctBy(r => r.UserId).Take(take).ToList();
    }

    public async Task<IReadOnlyList<GSplitRow>> BestAtBarAsync(string barId, int take, CancellationToken ct = default)
    {
        var all = await Rows(db.GSplits.Where(s => s.BarId == barId)).ToListAsync(ct);
        return all.OrderByDescending(r => r.Score).ThenBy(r => r.CreatedAt).Take(take).ToList();
    }

    public async Task<IReadOnlyList<GSplitRow>> RecentAsync(UserId user, int take, CancellationToken ct = default)
    {
        var rows = await Rows(db.GSplits.Where(s => s.UserId == user)).ToListAsync(ct);
        return rows.OrderByDescending(r => r.CreatedAt).Take(take).ToList();
    }

    public Task<MenuScan?> GetScanAsync(string barId, CancellationToken ct = default) => db.MenuScans.FirstOrDefaultAsync(m => m.BarId == barId, ct);
    public async Task AddScanAsync(MenuScan scan, CancellationToken ct = default) => await db.MenuScans.AddAsync(scan, ct);
    public Task<BeerPriceReport?> GetPriceReportAsync(string barId, UserId user, CancellationToken ct = default) =>
        db.BeerPriceReports.FirstOrDefaultAsync(r => r.BarId == barId && r.UserId == user, ct);
    public async Task AddPriceReportAsync(BeerPriceReport report, CancellationToken ct = default) => await db.BeerPriceReports.AddAsync(report, ct);
    public async Task<IReadOnlyList<BeerPriceReport>> ListPriceReportsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default) =>
        await db.BeerPriceReports.AsNoTracking().Where(r => barIds.Contains(r.BarId)).ToListAsync(ct);

    public async Task<IReadOnlyList<MenuScan>> ListScansAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default) =>
        await db.MenuScans.Where(m => barIds.Contains(m.BarId)).ToListAsync(ct);

    public async Task<IReadOnlyList<StoutBar>> ListAllBarsAsync(CancellationToken ct = default) => await db.StoutBars.ToListAsync(ct);
    public Task<WeeklyChallenge?> GetChallengeAsync(string weekKey, CancellationToken ct = default) => db.WeeklyChallenges.FirstOrDefaultAsync(c => c.WeekKey == weekKey, ct);
    public async Task AddChallengeAsync(WeeklyChallenge challenge, CancellationToken ct = default) => await db.WeeklyChallenges.AddAsync(challenge, ct);

    public async Task<IReadOnlyList<GSplitRow>> ListSplitsAtBarAsync(string barId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        var rows = await Rows(db.GSplits.Where(x => x.BarId == barId)).ToListAsync(ct);
        return rows.Where(r => r.CreatedAt >= from && r.CreatedAt < to).ToList();
    }

    public async Task AddDuelAsync(SplitDuel duel, CancellationToken ct = default) => await db.SplitDuels.AddAsync(duel, ct);
    public Task<SplitDuel?> GetDuelAsync(Guid id, CancellationToken ct = default) => db.SplitDuels.FirstOrDefaultAsync(d => d.Id == id, ct);
    public Task<SplitDuel?> GetDuelByCodeAsync(string code, CancellationToken ct = default) => db.SplitDuels.FirstOrDefaultAsync(d => d.Code == code, ct);

    public async Task<IReadOnlyList<SplitDuel>> ListDuelsAsync(UserId user, int take, CancellationToken ct = default)
    {
        var all = await db.SplitDuels.Where(d => d.ChallengerId == user || d.OpponentId == user).ToListAsync(ct);
        return all.OrderByDescending(d => d.CreatedAt).Take(take).ToList();
    }
}
