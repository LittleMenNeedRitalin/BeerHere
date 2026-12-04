using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>A skin as shown in the gift search.</summary>
public sealed record GiftSkin(string Id, string Name, string GradeName, string Color, double MinFloat, double MaxFloat, string ImageUrl);

/// <summary>Which skins to list. Rare is the red and the gold ones (and the single contraband).</summary>
public enum GiftGrade { Rare, Gold, Red, Pink, All }

/// <summary>One page of skins to choose from, and how many there are in all.</summary>
public sealed record GiftSkinPage(IReadOnlyList<GiftSkin> Skins, int Total);

/// <summary>What was given, for the confirmation.</summary>
public sealed record GiftResult(string Recipient, string Skin, double Float, int PatternSeed, bool Opened);

/// <summary>
/// The owner of the app (the super admin) can give any user a weapon skin: it lands in their inventory and they get a notification.
/// Everyone else is refused.
/// </summary>
public sealed class AdminGiftService(
    IUserRepository users,
    IInventoryRepository items,
    ISkinCatalog skins,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxResults = 12;
    public const int MaxMessageLength = 160;

    public async Task<IReadOnlyList<UserSummary>> SearchUsersAsync(UserId admin, string term, CancellationToken ct = default)
    {
        await RequireSuperAdminAsync(admin, ct);
        if (term.Trim().Length < 2) return [];
        var now = clock.GetUtcNow();
        return (await users.SearchByNameAsync(term.Trim(), MaxResults, ct)).Select(u => UserSummary.From(u, now)).ToList();
    }

    /// <summary>
    /// The skins to choose from, rarest first. The grade filter and the category (like "Knives" or "Gloves") narrow it down, and the words
    /// of the search must all be in the name. It is meant to be browsed, so with no search it lists the whole group.
    /// </summary>
    public async Task<GiftSkinPage> SearchSkinsAsync(UserId admin, string term, GiftGrade grade = GiftGrade.Rare, string? category = null, int take = 40, CancellationToken ct = default)
    {
        await RequireSuperAdminAsync(admin, ct);
        var words = (term ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = (await skins.ListAsync(ct))
            .Where(s => InGrade(s.Grade, grade))
            .Where(s => string.IsNullOrEmpty(category) || s.Category == category)
            .Where(s => words.All(w => s.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => s.Grade).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var shown = found.Take(Math.Clamp(take, 1, 200))
            .Select(s => new GiftSkin(s.Id, s.Name, SkinGrades.Name(s.Grade), s.Color, s.MinFloat, s.MaxFloat, SkinInfo.PictureUrl(s.Id))).ToList();
        return new GiftSkinPage(shown, found.Count);
    }

    private static bool InGrade(SkinGrade skin, GiftGrade filter) => filter switch
    {
        GiftGrade.Rare => skin is SkinGrade.RareSpecial or SkinGrade.Covert or SkinGrade.Contraband,
        GiftGrade.Gold => skin == SkinGrade.RareSpecial,
        GiftGrade.Red => skin == SkinGrade.Covert,
        GiftGrade.Pink => skin == SkinGrade.Classified,
        _ => true,
    };

    /// <summary>
    /// Gives the skin. The float is kept inside the skin's own range, and the pattern number is 0 to 999.
    /// A closed gift is opened by the receiver with the spinning reel.
    /// </summary>
    public async Task<GiftResult> GiveSkinAsync(
        UserId admin, UserId recipient, string skinId, double floatValue, int patternSeed, bool opened, string? message, CancellationToken ct = default)
    {
        var giver = await RequireSuperAdminAsync(admin, ct);
        var receiver = await users.GetAsync(recipient, ct) ?? throw new DomainException("Användaren finns inte.");
        var skin = await skins.FindAsync(skinId, ct) ?? throw new DomainException("Skinet finns inte i listan.");
        if (message is { Length: > MaxMessageLength }) throw new DomainException($"Meddelandet får vara högst {MaxMessageLength} tecken.");
        if (patternSeed is < 0 or > 999) throw new DomainException("Mönstret ska vara ett tal mellan 0 och 999.");
        if (!double.IsFinite(floatValue)) throw new DomainException("Ogiltigt float.");

        var now = clock.GetUtcNow();
        var value = Math.Clamp(floatValue, skin.MinFloat, skin.MaxFloat);
        var item = InventoryItem.FindSkin(recipient, "gift", $"Gåva från {giver.DisplayName}", skin.ToData(), value, patternSeed, now);
        if (opened) item.Open(now);
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var note = string.IsNullOrWhiteSpace(message) ? "" : $" ”{message.Trim()}”";
        await notifications.NotifyAsync(recipient, NotificationKind.System, $"{giver.DisplayName} skickade dig ett vapen 🎁",
            $"{skin.Name}, mönster #{patternSeed}.{note} Öppna det i förrådet.", "/inventory", ct);
        return new GiftResult(receiver.DisplayName, skin.Name, value, patternSeed, opened);
    }

    private async Task<User> RequireSuperAdminAsync(UserId admin, CancellationToken ct)
    {
        var account = await users.GetAsync(admin, ct);
        if (account is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
        return account;
    }
}
