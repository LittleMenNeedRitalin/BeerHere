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
    bool IsOpen, double? Float, Wear? Wear, int? Value);

public sealed record InventoryView(IReadOnlyList<InventoryEntry> Items, int Unopened, int Coins);

public sealed class InventoryService(
    IInventoryRepository items,
    IUserRepository users,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>
    /// Called when someone has checked in at a bar: they find one of the things that bar has, closed. Which one, and how worn,
    /// is up to chance.
    /// </summary>
    public async Task<InventoryItem> FindAtCheckInAsync(UserId user, string barId, string barName, CancellationToken ct = default)
    {
        var barItems = BarItems.ForBar(barId, barName);
        var found = barItems[Random.Shared.Next(barItems.Count)];
        var item = InventoryItem.Find(user, found, WearTiers.Roll(Random.Shared), clock.GetUtcNow());
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(user, NotificationKind.System, $"Du hittade något på {barName} {found.Kind.Emoji}",
            "Öppna det i förrådet för att se hur slitet det är.", "/inventory", ct);
        return item;
    }

    public async Task<InventoryView> GetAsync(UserId user, CancellationToken ct = default)
    {
        var all = await items.ListForUserAsync(user, ct);
        var coins = (await users.GetAsync(user, ct))?.Coins ?? 0;
        return new InventoryView(
            all.OrderBy(i => i.IsOpen).ThenBy(i => i.IsOpen ? i.Float : 0).ThenByDescending(i => i.FoundAt).Select(Entry).ToList(),
            all.Count(i => !i.IsOpen), coins);
    }

    /// <summary>Opens an item and shows how worn it is.</summary>
    public async Task<InventoryEntry> OpenAsync(UserId user, Guid itemId, CancellationToken ct = default)
    {
        var item = await OwnedAsync(user, itemId, ct);
        item.Open(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return Entry(item);
    }

    /// <summary>Sells an opened item for coins. The cleaner the item, the more it is worth.</summary>
    public async Task<int> SellAsync(UserId user, Guid itemId, CancellationToken ct = default)
    {
        var item = await OwnedAsync(user, itemId, ct);
        if (!item.IsOpen) throw new DomainException("Öppna föremålet först.");
        var account = await users.GetAsync(user, ct) ?? throw new DomainException("Användaren finns inte.");
        account.GiveCoins(item.Value);
        items.Remove(item);
        await unitOfWork.SaveChangesAsync(ct);
        return item.Value;
    }

    private async Task<InventoryItem> OwnedAsync(UserId user, Guid itemId, CancellationToken ct)
    {
        var item = await items.GetAsync(itemId, ct) ?? throw new DomainException("Föremålet finns inte.");
        if (item.OwnerId != user) throw new DomainException("Det där är inte ditt föremål.");
        return item;
    }

    private static InventoryEntry Entry(InventoryItem i) => new(
        i.Id, i.IsOpen ? i.Name : "Okänt föremål", i.IsOpen ? i.Kind.Emoji : "📦", i.BarId, i.BarName, i.FoundAt, i.IsOpen,
        i.IsOpen ? i.Float : null, i.IsOpen ? i.Wear : null, i.IsOpen ? i.Value : null);
}
