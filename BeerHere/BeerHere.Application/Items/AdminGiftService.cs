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
public enum GiftGrade { Rare, Gold, Red, Pink, All, Best }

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
    BeerHere.Domain.Friendships.IFriendshipRepository friendships,
    IInventoryRepository items,
    ISkinCatalog skins,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxResults = 12;
    public const int MaxMessageLength = 160;

    /// <summary>The admin's own friends, for a quick pick.</summary>
    public async Task<IReadOnlyList<UserSummary>> FriendsAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireSuperAdminAsync(admin, ct);
        var now = clock.GetUtcNow();
        return (await users.GetManyAsync(await friendships.ListFriendIdsAsync(admin, ct), ct)).OrderBy(u => u.DisplayName).Select(u => UserSummary.From(u, now)).ToList();
    }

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
        var found = (await skins.ListAllAsync(ct))
            .Where(s => InGrade(s.Grade, grade))
            .Where(s => grade != GiftGrade.Best || SkinCuration.IsCool(s))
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
        _ => true,   // All and Best are decided on the whole skin, below
    };

    /// <summary>
    /// Gives the skin. The float is kept inside the skin's own range, and the pattern number is 0 to 999.
    /// A closed gift is opened by the receiver with the spinning reel.
    /// </summary>
    public async Task<GiftResult> GiveSkinAsync(
        UserId admin, UserId recipient, string skinId, double floatValue, int patternSeed, bool opened, string? message, CancellationToken ct = default)
    {
        var giver = await RequireSuperAdminAsync(admin, ct);
        var receiver = await users.GetAsync(recipient, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var skin = await skins.FindAsync(skinId, ct) ?? throw new DomainException("Det skinet hittar vi inte i listan.");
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

    /// <summary>
    /// A surprise: a really good skin, picked at random (knives and gloves are the likeliest, then red ones), sent closed so that the receiver
    /// finds out what it is with the spinning reel. The notification does not say what it is. The owner is told what was sent.
    /// </summary>
    public async Task<GiftResult> SurpriseAsync(UserId admin, UserId recipient, string? message, Random? random = null, CancellationToken ct = default)
    {
        var giver = await RequireSuperAdminAsync(admin, ct);
        var receiver = await users.GetAsync(recipient, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        if (message is { Length: > MaxMessageLength }) throw new DomainException($"Meddelandet får vara högst {MaxMessageLength} tecken.");
        random ??= Random.Shared;

        var note = string.IsNullOrWhiteSpace(message) ? "" : $" ”{message.Trim()}”";
        return await GrantRandomAsync(recipient, receiver.DisplayName, $"{giver.DisplayName} har en överraskning till dig 🎁",
            $"Öppna den i förrådet och se vad det är.{note}", random, ct);
    }

    /// <summary>
    /// Gives a really good random skin (a knife, gloves or a red one), closed, with the given notification. Used for surprises and for prizes,
    /// so it does not ask who is giving: whoever calls it has already decided that.
    /// </summary>
    public async Task<GiftResult> GrantRandomAsync(UserId recipient, string recipientName, string title, string body, Random? random = null, CancellationToken ct = default)
    {
        random ??= Random.Shared;
        var pool = (await skins.ListAllAsync(ct)).Where(s => SkinCuration.IsCool(s) && s.Grade >= SkinGrade.Covert).ToList();
        if (pool.Count == 0) throw new DomainException("Det finns inga skins att överraska med just nu.");

        // the grades are weighted as they are at the bars, so a knife is likelier than a contraband
        var weights = pool.Select(s => SkinGrades.BarShare(s.Grade) / pool.Count(x => x.Grade == s.Grade)).ToList();
        var pick = random.NextDouble() * weights.Sum();
        var skin = pool[^1];
        for (var i = 0; i < pool.Count; i++) { pick -= weights[i]; if (pick <= 0) { skin = pool[i]; break; } }

        var value = skin.MinFloat + WearTiers.Roll(random, 2) * (skin.MaxFloat - skin.MinFloat);
        var seed = random.Next(1000);
        var item = InventoryItem.FindSkin(recipient, "gift", "Gåva", skin.ToData(), value, seed, clock.GetUtcNow());
        await items.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(recipient, NotificationKind.System, title, body, "/inventory", ct);
        return new GiftResult(recipientName, skin.Name, item.Float, seed, false);
    }

    private async Task<User> RequireSuperAdminAsync(UserId admin, CancellationToken ct)
    {
        var account = await users.GetAsync(admin, ct);
        if (account is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
        return account;
    }
}
