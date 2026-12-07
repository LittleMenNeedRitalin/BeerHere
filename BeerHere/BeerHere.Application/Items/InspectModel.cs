using BeerHere.Domain.Items;

namespace BeerHere.Application.Items;

/// <summary>Everything the inspect view shows about one item: the picture, the float, the grade, the pattern, the value and where it was found.</summary>
public sealed record InspectModel(
    string Name, string Emoji, string? ImageUrl, string Color, string? GradeName, Wear Wear, double Float, int Value,
    int? PatternSeed, string BarName, DateTimeOffset FoundAt, bool IsSkin, string KindLabel, string? PatternLabel = null, int? StatTrak = null)
{
    /// <summary>The colour of a wear tier, for items that have no colour of their own.</summary>
    public static string WearColor(Wear wear) => wear switch
    {
        Wear.FactoryNew => "#ffcd46", Wear.MinimalWear => "#46c8aa", Wear.FieldTested => "#5a96f0", Wear.WellWorn => "#f08c3c", _ => "#968e84",
    };

    /// <summary>
    /// The name of the 3D model file for a skin's weapon: "★ Karambit | Fade" is "karambit", "AK-47 | Redline" is "ak-47".
    /// Null for things that are not weapon skins.
    /// </summary>
    public string? ModelSlug
    {
        get
        {
            if (!IsSkin) return null;
            var weapon = Name.Replace("★", "").Replace("StatTrak™", "").Split('|')[0].Trim().ToLowerInvariant();
            var slug = System.Text.RegularExpressions.Regex.Replace(weapon, "[^a-z0-9]+", "-").Trim('-');
            return slug.Length is > 0 and <= 40 ? slug : null;
        }
    }

    /// <summary>Whether the skin picture can be laid over a 3D model. The picture of gloves shows a pair, so it does not fit one model.</summary>
    public bool CanProjectSkin => IsSkin && ModelSlug is { } slug && !slug.EndsWith("gloves", StringComparison.Ordinal) && slug != "hand-wraps";

    public static InspectModel From(InventoryItem i) => new(
        i.Name, i.Kind.Emoji, i.IsSkin ? SkinInfo.PictureUrl(i.SkinId!) : null,
        i.IsSkin ? i.SkinColor ?? WearColor(i.Wear) : WearColor(i.Wear), i.IsSkin ? SkinGrades.Name(i.SkinGradeValue) : null,
        i.Wear, i.Float, i.Value, i.PatternSeed, i.BarName, i.FoundAt, i.IsSkin,
        i.IsSkin ? "Skin" : i.KindKey switch { BarItems.CueKey => "Biljardkö", BarItems.FeltKey => "Bordsduk", _ => i.Kind.Name },
        PatternTiers.Label(i.PatternTier), i.KindKey == BarItems.CueKey ? i.StatTrakWins ?? 0 : null);

    /// <summary>From an item the owner has opened (the entry carries nothing for closed items).</summary>
    public static InspectModel? From(InventoryEntry e) => e is { IsOpen: true, Float: { } f, Wear: { } w, Value: { } v }
        ? new InspectModel(e.Name, e.Emoji, e.ImageUrl, e.Color ?? WearColor(w), e.GradeName, w, f, v, e.PatternSeed, e.BarName, e.FoundAt, e.IsSkin,
            e.IsSkin ? "Skin" : e.KindKey switch { BarItems.CueKey => "Biljardkö", BarItems.FeltKey => "Bordsduk", _ => "Föremål" }, e.PatternLabel, e.StatTrak)
        : null;
}
