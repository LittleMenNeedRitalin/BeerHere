using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Stout;

/// <summary>
/// "Split the G": drink a Guinness until the beer line sits in the middle of the G on the glass. Where the line sits is
/// measured as a share of the G's height, counted from its foot: 0.5 is a perfect split.
/// </summary>
public static class SplitTheG
{
    /// <summary>Where the beer line is, as a share of the G's height from its bottom (0 = at the foot, 1 = at the top). Heights are measured downwards, as on a screen.</summary>
    public static double Ratio(double gTop, double gBottom, double beerLine)
    {
        var height = gBottom - gTop;
        if (height < 0.02) throw new DomainException("Markera G:ets topp och botten lite tydligare.");
        return Math.Clamp((gBottom - beerLine) / height, -0.5, 1.5);
    }

    /// <summary>100 for a perfect split, and one point less for every half percent off.</summary>
    public static double Score(double ratio) => Math.Round(Math.Max(0, 100 - Math.Abs(ratio - 0.5) * 200), 1);

    /// <summary>How far from the middle, in percent of the G's height.</summary>
    public static double Off(double ratio) => Math.Round(Math.Abs(ratio - 0.5) * 100, 1);

    public static string Verdict(double ratio)
    {
        var off = Math.Abs(ratio - 0.5) * 100;
        if (off <= 1) return "Perfekt split. Gå hem och vila, du har nått toppen.";
        if (off <= 3) return "Nästan exakt. En hårsmån från perfekt.";
        if (off <= 7) return "Riktigt fin split.";
        if (off <= 15) return ratio > 0.5 ? "Du var lite snål, drick mer." : "Törsten tog över, du drack förbi mitten.";
        return ratio > 0.5 ? "Knappt någon koll alls. G:et är nästan helt kvar." : "Det där är ingen split, det är en tömning.";
    }
}

/// <summary>A pint photographed and measured. The photo is a small JPEG the browser made.</summary>
public sealed class GSplit
{
    public const int MaxPhotoBytes = 400_000;

    private GSplit() { }

    public Guid Id { get; private set; }
    public UserId UserId { get; private set; }
    public string BarId { get; private set; } = "";
    public string BarName { get; private set; } = "";
    public double Ratio { get; private set; }
    public double Score { get; private set; }
    /// <summary>Where the person put the G's top and bottom and the beer line, as shares of the photo's height from its top. Kept so everyone who sees the photo can see what was measured.</summary>
    public double GTop { get; private set; }
    public double GBottom { get; private set; }
    public double BeerLine { get; private set; }
    public byte[] Photo { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Set when the split was made in a duel against a friend.</summary>
    public Guid? DuelId { get; private set; }

    public static GSplit Create(UserId user, string barId, string barName, double ratio, byte[] photo, DateTimeOffset now, double gTop, double gBottom, double beerLine, Guid? duelId = null)
    {
        if (string.IsNullOrWhiteSpace(barId) || barId.Length > 100) throw new DomainException("Berätta vilken bar du står på.");
        if (photo is null || photo.Length == 0) throw new DomainException("Ta en bild på glaset så mäter vi!");
        if (photo.Length > MaxPhotoBytes) throw new DomainException("Bilden blev lite för stor. Testa ta en ny.");
        if (photo.Length < 4 || photo[0] != 0xFF || photo[1] != 0xD8 || photo[2] != 0xFF) throw new DomainException("Bilden behöver tas direkt med kameran.");
        if (double.IsNaN(ratio)) throw new DomainException("Visa var ölen står.");

        var name = barName.Trim();
        return new GSplit
        {
            Id = Guid.NewGuid(), UserId = user, BarId = barId.Trim(), BarName = name.Length > 100 ? name[..100] : name,
            Ratio = Math.Round(ratio, 4), Score = SplitTheG.Score(ratio), GTop = gTop, GBottom = gBottom, BeerLine = beerLine, Photo = photo, CreatedAt = now, DuelId = duelId,
        };
    }
}

/// <summary>A bar where people say they get Guinness (or another stout). It keeps count, so a bar that many people confirm is trusted more.</summary>
public sealed class StoutBar
{
    private StoutBar() { }

    public string BarId { get; private set; } = "";
    public string Name { get; private set; } = "";
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public int Reports { get; private set; }
    public DateTimeOffset LastReportedAt { get; private set; }

    public static StoutBar Create(string barId, string name, double lat, double lon, DateTimeOffset now)
    {
        var n = name.Trim();
        return new StoutBar { BarId = barId.Trim(), Name = n.Length > 100 ? n[..100] : n, Latitude = lat, Longitude = lon, Reports = 1, LastReportedAt = now };
    }

    public void Confirm(DateTimeOffset now) { Reports++; LastReportedAt = now; }
}

public enum DuelStatus { Open, Active, Finished, Cancelled, Disputed }

/// <summary>
/// A Split the G duel between two friends at the same bar. One starts it while standing near the bar and shows a code; the
/// other scans it while also near the bar. Then both photograph their glass, and whoever is farther from the middle of the G loses.
/// </summary>
public sealed class SplitDuel
{
    /// <summary>How long a shown code can be scanned.</summary>
    public static readonly TimeSpan JoinWindow = TimeSpan.FromMinutes(15);
    /// <summary>How long both have to take their photo once the duel is on.</summary>
    public static readonly TimeSpan PlayWindow = TimeSpan.FromMinutes(45);

    private SplitDuel() { }

    public Guid Id { get; private set; }
    public string BarId { get; private set; } = "";
    public string BarName { get; private set; } = "";
    public UserId ChallengerId { get; private set; }
    public UserId? OpponentId { get; private set; }
    public string Code { get; private set; } = "";
    public DuelStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public double? ChallengerRatio { get; private set; }
    public double? OpponentRatio { get; private set; }
    public Guid? ChallengerSplitId { get; private set; }
    public Guid? OpponentSplitId { get; private set; }
    public UserId? WinnerId { get; private set; }
    public bool Draw { get; private set; }

    public static SplitDuel Open(UserId challenger, string barId, string barName, string code, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length < 16) throw new DomainException("Den där koden funkar inte.");
        var name = barName.Trim();
        return new SplitDuel { Id = Guid.NewGuid(), ChallengerId = challenger, BarId = barId.Trim(), BarName = name.Length > 100 ? name[..100] : name, Code = code, Status = DuelStatus.Open, CreatedAt = now };
    }

    public bool Involves(UserId user) => user == ChallengerId || user == OpponentId;

    public bool IsExpired(DateTimeOffset now) =>
        Status == DuelStatus.Open ? now - CreatedAt > JoinWindow
        : Status == DuelStatus.Active && StartedAt is { } started && now - started > PlayWindow;

    /// <summary>The friend takes the duel by scanning the code (the caller has checked that they are at the bar and are friends).</summary>
    public void Join(UserId user, DateTimeOffset now)
    {
        if (Status != DuelStatus.Open) throw new DomainException("Den här duellen är redan igång eller klar.");
        if (IsExpired(now)) { Status = DuelStatus.Cancelled; throw new DomainException("Koden hann gå ut. Be om en ny."); }
        if (user == ChallengerId) throw new DomainException("Det är din egen duell. Låt en kompis skanna koden!");
        OpponentId = user;
        StartedAt = now;
        Status = DuelStatus.Active;
    }

    /// <summary>Hands in a measured glass. When both have, the one closest to the middle wins.</summary>
    public void Submit(UserId user, double ratio, Guid splitId, DateTimeOffset now)
    {
        if (Status != DuelStatus.Active) throw new DomainException("Duellen är inte igång.");
        if (IsExpired(now)) { Status = DuelStatus.Cancelled; throw new DomainException("Tiden för duellen tog slut."); }
        if (!Involves(user)) throw new DomainException("Du är inte med i den här duellen.");

        if (user == ChallengerId)
        {
            if (ChallengerRatio is not null) throw new DomainException("Ditt glas är redan inskickat.");
            (ChallengerRatio, ChallengerSplitId) = (ratio, splitId);
        }
        else
        {
            if (OpponentRatio is not null) throw new DomainException("Ditt glas är redan inskickat.");
            (OpponentRatio, OpponentSplitId) = (ratio, splitId);
        }

        if (ChallengerRatio is not { } c || OpponentRatio is not { } o) return;
        var (dc, dopp) = (Math.Abs(c - 0.5), Math.Abs(o - 0.5));
        Status = DuelStatus.Finished;
        FinishedAt = now;
        if (Math.Abs(dc - dopp) < 0.0005) Draw = true;
        else WinnerId = dc < dopp ? ChallengerId : OpponentId;
    }

    /// <summary>How long after the end a result can be disputed.</summary>
    public static readonly TimeSpan DisputeWindow = TimeSpan.FromHours(24);

    /// <summary>The one who did not win says the result is wrong (for instance, that the other's marks do not match the glass). The duel then counts for no one.</summary>
    public void Dispute(UserId user, DateTimeOffset now)
    {
        if (Status != DuelStatus.Finished) throw new DomainException("Det går bara att bestrida en duell som är klar.");
        if (!Involves(user)) throw new DomainException("Du är inte med i den här duellen.");
        if (WinnerId == user) throw new DomainException("Du vann ju, det finns inget att bestrida!");
        if (FinishedAt is { } done && now - done > DisputeWindow) throw new DomainException("Det är för sent att bestrida den här duellen.");
        Status = DuelStatus.Disputed;
        WinnerId = null;
        Draw = false;
    }

    public void Cancel(UserId user)
    {
        if (user != ChallengerId) throw new DomainException("Det är bara den som startade duellen som kan avbryta den.");
        if (Status is not (DuelStatus.Open or DuelStatus.Active)) throw new DomainException("Duellen är redan klar.");
        Status = DuelStatus.Cancelled;
    }

    /// <summary>Marks a duel whose time ran out.</summary>
    public void Expire(DateTimeOffset now) { if (IsExpired(now)) Status = DuelStatus.Cancelled; }
}

/// <summary>The bar everybody can try to split the G at this week. Whoever is closest to the middle there by the end of the week wins a skin.</summary>
public sealed class WeeklyChallenge
{
    private WeeklyChallenge() { }

    public string WeekKey { get; private set; } = "";
    public string BarId { get; private set; } = "";
    public string BarName { get; private set; } = "";
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    /// <summary>Set once the week is over and the prize has been handed out (or there was nobody to give it to).</summary>
    public bool Settled { get; private set; }
    public UserId? WinnerId { get; private set; }
    public Guid? WinnerSplitId { get; private set; }
    public double? WinnerScore { get; private set; }
    /// <summary>Set once the "ends soon" reminder has gone out.</summary>
    public bool ReminderSent { get; private set; }

    public void MarkReminded() => ReminderSent = true;

    public static WeeklyChallenge Create(string weekKey, StoutBar bar, DateTimeOffset starts, DateTimeOffset ends) =>
        new() { WeekKey = weekKey, BarId = bar.BarId, BarName = bar.Name, Latitude = bar.Latitude, Longitude = bar.Longitude, StartsAt = starts, EndsAt = ends };

    public void Settle(UserId? winner, Guid? splitId, double? score)
    {
        Settled = true;
        (WinnerId, WinnerSplitId, WinnerScore) = (winner, splitId, score);
    }

    /// <summary>Picks the week's bar from the ones known to pour stout. Bars that several people have confirmed come first, and the same week always gives the same bar.</summary>
    public static StoutBar? Pick(IReadOnlyList<StoutBar> bars, string weekKey)
    {
        if (bars.Count == 0) return null;
        var trusted = bars.Where(b => b.Reports >= 2).ToList();
        var pool = (trusted.Count > 0 ? trusted : bars.ToList()).OrderBy(b => b.BarId, StringComparer.Ordinal).ToList();

        var h = 2166136261u;
        foreach (var c in "challenge|" + weekKey) h = (h ^ c) * 16777619u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
        return pool[(int)(h % (uint)pool.Count)];
    }
}

/// <summary>What one guest says an ordinary beer (about 40 cl) costs at a bar. A guest has one report per bar, which they can change.</summary>
public sealed class BeerPriceReport
{
    /// <summary>Reports older than this no longer count: prices change.</summary>
    public static readonly TimeSpan Valid = TimeSpan.FromDays(120);

    private BeerPriceReport() { }

    public Guid Id { get; private set; }
    public string BarId { get; private set; } = "";
    public UserId UserId { get; private set; }
    public int Sek { get; private set; }
    public DateTimeOffset ReportedAt { get; private set; }

    public static BeerPriceReport Create(string barId, UserId user, int sek, DateTimeOffset now)
    {
        var report = new BeerPriceReport { Id = Guid.NewGuid(), BarId = barId.Trim(), UserId = user };
        report.Change(sek, now);
        return report;
    }

    public void Change(int sek, DateTimeOffset now)
    {
        if (sek is < MenuText.MinPrice or > MenuText.MaxPrice) throw new DomainException($"Skriv ett pris mellan {MenuText.MinPrice} och {MenuText.MaxPrice} kr.");
        Sek = sek;
        ReportedAt = now;
    }

    /// <summary>The middle price among the reports that still count, or null when there are none. The middle one, so a single joke price does not move it.</summary>
    public static int? Typical(IEnumerable<BeerPriceReport> reports, DateTimeOffset now)
    {
        var prices = reports.Where(r => now - r.ReportedAt <= Valid).Select(r => r.Sek).Order().ToList();
        return prices.Count == 0 ? null : prices[prices.Count / 2];
    }
}

/// <summary>A split without its photo, for lists.</summary>
public sealed record GSplitRow(Guid Id, UserId UserId, string BarId, string BarName, double Ratio, double Score, DateTimeOffset CreatedAt, double GTop = 0, double GBottom = 0, double BeerLine = 0);

public interface IStoutRepository
{
    Task AddSplitAsync(GSplit split, CancellationToken ct = default);
    Task<GSplit?> GetSplitAsync(Guid id, CancellationToken ct = default);
    /// <summary>The splits with these ids, without their photos.</summary>
    Task<IReadOnlyList<GSplitRow>> ListRowsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<StoutBar?> GetBarAsync(string barId, CancellationToken ct = default);
    Task AddBarAsync(StoutBar bar, CancellationToken ct = default);
    Task<IReadOnlyList<StoutBar>> ListBarsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default);
    /// <summary>Each person's best split among the given people, best first.</summary>
    Task<IReadOnlyList<GSplitRow>> BestPerUserAsync(IReadOnlyCollection<UserId> users, int take, CancellationToken ct = default);
    Task<IReadOnlyList<GSplitRow>> BestAtBarAsync(string barId, int take, CancellationToken ct = default);
    Task<IReadOnlyList<GSplitRow>> RecentAsync(UserId user, int take, CancellationToken ct = default);

    Task<MenuScan?> GetScanAsync(string barId, CancellationToken ct = default);
    Task AddScanAsync(MenuScan scan, CancellationToken ct = default);
    Task<IReadOnlyList<MenuScan>> ListScansAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default);

    Task<BeerPriceReport?> GetPriceReportAsync(string barId, UserId user, CancellationToken ct = default);
    Task AddPriceReportAsync(BeerPriceReport report, CancellationToken ct = default);
    Task<IReadOnlyList<BeerPriceReport>> ListPriceReportsAsync(IReadOnlyCollection<string> barIds, CancellationToken ct = default);

    Task<IReadOnlyList<StoutBar>> ListAllBarsAsync(CancellationToken ct = default);
    Task<WeeklyChallenge?> GetChallengeAsync(string weekKey, CancellationToken ct = default);
    Task AddChallengeAsync(WeeklyChallenge challenge, CancellationToken ct = default);
    /// <summary>The splits made at a bar in a stretch of time, without their photos.</summary>
    Task<IReadOnlyList<GSplitRow>> ListSplitsAtBarAsync(string barId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    Task AddDuelAsync(SplitDuel duel, CancellationToken ct = default);
    Task<SplitDuel?> GetDuelAsync(Guid id, CancellationToken ct = default);
    Task<SplitDuel?> GetDuelByCodeAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<SplitDuel>> ListDuelsAsync(UserId user, int take, CancellationToken ct = default);
}
