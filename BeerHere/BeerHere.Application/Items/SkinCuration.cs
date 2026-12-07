namespace BeerHere.Application.Items;

/// <summary>
/// Which skins are good enough to be found, traded up to and gifted by default: every knife and glove worth having, and the
/// top skins of the guns people care about (AK-47, AWP, M4A4, M4A1-S, Desert Eagle). Camouflage knives, plain stock knives and
/// anything cheap are left out.
/// </summary>
public static class SkinCuration
{
    /// <summary>The guns that count. Only their pink, red and rarer skins are kept.</summary>
    public static readonly IReadOnlyList<string> Guns = ["AK-47", "AWP", "M4A4", "M4A1-S", "Desert Eagle"];

    /// <summary>A few well-known skins that sit just under pink but are loved anyway.</summary>
    public static readonly IReadOnlyList<string> Loved = ["Desert Eagle | Blaze", "AWP | Lightning Strike", "AWP | Graphite", "AK-47 | Redline"];

    /// <summary>Knife and glove finishes that look like nothing much: camouflage, plain steel and worn-out looks.</summary>
    public static readonly IReadOnlyList<string> Dull =
    [
        "", "Forest DDPAT", "Boreal Forest", "Safari Mesh", "Scorched", "Urban Masked", "Stained", "Blue Steel", "Rust Coat",
        "Night Stripe", "Night", "Ultraviolet", "Spruce DDPAT", "Arboreal", "Badlands", "Duct Tape", "Leather", "Turtle", "Garden",
    ];

    public static bool IsCool(SkinInfo skin)
    {
        if (skin.Category is "Knives" or "Gloves") return !Dull.Contains(skin.Pattern, StringComparer.OrdinalIgnoreCase);
        if (!Guns.Contains(skin.Weapon)) return false;
        return skin.Grade >= BeerHere.Domain.Items.SkinGrade.Classified || Loved.Contains(skin.Name, StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<SkinInfo> Cool(IEnumerable<SkinInfo> all) => all.Where(IsCool).ToList();
}
