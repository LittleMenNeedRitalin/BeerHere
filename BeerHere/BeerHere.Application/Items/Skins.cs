using BeerHere.Domain.Items;

namespace BeerHere.Application.Items;

/// <summary>A weapon skin from the catalog: what it is called, how rare it is, which floats it can have and what it looks like.</summary>
public sealed record SkinInfo(
    string Id, string Name, string Weapon, string Pattern, string Category,
    SkinGrade Grade, string RarityName, string Color, double MinFloat, double MaxFloat, string ImageUrl)
{
    public SkinData ToData() => new(Id, Name, ImageUrl, Grade, Color, Category);

    /// <summary>The address of the small picture in this app (see the skin picture endpoint).</summary>
    public static string PictureUrl(string skinId) => $"/skins/{Uri.EscapeDataString(skinId)}.png";
}

public sealed record SkinPicture(byte[] Data, string ContentType);

/// <summary>All the weapon skins there are. It can be empty (no network yet, or switched off), and the app works without it.</summary>
public interface ISkinCatalog
{
    /// <summary>The skins the game hands out: the best ones only (see <see cref="SkinCuration"/>).</summary>
    Task<IReadOnlyList<SkinInfo>> ListAsync(CancellationToken ct = default);

    /// <summary>Every skin, for the owner's gift page. Without a curated list it is the same as <see cref="ListAsync"/>.</summary>
    Task<IReadOnlyList<SkinInfo>> ListAllAsync(CancellationToken ct = default) => ListAsync(ct);

    Task<SkinInfo?> FindAsync(string id, CancellationToken ct = default);

    /// <summary>The small picture of a skin. Only skins that are in the catalog have one.</summary>
    Task<SkinPicture?> GetPictureAsync(string id, CancellationToken ct = default);
}

/// <summary>For when there is no catalog: no skins, so only the bars' own things are found.</summary>
public sealed class NoSkinCatalog : ISkinCatalog
{
    public Task<IReadOnlyList<SkinInfo>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SkinInfo>>([]);
    public Task<SkinInfo?> FindAsync(string id, CancellationToken ct = default) => Task.FromResult<SkinInfo?>(null);
    public Task<SkinPicture?> GetPictureAsync(string id, CancellationToken ct = default) => Task.FromResult<SkinPicture?>(null);
}

/// <summary>Which skin a bar has. It is the same for the same bar every time. Red (Covert) and gold (knives and gloves) are on about a third of the bars.</summary>
public static class BarSkins
{
    /// <summary>
    /// The famous knives. More than a third of the bars that have a ★ knife have one of these, so the ones everybody knows
    /// (like the Karambit | Case Hardened) can actually be found, instead of being lost among hundreds of others.
    /// </summary>
    public static readonly IReadOnlyList<string> Iconic =
    [
        "★ Karambit | Case Hardened", "★ Karambit | Fade", "★ Karambit | Doppler",
        "★ M9 Bayonet | Doppler", "★ Butterfly Knife | Fade", "★ Butterfly Knife | Case Hardened",
    ];

    /// <summary>Of the bars with a ★ knife, this share (per cent) get one of the famous knives.</summary>
    public const int IconicShare = 35;

    /// <summary>Of the bars with a ★ item, this share (per cent) have gloves and the rest have a knife.</summary>
    public const int GloveShare = 25;

    public static SkinInfo? For(IReadOnlyList<SkinInfo> catalog, string barId)
    {
        if (catalog.Count == 0) return null;

        var hash = Hash(barId + "|skin");
        var roll = hash % 100_000 / 1000.0;   // 0 to 100
        var grades = Enum.GetValues<SkinGrade>();

        // only grades that have skins count, so a list of only the best skins still gives every bar one (with a full list this changes nothing)
        var present = grades.Where(g => catalog.Any(s => s.Grade == g)).ToList();
        if (present.Count > 0)
        {
            roll *= present.Sum(SkinGrades.BarShare) / grades.Sum(SkinGrades.BarShare);
            grades = present.ToArray();
        }

        var picked = grades[0];
        var sum = 0.0;
        foreach (var grade in grades)
        {
            sum += SkinGrades.BarShare(grade);
            picked = grade;
            if (roll < sum) break;
        }

        // if the catalog has no skin of that grade, take the closest more common one
        var candidates = catalog.Where(s => s.Grade == picked).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        for (var g = (int)picked; candidates.Count == 0 && g > 0; )
            candidates = catalog.Where(s => (int)s.Grade == --g).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        if (candidates.Count == 0) candidates = catalog.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();

        if (picked == SkinGrade.RareSpecial)
        {
            // gold: first gloves or a knife, and then, among the knives, perhaps one of the famous ones
            var wantGloves = Hash(barId + "|gloves") % 100 < GloveShare;
            var ofKind = candidates.Where(c => (c.Category == "Gloves") == wantGloves).ToList();
            if (ofKind.Count > 0) candidates = ofKind;
            if (!wantGloves && Hash(barId + "|iconic") % 100 < IconicShare)
            {
                var famous = candidates.Where(c => Iconic.Contains(c.Name)).ToList();
                if (famous.Count > 0) candidates = famous;
            }
        }
        return candidates[(int)(Hash(barId + "|pick") % (uint)candidates.Count)];
    }

    /// <summary>The same small hash on every machine (the built-in one changes between runs).</summary>
    private static uint Hash(string text)
    {
        var h = 2166136261u;
        foreach (var c in text) h = (h ^ c) * 16777619u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
        return h;
    }
}
