using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>What one pull of the slot machine showed, and the skin it gave (closed, to be opened in the inventory), if any.</summary>
public sealed record SlotSpin(IReadOnlyList<SkinGrade> Symbols, string? WonGradeName, int Coins);

/// <summary>What a bought crate gave. It lies closed in the inventory and is opened with the reel there.</summary>
public sealed record CrateBuy(Guid ItemId, int Coins);

/// <summary>
/// A slot machine and a crate, both paid with coins and both giving skins from the whole catalog.
/// The rarer the grade, the less likely it is, the same way for the crate and for the symbols on the slot machine.
/// </summary>
public sealed class CasinoService(
    IInventoryRepository items,
    IUserRepository users,
    ISkinCatalog skins,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int CratePrice = 60;
    public const int SpinPrice = 25;

    /// <summary>The highest grade a pair still pays for. Higher grades need three of a kind, which keeps winning rare (about 38 % of spins).</summary>
    public const SkinGrade HighestPairGrade = SkinGrade.Industrial;
    public const string CrateSource = "crate";
    public const string SlotSource = "slots";

    /// <summary>How likely each grade is, in parts of 1000.</summary>
    public static readonly IReadOnlyDictionary<SkinGrade, double> Weights = new Dictionary<SkinGrade, double>
    {
        [SkinGrade.Consumer] = 300, [SkinGrade.Industrial] = 250, [SkinGrade.MilSpec] = 200, [SkinGrade.Restricted] = 120,
        [SkinGrade.Classified] = 70, [SkinGrade.Covert] = 40, [SkinGrade.RareSpecial] = 18, [SkinGrade.Contraband] = 2,
    };

    /// <summary>A grade drawn by the weights, among the grades that have skins in <paramref name="present"/>.</summary>
    public static SkinGrade RollGrade(Random random, IReadOnlyCollection<SkinGrade> present)
    {
        var pool = Weights.Where(w => present.Contains(w.Key)).ToList();
        var roll = random.NextDouble() * pool.Sum(w => w.Value);
        foreach (var (grade, weight) in pool)
        {
            if (roll < weight) return grade;
            roll -= weight;
        }
        return pool[^1].Key;
    }

    /// <summary>
    /// Three of a kind gives a skin of that grade. Two of a kind gives a skin one grade lower (a Consumer pair gives a Consumer skin), but only
    /// for the lowest grades (<see cref="HighestPairGrade"/> and below). Anything else gives nothing. Null means nothing.
    /// </summary>
    public static SkinGrade? Prize(IReadOnlyList<SkinGrade> symbols)
    {
        var groups = symbols.GroupBy(s => s).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).ToList();
        return groups[0].Count() switch
        {
            3 => groups[0].Key,
            2 when groups[0].Key <= HighestPairGrade => groups[0].Key == SkinGrade.Consumer ? SkinGrade.Consumer : groups[0].Key - 1,
            _ => null,
        };
    }

    // One purchase at a time per person: two quick taps (or two tabs) must not both be paid from the same coins.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<UserId, SemaphoreSlim> Gates = new();

    private static async Task<T> OneAtATimeAsync<T>(UserId user, Func<Task<T>> action, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(user, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await action(); }
        finally { gate.Release(); }
    }

    public Task<CrateBuy> BuyCrateAsync(UserId user, CancellationToken ct = default) => OneAtATimeAsync(user, () => BuyCrateCoreAsync(user, ct), ct);

    public Task<SlotSpin> SpinAsync(UserId user, CancellationToken ct = default) => OneAtATimeAsync(user, () => SpinCoreAsync(user, ct), ct);

    private async Task<CrateBuy> BuyCrateCoreAsync(UserId user, CancellationToken ct)
    {
        var all = await CatalogAsync(ct);
        var account = await PayAsync(user, CratePrice, ct);
        var random = Random.Shared;
        var skin = Pick(all, RollGrade(random, all.Select(s => s.Grade).Distinct().ToList()), random);
        var item = await GiveAsync(user, skin, CrateSource, "Crate", random, ct);
        return new CrateBuy(item.Id, account.Coins);
    }

    private async Task<SlotSpin> SpinCoreAsync(UserId user, CancellationToken ct)
    {
        var all = await CatalogAsync(ct);
        var account = await PayAsync(user, SpinPrice, ct);
        var random = Random.Shared;
        var present = all.Select(s => s.Grade).Distinct().ToList();
        var symbols = Enumerable.Range(0, 3).Select(_ => RollGrade(random, present)).ToList();

        var prize = Prize(symbols);
        // the prize grade might have no skins in the catalog; then the nearest lower one that has
        while (prize is { } p && !present.Contains(p) && p > SkinGrade.Consumer) prize = p - 1;
        if (prize is { } won && present.Contains(won))
        {
            await GiveAsync(user, Pick(all, won, random), SlotSource, "Slot machine", random, ct);
            return new SlotSpin(symbols, SkinGrades.Name(won), account.Coins);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return new SlotSpin(symbols, null, account.Coins);
    }

    private async Task<IReadOnlyList<SkinInfo>> CatalogAsync(CancellationToken ct)
    {
        var all = await skins.ListAsync(ct);
        return all.Count > 0 ? all : throw new DomainException("Det finns inga skins just nu. Testa igen senare.");
    }

    private async Task<User> PayAsync(UserId user, int price, CancellationToken ct)
    {
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        account.TakeCoins(price);
        return account;
    }

    private static SkinInfo Pick(IReadOnlyList<SkinInfo> all, SkinGrade grade, Random random)
    {
        var ofGrade = all.Where(s => s.Grade == grade).ToList();
        return ofGrade[random.Next(ofGrade.Count)];
    }

    private async Task<InventoryItem> GiveAsync(UserId user, SkinInfo skin, string source, string sourceName, Random random, CancellationToken ct)
    {
        var value = skin.MinFloat + WearTiers.Roll(random) * (skin.MaxFloat - skin.MinFloat);
        var item = InventoryItem.FindSkin(user, source, sourceName, skin.ToData(), value, random.Next(1000), clock.GetUtcNow());
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return item;
    }
}
