using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Items;

/// <summary>
/// How worn an item is, which is also how rare it is. Every item gets a float between 0 and 1 when it is found and the float
/// decides the tier, so the tiers are exactly as common as their ranges are wide: Battle-Scarred is by far the most common.
/// </summary>
public enum Wear { FactoryNew, MinimalWear, FieldTested, WellWorn, BattleScarred }

public static class WearTiers
{
    public static Wear FromFloat(double value) => value switch
    {
        < 0.07 => Wear.FactoryNew,
        < 0.15 => Wear.MinimalWear,
        < 0.38 => Wear.FieldTested,
        < 0.45 => Wear.WellWorn,
        _ => Wear.BattleScarred,
    };

    public static string Name(Wear wear) => wear switch
    {
        Wear.FactoryNew => "Factory New",
        Wear.MinimalWear => "Minimal Wear",
        Wear.FieldTested => "Field-Tested",
        Wear.WellWorn => "Well-Worn",
        _ => "Battle-Scarred",
    };

    /// <summary>The lowest float in the tier, and the first float that is no longer in it.</summary>
    public static (double From, double To) Range(Wear wear) => wear switch
    {
        Wear.FactoryNew => (0.00, 0.07),
        Wear.MinimalWear => (0.07, 0.15),
        Wear.FieldTested => (0.15, 0.38),
        Wear.WellWorn => (0.38, 0.45),
        _ => (0.45, 1.00),
    };

    /// <summary>How many coins a cleaner item is worth if it is sold.</summary>
    public static int Value(Wear wear) => wear switch
    {
        Wear.FactoryNew => 250,
        Wear.MinimalWear => 90,
        Wear.FieldTested => 30,
        Wear.WellWorn => 15,
        _ => 6,
    };

    /// <summary>A random float with four decimals, in the range 0 to just under 1. Every float is equally likely.</summary>
    public static double Roll(Random random) => Math.Min(0.9999, Math.Floor(random.NextDouble() * 10000) / 10000);

    /// <summary>Several tries and the cleanest (lowest) float counts, which is what a hot drop gives.</summary>
    public static double Roll(Random random, int tries)
    {
        var best = 1.0;
        for (var i = 0; i < Math.Max(1, tries); i++) best = Math.Min(best, Roll(random));
        return best;
    }
}

/// <summary>A kind of thing a bar can have lying around, like a beer mat or a cue chalk.</summary>
public sealed record ItemKind(string Key, string Emoji, string Name);

/// <summary>An item a particular bar has. Always the same for the same bar.</summary>
public sealed record BarItem(string BarId, string BarName, ItemKind Kind)
{
    public string Name => $"{Genitive(BarName)} {Kind.Name.ToLowerInvariant()}";

    private static string Genitive(string name) =>
        name.Length > 0 && "sxzSXZ".Contains(name[^1]) ? name : name + "s";
}

public static class BarItems
{
    public const int ItemsPerBar = 3;

    public static readonly IReadOnlyList<ItemKind> Kinds =
    [
        new("kork", "🍾", "Ölkork"), new("underlagg", "🟠", "Underlägg"), new("glas", "🍺", "Ölglas"), new("skylt", "🪧", "Barskylt"),
        new("krita", "🖍️", "Biljardkrita"), new("dart", "🎯", "Dartpil"), new("fat", "🛢️", "Ölfat"), new("nota", "🧾", "Nota"),
        new("kapsyl", "🔘", "Kapsyl"), new("tallrik", "🍽️", "Tallrik"), new("nyckel", "🔑", "Toalettnyckel"), new("hatt", "🎩", "Hatt"),
        new(CueKey, "🏒", "Biljardkö"), new(FeltKey, "🟩", "Bordsduk"),
    ];

    /// <summary>The two kinds that can be used in the pool game: a cue and a cloth for the table.</summary>
    public const string CueKey = "ko", FeltKey = "duk";
    public static bool IsCosmetic(string kindKey) => kindKey is CueKey or FeltKey;

    public static ItemKind? Find(string key) => Kinds.FirstOrDefault(k => k.Key == key);

    /// <summary>The three things this bar has. They never change for a bar, and different bars have different ones.</summary>
    public static IReadOnlyList<BarItem> ForBar(string barId, string barName)
    {
        // a small hash that gives the same answer on every machine (the built-in one changes between runs)
        var seed = 2166136261u;
        foreach (var c in barId) seed = (seed ^ c) * 16777619u;

        var picked = new List<ItemKind>();
        var available = Kinds.ToList();
        var state = seed;

        // every bar has at least one thing for the pool table, so cues and cloths are never out of reach
        state = state * 1664525u + 1013904223u;
        var cosmetic = Find((state >> 8) % 2 == 0 ? CueKey : FeltKey)!;
        picked.Add(cosmetic);
        available.Remove(cosmetic);
        while (picked.Count < ItemsPerBar)
        {
            state = state * 1664525u + 1013904223u;
            var index = (int)((state >> 8) % (uint)available.Count);
            picked.Add(available[index]);
            available.RemoveAt(index);
        }
        return picked.Select(k => new BarItem(barId, barName, k)).ToList();
    }
}

/// <summary>An item someone has found. It is closed until the owner opens it, and only then do they learn how worn it is.</summary>
public sealed class InventoryItem : AggregateRoot<Guid>
{
    private InventoryItem() { }

    private InventoryItem(UserId owner, string barId, string barName, string kindKey, double value, DateTimeOffset now) : base(Guid.NewGuid())
    {
        OwnerId = owner;
        BarId = barId;
        BarName = barName;
        KindKey = kindKey;
        Float = value;
        FoundAt = now;
    }

    public UserId OwnerId { get; private set; }
    public string BarId { get; private set; } = "";
    public string BarName { get; private set; } = "";
    public string KindKey { get; private set; } = "";
    public double Float { get; private set; }
    public DateTimeOffset FoundAt { get; private set; }
    public DateTimeOffset? OpenedAt { get; private set; }

    /// <summary>The game this item is put up in. A locked item cannot be sold, traded or put up again until the game is over.</summary>
    public Guid? LockedInGameId { get; private set; }

    public bool IsLocked => LockedInGameId is not null;
    public bool IsOpen => OpenedAt is not null;
    public Wear Wear => WearTiers.FromFloat(Float);
    public int Value => WearTiers.Value(Wear);
    public ItemKind Kind => BarItems.Find(KindKey) ?? new ItemKind(KindKey, "📦", KindKey);
    public string Name => new BarItem(BarId, BarName, Kind).Name;

    public static InventoryItem Find(UserId owner, BarItem item, double value, DateTimeOffset now)
    {
        if (value is < 0 or >= 1 || double.IsNaN(value)) throw new DomainException("Ogiltigt slitage.");
        return new InventoryItem(owner, item.BarId, item.BarName, item.Kind.Key, value, now);
    }

    public void Open(DateTimeOffset now) => OpenedAt ??= now;

    public void LockFor(Guid gameId)
    {
        if (IsLocked) throw new DomainException("Föremålet är redan i ett spel.");
        if (!IsOpen) throw new DomainException("Öppna föremålet först.");
        LockedInGameId = gameId;
    }

    public void Unlock() => LockedInGameId = null;

    /// <summary>The item changes hands (a trade, or the winner of a game takes it). It is unlocked in the new owner's hands.</summary>
    public void GiveTo(UserId newOwner)
    {
        OwnerId = newOwner;
        LockedInGameId = null;
    }
}

public interface IInventoryRepository
{
    Task<InventoryItem?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<InventoryItem>> ListForUserAsync(UserId owner, CancellationToken ct = default);
    Task AddAsync(InventoryItem item, CancellationToken ct = default);
    void Remove(InventoryItem item);
}
