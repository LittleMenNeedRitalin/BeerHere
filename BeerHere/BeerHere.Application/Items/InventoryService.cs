using BeerHere.Application.Notifications;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>
/// One item as its owner sees it. The float and the tier are left out until the item has been opened,
/// so nobody can look the answer up beforehand.
/// </summary>
public sealed record InventoryEntry(
    Guid Id, string Name, string Emoji, string BarId, string BarName, DateTimeOffset FoundAt,
    bool IsOpen, double? Float, Wear? Wear, int? Value,
    string KindKey = "", bool IsLocked = false, bool IsEquipped = false, CueLook? Cue = null, FeltLook? Felt = null,
    string? ImageUrl = null, string? Color = null, int? PatternSeed = null, string? GradeName = null, bool IsSkin = false,
    string? PatternLabel = null, int? StatTrak = null, bool IsPinned = false);

/// <summary>A card in the spinning reel when something is opened.</summary>
public sealed record ReelCard(string Name, string? ImageUrl, string Color, string Emoji);

/// <summary>The skin a bar has, for the bar sheet: what it is, how rare, and the chance to find it this week.</summary>
public sealed record BarSkinView(string Name, string ImageUrl, string GradeName, string Color, double ChancePercent);

public sealed record InventoryView(IReadOnlyList<InventoryEntry> Items, int Unopened, int Coins);

/// <summary>What a player plays pool with: the cue and the table cloth they have chosen, or the plain ones.</summary>
public sealed record Loadout(CueLook Cue, FeltLook Felt, string? CueName, string? FeltName)
{
    public static readonly Loadout Plain = new(ItemLooks.DefaultCue, ItemLooks.DefaultFelt, null, null);
}

public sealed class InventoryService(
    IInventoryRepository items,
    IUserRepository users,
    ISkinCatalog skins,
    BeerHere.Application.Common.IReadCache cache,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>
    /// Called when someone has checked in at a bar: they find one of the things that bar has, closed. Which one, and how worn,
    /// is up to chance, and a bar with a hot week gives cleaner finds.
    /// </summary>
    public async Task<InventoryItem> FindAtCheckInAsync(UserId user, string barId, string barName, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var barItems = BarItems.ForBar(barId, barName);
        var found = barItems[Random.Shared.Next(barItems.Count)];
        var level = BarDrops.LevelFor(barId, now);
        var item = InventoryItem.Find(user, found, WearTiers.Roll(Random.Shared, BarDrops.TriesFor(level)), now);
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(user, NotificationKind.System, $"Du hittade något på {barName} {found.Kind.Emoji}",
            level > 0 ? $"{BarDrops.Label(level)} här den här veckan. Öppna det i förrådet." : "Öppna det i förrådet för att se hur slitet det är.",
            "/inventory", ct);

        // and perhaps the skin this bar has (a rarer one is found less often, and a hot week helps)
        var random = Random.Shared;
        await FindSkinAsync(user, barId, barName, random.NextDouble() * 100, WearTiers.Roll(random, BarDrops.TriesFor(level)), random.Next(1000), ct);
        return item;
    }

    /// <summary>
    /// Finds the bar's skin if the chance roll (0 to 100) is under the chance for that skin. The float roll (0 to 1, lower is cleaner)
    /// is spread over the skin's own float range. Rolls are passed in so that it can be tested.
    /// </summary>
    public async Task<InventoryItem?> FindSkinAsync(UserId user, string barId, string barName, double chanceRoll, double floatRoll, int patternSeed, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        if (await SkinOfBarAsync(barId, ct) is not { } skin) return null;
        var level = BarDrops.LevelFor(barId, now);
        if (chanceRoll >= SkinGrades.FindChance(skin.Grade, level)) return null;

        var value = skin.MinFloat + Math.Clamp(floatRoll, 0, 1) * (skin.MaxFloat - skin.MinFloat);
        var item = InventoryItem.FindSkin(user, barId, barName, skin.ToData(), value, patternSeed, now);
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(user, NotificationKind.System, $"Du hittade ett skin på {barName} 🎁",
            $"{SkinGrades.Name(skin.Grade)}. Öppna det i förrådet.", "/inventory", ct);
        return item;
    }

    private sealed record BarSkinBox(SkinInfo? Skin);

    /// <summary>The skin a bar has never changes while the list stays the same, so it is worked out once an hour per bar (also when there is none).</summary>
    private async Task<SkinInfo?> SkinOfBarAsync(string barId, CancellationToken ct) =>
        (await cache.GetOrAddAsync("bar-skin", barId, TimeSpan.FromHours(1), async () => new BarSkinBox(BarSkins.For(await skins.ListAsync(ct), barId)))).Skin;

    /// <summary>The skin the bar has and the chance to find it right now. Null if there is no catalog.</summary>
    public async Task<BarSkinView?> BarSkinAsync(string barId, CancellationToken ct = default)
    {
        if (await SkinOfBarAsync(barId, ct) is not { } skin) return null;
        var level = BarDrops.LevelFor(barId, clock.GetUtcNow());
        return new BarSkinView(skin.Name, SkinInfo.PictureUrl(skin.Id), SkinGrades.Name(skin.Grade), skin.Color, Math.Round(SkinGrades.FindChance(skin.Grade, level), 1));
    }

    /// <summary>Random cards to fill the reel that spins when something is opened. Empty if there is no catalog.</summary>
    public async Task<IReadOnlyList<ReelCard>> ReelAsync(int count, CancellationToken ct = default)
    {
        var all = await skins.ListAsync(ct);
        if (all.Count == 0) return [];
        return Enumerable.Range(0, count).Select(_ => all[Random.Shared.Next(all.Count)])
            .Select(k => new ReelCard(k.Name, SkinInfo.PictureUrl(k.Id), k.Color, "🔫")).ToList();
    }

    public async Task<InventoryView> GetAsync(UserId user, CancellationToken ct = default)
    {
        var all = await items.ListForUserAsync(user, ct);
        var account = await users.GetAsync(user, ct);
        return new InventoryView(
            all.OrderBy(i => i.IsOpen).ThenBy(i => i.IsOpen ? i.Float : 0).ThenByDescending(i => i.FoundAt).Select(i => Entry(i, account)).ToList(),
            all.Count(i => !i.IsOpen), account?.Coins ?? 0);
    }

    /// <summary>Opens an item and shows how worn it is.</summary>
    public async Task<InventoryEntry> OpenAsync(UserId user, Guid itemId, CancellationToken ct = default)
    {
        var item = await OwnedAsync(user, itemId, ct);
        item.Open(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return Entry(item, await users.GetAsync(user, ct));
    }

    /// <summary>Sells an opened item for coins. The cleaner the item, the more it is worth.</summary>
    public async Task<int> SellAsync(UserId user, Guid itemId, CancellationToken ct = default)
    {
        var item = await OwnedAsync(user, itemId, ct);
        if (!item.IsOpen) throw new DomainException("Öppna det först, så får du se vad det är.");
        if (item.IsLocked) throw new DomainException("Den används i ett spel just nu.");
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        account.GiveCoins(item.Value);
        ClearEquipped(account, item.Id);
        items.Remove(item);
        await unitOfWork.SaveChangesAsync(ct);
        return item.Value;
    }

    // ---- Using items in the pool game ----

    /// <summary>Plays with this item: a cue or a table cloth. Equipping another one of the same kind replaces it.</summary>
    public async Task EquipAsync(UserId user, Guid itemId, CancellationToken ct = default)
    {
        var item = await OwnedAsync(user, itemId, ct);
        if (!item.IsOpen) throw new DomainException("Öppna det först, så får du se vad det är.");
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        switch (item.KindKey)
        {
            case BarItems.CueKey: account.EquipCue(item.Id); break;
            case BarItems.FeltKey: account.EquipFelt(item.Id); break;
            default: throw new DomainException("Det föremålet går inte att spela med.");
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Goes back to the plain cue or cloth.</summary>
    public async Task UnequipAsync(UserId user, string kindKey, CancellationToken ct = default)
    {
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        if (kindKey == BarItems.CueKey) account.EquipCue(null);
        else if (kindKey == BarItems.FeltKey) account.EquipFelt(null);
        else throw new DomainException("Det föremålet går inte att spela med.");
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>The cue and cloth each of the given players has chosen.</summary>
    public async Task<IReadOnlyDictionary<UserId, Loadout>> LoadoutsAsync(IReadOnlyCollection<UserId> players, CancellationToken ct = default)
    {
        var result = new Dictionary<UserId, Loadout>();
        foreach (var account in await users.GetManyAsync(players.ToList(), ct))
        {
            var cue = account.CueItemId is { } c ? await items.GetAsync(c, ct) : null;
            var felt = account.FeltItemId is { } f ? await items.GetAsync(f, ct) : null;
            cue = cue is { OwnerId: var o, IsOpen: true } && o == account.Id && cue.KindKey == BarItems.CueKey ? cue : null;
            felt = felt is { OwnerId: var p, IsOpen: true } && p == account.Id && felt.KindKey == BarItems.FeltKey ? felt : null;
            result[account.Id] = new Loadout(
                cue is null ? ItemLooks.DefaultCue : ItemLooks.Cue(cue.BarId, cue.Float),
                felt is null ? ItemLooks.DefaultFelt : ItemLooks.Felt(felt.BarId, felt.Float),
                cue?.Name, felt?.Name);
        }
        return result;
    }

    /// <summary>An item the user can put up as a stake: opened, theirs and not already in a game.</summary>
    public async Task<IReadOnlyList<InventoryEntry>> StakeCandidatesAsync(UserId user, CancellationToken ct = default)
    {
        var account = await users.GetAsync(user, ct);
        return (await items.ListForUserAsync(user, ct)).Where(i => i.IsOpen && !i.IsLocked)
            .OrderByDescending(i => i.Value).Select(i => Entry(i, account)).ToList();
    }

    // ---- Helpers ----

    internal static void ClearEquipped(User account, Guid itemId)
    {
        if (account.ShowcaseIds.Contains(itemId)) account.SetShowcase(account.ShowcaseIds.Where(id => id != itemId));
        if (account.CueItemId == itemId) account.EquipCue(null);
        if (account.FeltItemId == itemId) account.EquipFelt(null);
    }

    private async Task<InventoryItem> OwnedAsync(UserId user, Guid itemId, CancellationToken ct)
    {
        var item = await items.GetAsync(itemId, ct) ?? throw new DomainException("Vi hittar inte det föremålet.");
        if (item.OwnerId != user) throw new DomainException("Det föremålet ligger inte hos dig.");
        return item;
    }

    public static InventoryEntry Entry(InventoryItem i, User? owner = null) => new(
        i.Id, i.IsOpen ? i.Name : "Okänt föremål", i.IsOpen ? i.Kind.Emoji : "📦", i.BarId, i.BarName, i.FoundAt, i.IsOpen,
        i.IsOpen ? i.Float : null, i.IsOpen ? i.Wear : null, i.IsOpen ? i.Value : null,
        i.IsOpen ? i.KindKey : "", i.IsLocked, owner is not null && (owner.CueItemId == i.Id || owner.FeltItemId == i.Id),
        i.IsOpen && i.KindKey == BarItems.CueKey ? ItemLooks.Cue(i.BarId, i.Float) : null,
        i.IsOpen && i.KindKey == BarItems.FeltKey ? ItemLooks.Felt(i.BarId, i.Float) : null,
        i.IsOpen && i.IsSkin ? SkinInfo.PictureUrl(i.SkinId!) : null, i.IsOpen && i.IsSkin ? i.SkinColor : null,
        i.IsOpen && i.IsSkin ? i.PatternSeed : null, i.IsOpen && i.IsSkin ? SkinGrades.Name(i.SkinGradeValue) : null, i.IsSkin,
        i.IsOpen ? PatternTiers.Label(i.PatternTier) : null, i.IsOpen && i.KindKey == BarItems.CueKey ? i.StatTrakWins ?? 0 : null,
        owner is not null && owner.ShowcaseIds.Contains(i.Id));
}
