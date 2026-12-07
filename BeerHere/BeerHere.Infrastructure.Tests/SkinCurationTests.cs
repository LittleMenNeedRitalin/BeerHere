using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class SkinCurationTests
{
    private static SkinInfo Skin(string weapon, string pattern, string category, SkinGrade grade) =>
        new("id-" + weapon + pattern, $"{weapon} | {pattern}", weapon, pattern, category, grade, SkinGrades.Name(grade), "#fff", 0, 1, "https://x");

    [Theory]
    [InlineData("Karambit", "Fade", "Knives", SkinGrade.Covert, true)]
    [InlineData("Karambit", "Case Hardened", "Knives", SkinGrade.Covert, true)]
    [InlineData("Karambit", "Safari Mesh", "Knives", SkinGrade.Covert, false)]       // camouflage
    [InlineData("Bayonet", "", "Knives", SkinGrade.Covert, false)]                    // plain stock knife
    [InlineData("Sport Gloves", "Pandora's Box", "Gloves", SkinGrade.RareSpecial, true)]
    [InlineData("Hand Wraps", "Spruce DDPAT", "Gloves", SkinGrade.RareSpecial, false)]
    [InlineData("AK-47", "Fire Serpent", "Rifles", SkinGrade.Covert, true)]
    [InlineData("AK-47", "Redline", "Rifles", SkinGrade.Classified, true)]
    [InlineData("AK-47", "Safety Net", "Rifles", SkinGrade.MilSpec, false)]
    [InlineData("AWP", "Dragon Lore", "Rifles", SkinGrade.Covert, true)]
    [InlineData("AWP", "Lightning Strike", "Rifles", SkinGrade.Restricted, true)]    // loved, even though it is a step lower
    [InlineData("AWP", "Pit Viper", "Rifles", SkinGrade.Restricted, false)]
    [InlineData("M4A4", "Howl", "Rifles", SkinGrade.Contraband, true)]
    [InlineData("Glock-18", "Fade", "Pistols", SkinGrade.Restricted, false)]          // not one of the guns that count
    [InlineData("P250", "Sand Dune", "Pistols", SkinGrade.Consumer, false)]
    public void Only_the_good_skins_are_kept(string weapon, string pattern, string category, SkinGrade grade, bool kept) =>
        Assert.Equal(kept, SkinCuration.IsCool(Skin(weapon, pattern, category, grade)));

    [Fact]
    public async Task The_real_list_is_cut_down_to_the_best_and_every_bar_still_gets_a_skin_from_it()
    {
        var file = FindList();
        if (file is null) return;   // the list is downloaded on first start, so there may be none on a fresh checkout

        var all = System.Text.Json.JsonSerializer.Deserialize<List<SkinInfo>>(await File.ReadAllTextAsync(file), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var best = SkinCuration.Cool(all);

        Assert.InRange(best.Count, 100, all.Count / 2);
        Assert.DoesNotContain(best, s => s.Grade < SkinGrade.Restricted);
        Assert.All(best.Where(s => s.Category is not ("Knives" or "Gloves")), s => Assert.Contains(s.Weapon, SkinCuration.Guns));

        var found = Enumerable.Range(0, 400).Select(i => BarSkins.For(best, $"osm:node/{i}")).ToList();
        Assert.All(found, s => Assert.NotNull(s));
        var knivesAndGloves = found.Count(s => s!.Category is "Knives" or "Gloves");
        Assert.InRange(knivesAndGloves, 80, 260);        // a good share, but not nearly all
    }

    private static string? FindList()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "BeerHere", "skins", "skins.json");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
