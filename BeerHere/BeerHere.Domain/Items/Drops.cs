using System.Globalization;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Items;

/// <summary>
/// Some bars have a hot week: what you find there that week is likely to be cleaner. Which bars, and when, is worked out from the
/// bar and the week, so everyone sees the same thing and nothing has to be saved.
/// </summary>
public static class BarDrops
{
    /// <summary>0 = nothing special, 1 = warm (best of two finds), 2 = hot (best of four).</summary>
    public static int LevelFor(string barId, DateTimeOffset now)
    {
        var week = WeekKey(now);
        var seed = 2166136261u;
        foreach (var c in barId + "|" + week) seed = (seed ^ c) * 16777619u;
        seed ^= seed >> 15; seed *= 2246822519u; seed ^= seed >> 13;
        var roll = seed % 100;
        return roll < 4 ? 2 : roll < 14 ? 1 : 0;   // 4 % of bars are hot and 10 % are warm in a given week
    }

    /// <summary>How many finds are rolled for a drop level; the cleanest counts.</summary>
    public static int TriesFor(int level) => level switch { 2 => 4, 1 => 2, _ => 1 };

    public static string Label(int level) => level switch { 2 => "Het dropp", 1 => "Varmt dropp", _ => "" };

    /// <summary>When the current week began (Monday midnight, Swedish time).</summary>
    public static DateTimeOffset WeekStarts(DateTimeOffset now) => WeekEnds(now).AddDays(-7);

    /// <summary>When the current drop week ends (Monday midnight, Swedish time).</summary>
    public static DateTimeOffset WeekEnds(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, Zone);
        var daysToMonday = ((int)DayOfWeek.Monday - (int)local.DayOfWeek + 7) % 7;
        var monday = local.Date.AddDays(daysToMonday == 0 ? 7 : daysToMonday);
        return new DateTimeOffset(monday, Zone.GetUtcOffset(monday)).ToUniversalTime();
    }

    /// <summary>The week a moment belongs to, such as 2026-50. Weeks run from Monday to Monday, Swedish time.</summary>
    public static string WeekKey(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, Zone).Date;
        return ISOWeek.GetYear(local).ToString(CultureInfo.InvariantCulture) + "-" + ISOWeek.GetWeekOfYear(local).ToString(CultureInfo.InvariantCulture);
    }

    private static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm"); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}

/// <summary>How a cue looks. The colours come from the bar it was found at, and the finish from how worn it is.</summary>
public sealed record CueLook(string Body, string Accent, int Tier, double Float);

/// <summary>How a table cloth looks: the bright middle and the darker edge, and how worn it is.</summary>
public sealed record FeltLook(string Centre, string Edge, int Tier, double Float);

public static class ItemLooks
{
    private static readonly (string Body, string Accent)[] Cues =
    [
        ("#c9955a", "#2b1a10"), ("#7a2e2e", "#e8c26a"), ("#2c4a6b", "#9ad0ff"), ("#3d6b3a", "#d9f0a8"), ("#5b3a6b", "#e6b8ff"), ("#222222", "#ff9a3c"),
        ("#b8b8b8", "#2e6bd6"), ("#8a5a2b", "#f4e3b0"), ("#d4a017", "#4a2a05"), ("#aa4455", "#ffe0e8"), ("#1f7a6b", "#c9fff3"), ("#444b57", "#ffd24a"),
    ];

    private static readonly (string Centre, string Edge)[] Felts =
    [
        ("#2f9a62", "#1d7248"), ("#2f6fb0", "#1b4673"), ("#a23a4a", "#6b2230"), ("#3a3f4a", "#1c1f26"), ("#7a4fb0", "#4a2d73"), ("#2a9a9a", "#176868"),
        ("#b07a2f", "#74501b"), ("#8a8f98", "#555a63"), ("#c25a8a", "#85335c"), ("#4a8a2a", "#2d5718"),
    ];

    public static CueLook Cue(string barId, double value)
    {
        var (body, accent) = Cues[(int)(Hash(barId + "|cue") % (uint)Cues.Length)];
        return new CueLook(body, accent, (int)WearTiers.FromFloat(value), value);
    }

    public static FeltLook Felt(string barId, double value)
    {
        var (centre, edge) = Felts[(int)(Hash(barId + "|felt") % (uint)Felts.Length)];
        return new FeltLook(centre, edge, (int)WearTiers.FromFloat(value), value);
    }

    public static readonly CueLook DefaultCue = new("#c9955a", "#2b1a10", (int)Wear.FieldTested, 0.5);
    public static readonly FeltLook DefaultFelt = new("#3d8ccf", "#1f5a96", (int)Wear.FieldTested, 0.5);

    private static uint Hash(string text)
    {
        var h = 2166136261u;
        foreach (var c in text) h = (h ^ c) * 16777619u;
        return h;
    }
}

public enum TradeStatus { Pending, Accepted, Declined, Cancelled }

/// <summary>
/// An offer to a friend: "you get these items of mine, and I get these of yours". The other side may be empty, which makes it a gift.
/// The offer only says which items; nothing moves until the friend accepts.
/// </summary>
public sealed class ItemTrade : AggregateRoot<Guid>
{
    public const int MaxItemsEachWay = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private ItemTrade() { }

    private ItemTrade(UserId from, UserId to, IReadOnlyCollection<Guid> offered, IReadOnlyCollection<Guid> requested, DateTimeOffset now) : base(Guid.NewGuid())
    {
        FromId = from;
        ToId = to;
        Offered = string.Join(',', offered);
        Requested = string.Join(',', requested);
        Status = TradeStatus.Pending;
        CreatedAt = UpdatedAt = now;
    }

    public UserId FromId { get; private set; }
    public UserId ToId { get; private set; }

    /// <summary>The items the sender gives, as ids separated by commas.</summary>
    public string Offered { get; private set; } = "";

    /// <summary>The items the sender wants back, as ids separated by commas. Empty for a gift.</summary>
    public string Requested { get; private set; } = "";

    public TradeStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<Guid> OfferedIds => Split(Offered);
    public IReadOnlyList<Guid> RequestedIds => Split(Requested);
    public bool IsGift => Requested.Length == 0;
    public bool IsExpired(DateTimeOffset now) => Status == TradeStatus.Pending && now > CreatedAt + Lifetime;
    public bool Involves(UserId user) => user == FromId || user == ToId;

    public static ItemTrade Offer(UserId from, UserId to, IReadOnlyCollection<Guid> offered, IReadOnlyCollection<Guid> requested, DateTimeOffset now)
    {
        if (from == to) throw new DomainException("Byt med en kompis, det blir roligare.");
        if (offered.Count == 0) throw new DomainException("Välj något du vill ge bort.");
        if (offered.Count > MaxItemsEachWay || requested.Count > MaxItemsEachWay) throw new DomainException($"Högst {MaxItemsEachWay} föremål åt varje håll.");
        if (offered.Distinct().Count() != offered.Count || requested.Distinct().Count() != requested.Count) throw new DomainException("Samma sak är med två gånger, ta bort en.");
        return new ItemTrade(from, to, offered, requested, now);
    }

    public void Accept(UserId user, DateTimeOffset now)
    {
        if (Status != TradeStatus.Pending) throw new DomainException("Det erbjudandet finns inte kvar.");
        if (user != ToId) throw new DomainException("Det är mottagaren som får svara.");
        if (IsExpired(now)) throw new DomainException("Erbjudandet hann gå ut.");
        Status = TradeStatus.Accepted;
        UpdatedAt = now;
    }

    public void Decline(UserId user, DateTimeOffset now)
    {
        if (Status != TradeStatus.Pending) throw new DomainException("Det erbjudandet finns inte kvar.");
        if (user != ToId) throw new DomainException("Det är mottagaren som får svara.");
        Status = TradeStatus.Declined;
        UpdatedAt = now;
    }

    public void Cancel(UserId user, DateTimeOffset now)
    {
        if (Status != TradeStatus.Pending) throw new DomainException("Det erbjudandet finns inte kvar.");
        if (user != FromId) throw new DomainException("Det är bara den som skickade som kan ta tillbaka erbjudandet.");
        Status = TradeStatus.Cancelled;
        UpdatedAt = now;
    }

    public void Expire(DateTimeOffset now)
    {
        if (!IsExpired(now)) return;
        Status = TradeStatus.Cancelled;
        UpdatedAt = now;
    }

    private static List<Guid> Split(string text) =>
        text.Length == 0 ? [] : text.Split(',').Select(Guid.Parse).ToList();
}

public interface IItemTradeRepository
{
    Task<ItemTrade?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>The trades the user has sent or received that are waiting, plus their latest finished ones.</summary>
    Task<IReadOnlyList<ItemTrade>> ListForUserAsync(UserId user, int finishedTake, CancellationToken ct = default);

    Task<int> CountPendingFromAsync(UserId user, CancellationToken ct = default);
    Task AddAsync(ItemTrade trade, CancellationToken ct = default);
}
