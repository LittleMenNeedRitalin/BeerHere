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
    string KindKey = "", bool IsLocked = false, bool IsEquipped = false, CueLook? Cue = null, FeltLook? Felt = null);

public sealed record InventoryView(IReadOnlyList<InventoryEntry> Items, int Unopened, int Coins);

/// <summary>What a player plays pool with: the cue and the table cloth they have chosen, or the plain ones.</summary>
public sealed record Loadout(CueLook Cue, FeltLook Felt, string? CueName, string? FeltName)
{
    public static readonly Loadout Plain = new(ItemLooks.DefaultCue, ItemLooks.DefaultFelt, null, null);
}

public sealed class InventoryService(
    IInventoryRepository items,
    IUserRepository users,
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
        return item;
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
        if (!item.IsOpen) throw new DomainException("Öppna föremålet först.");
        if (item.IsLocked) throw new DomainException("Föremålet är med i ett spel just nu.");
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Användaren finns inte.");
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
        if (!item.IsOpen) throw new DomainException("Öppna föremålet först.");
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Användaren finns inte.");
        switch (item.KindKey)
        {
            case BarItems.CueKey: account.EquipCue(item.Id); break;
            case BarItems.FeltKey: account.EquipFelt(item.Id); break;
            default: throw new DomainException("Det går inte att spela med det föremålet.");
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Goes back to the plain cue or cloth.</summary>
    public async Task UnequipAsync(UserId user, string kindKey, CancellationToken ct = default)
    {
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Användaren finns inte.");
        if (kindKey == BarItems.CueKey) account.EquipCue(null);
        else if (kindKey == BarItems.FeltKey) account.EquipFelt(null);
        else throw new DomainException("Det går inte att spela med det föremålet.");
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
        if (account.CueItemId == itemId) account.EquipCue(null);
        if (account.FeltItemId == itemId) account.EquipFelt(null);
    }

    private async Task<InventoryItem> OwnedAsync(UserId user, Guid itemId, CancellationToken ct)
    {
        var item = await items.GetAsync(itemId, ct) ?? throw new DomainException("Föremålet finns inte.");
        if (item.OwnerId != user) throw new DomainException("Det där är inte ditt föremål.");
        return item;
    }

    public static InventoryEntry Entry(InventoryItem i, User? owner = null) => new(
        i.Id, i.IsOpen ? i.Name : "Okänt föremål", i.IsOpen ? i.Kind.Emoji : "📦", i.BarId, i.BarName, i.FoundAt, i.IsOpen,
        i.IsOpen ? i.Float : null, i.IsOpen ? i.Wear : null, i.IsOpen ? i.Value : null,
        i.IsOpen ? i.KindKey : "", i.IsLocked, owner is not null && (owner.CueItemId == i.Id || owner.FeltItemId == i.Id),
        i.IsOpen && i.KindKey == BarItems.CueKey ? ItemLooks.Cue(i.BarId, i.Float) : null,
        i.IsOpen && i.KindKey == BarItems.FeltKey ? ItemLooks.Felt(i.BarId, i.Float) : null);
}
