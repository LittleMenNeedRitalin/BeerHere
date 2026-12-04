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

/// <summary>How rare a weapon skin is, from the common Consumer Grade up to the knives and gloves.</summary>
public enum SkinGrade { Consumer, Industrial, MilSpec, Restricted, Classified, Covert, RareSpecial, Contraband }

public static class SkinGrades
{
    public static string Name(SkinGrade grade) => grade switch
    {
        SkinGrade.Consumer => "Consumer Grade",
        SkinGrade.Industrial => "Industrial Grade",
        SkinGrade.MilSpec => "Mil-Spec",
        SkinGrade.Restricted => "Restricted",
        SkinGrade.Classified => "Classified",
        SkinGrade.Covert => "Covert",
        SkinGrade.RareSpecial => "Rare Special ★",
        _ => "Contraband",
    };

    /// <summary>How much of all bars have a skin of this grade, in per cent. The rarer the grade, the fewer the bars.</summary>
    public static double BarShare(SkinGrade grade) => grade switch
    {
        SkinGrade.Consumer => 18, SkinGrade.Industrial => 12, SkinGrade.MilSpec => 12, SkinGrade.Restricted => 10,
        SkinGrade.Classified => 12, SkinGrade.Covert => 16, SkinGrade.RareSpecial => 19.9, _ => 0.1,
    };

    /// <summary>The chance, in per cent, to find the bar's skin at a check-in on a normal week. A hot drop raises it.</summary>
    public static double FindChance(SkinGrade grade) => grade switch
    {
        SkinGrade.Consumer => 45, SkinGrade.Industrial => 40, SkinGrade.MilSpec => 35, SkinGrade.Restricted => 30,
        SkinGrade.Classified => 25, SkinGrade.Covert => 20, SkinGrade.RareSpecial => 14, _ => 5,
    };

    /// <summary>How the drop level of the bar multiplies the chance (1, warm 1.6, hot 2.5), never above 95 %.</summary>
    public static double FindChance(SkinGrade grade, int dropLevel) =>
        Math.Min(95, FindChance(grade) * dropLevel switch { 2 => 2.5, 1 => 1.6, _ => 1.0 });

    /// <summary>What the skin is worth in coins: the grade sets the base and a cleaner float multiplies it.</summary>
    public static int Value(SkinGrade grade, Wear wear)
    {
        var baseValue = grade switch
        {
            SkinGrade.Consumer => 4, SkinGrade.Industrial => 8, SkinGrade.MilSpec => 16, SkinGrade.Restricted => 40,
            SkinGrade.Classified => 110, SkinGrade.Covert => 280, SkinGrade.RareSpecial => 1200, _ => 4000,
        };
        var factor = wear switch { Wear.FactoryNew => 3.0, Wear.MinimalWear => 1.8, Wear.FieldTested => 1.0, Wear.WellWorn => 0.7, _ => 0.5 };
        return Math.Max(1, (int)Math.Round(baseValue * factor));
    }
}

/// <summary>What the inventory needs to remember about a skin, so it can be shown even if the catalog is not there.</summary>
public sealed record SkinData(string Id, string Name, string ImageUrl, SkinGrade Grade, string Color, string Category);

/// <summary>Some patterns are worth far more than others. On a Case Hardened the blue ones are the famous "blue gems".</summary>
public enum PatternTier { None, BlueGem }

public static class PatternTiers
{
    // The well-known blue patterns. This is a hand-made list, good enough for the fun of it.
    private static readonly int[] AkBlueGems = [661, 670, 955, 151, 168, 387];
    private static readonly int[] KnifeBlueGems = [387, 442, 269, 853, 463, 888, 321, 151];

    public static PatternTier For(string? skinName, int? seed)
    {
        if (skinName is null || seed is not { } s || !skinName.EndsWith("| Case Hardened", StringComparison.Ordinal)) return PatternTier.None;
        if (skinName.StartsWith('★')) return KnifeBlueGems.Contains(s) ? PatternTier.BlueGem : PatternTier.None;
        return skinName.StartsWith("AK-47", StringComparison.Ordinal) && AkBlueGems.Contains(s) ? PatternTier.BlueGem : PatternTier.None;
    }

    public static string? Label(PatternTier tier) => tier == PatternTier.BlueGem ? "Blue Gem 💎" : null;

    /// <summary>A blue gem is worth eight times as much as the same skin with a plain pattern.</summary>
    public static int ValueFactor(PatternTier tier) => tier == PatternTier.BlueGem ? 8 : 1;

    /// <summary>The nicest pattern numbers of a skin, if it has any (for hints in the gift page).</summary>
    public static IReadOnlyList<int> BlueGemsOf(string skinName) =>
        skinName.EndsWith("| Case Hardened", StringComparison.Ordinal)
            ? skinName.StartsWith('★') ? KnifeBlueGems : skinName.StartsWith("AK-47", StringComparison.Ordinal) ? AkBlueGems : []
            : [];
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

    /// <summary>For a weapon skin: which one, how it is called, its picture and rarity, and the pattern number. Empty for the bars' own things.</summary>
    public string? SkinId { get; private set; }
    public string? SkinName { get; private set; }
    public string? SkinImage { get; private set; }
    public string? SkinColor { get; private set; }
    public string? SkinCategory { get; private set; }
    public SkinGrade SkinGradeValue { get; private set; }
    public int? PatternSeed { get; private set; }

    public bool IsSkin => SkinId is not null;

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
    public PatternTier PatternTier => IsSkin ? PatternTiers.For(SkinName, PatternSeed) : PatternTier.None;

    /// <summary>How many games the cue has won, like the counter on a StatTrak. Only cues count; everything else has none.</summary>
    public int? StatTrakWins { get; private set; }

    public int Value => IsSkin ? SkinGrades.Value(SkinGradeValue, Wear) * PatternTiers.ValueFactor(PatternTier) : WearTiers.Value(Wear);
    public ItemKind Kind => IsSkin ? new ItemKind("skin", SkinEmoji(SkinCategory), "Skin") : BarItems.Find(KindKey) ?? new ItemKind(KindKey, "📦", KindKey);

    private static string SkinEmoji(string? category) => category switch { "Knives" => "🔪", "Gloves" => "🧤", "Pistols" => "🔫", "SMGs" => "🔫", "Rifles" => "🔫", "Heavy" => "💥", _ => "🔫" };
    public string Name => IsSkin ? SkinName! : new BarItem(BarId, BarName, Kind).Name;

    public static InventoryItem Find(UserId owner, BarItem item, double value, DateTimeOffset now)
    {
        if (value is < 0 or >= 1 || double.IsNaN(value)) throw new DomainException("Ogiltigt slitage.");
        return new InventoryItem(owner, item.BarId, item.BarName, item.Kind.Key, value, now);
    }

    /// <summary>A weapon skin found at a bar. The float is the real float of the skin, within its own range.</summary>
    public static InventoryItem FindSkin(UserId owner, string barId, string barName, SkinData skin, double value, int patternSeed, DateTimeOffset now)
    {
        if (value is < 0 or > 1 || double.IsNaN(value)) throw new DomainException("Ogiltigt slitage.");
        var item = new InventoryItem(owner, barId, barName, "skin", Math.Round(value, 6), now)
        {
            SkinId = skin.Id, SkinName = skin.Name, SkinImage = skin.ImageUrl, SkinColor = skin.Color, SkinCategory = skin.Category,
            SkinGradeValue = skin.Grade, PatternSeed = Math.Clamp(patternSeed, 0, 999),
        };
        return item;
    }

    public void Open(DateTimeOffset now) => OpenedAt ??= now;

    /// <summary>One more game won with this cue. Does nothing for other things.</summary>
    public void CountWin()
    {
        if (KindKey == BarItems.CueKey) StatTrakWins = (StatTrakWins ?? 0) + 1;
    }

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
