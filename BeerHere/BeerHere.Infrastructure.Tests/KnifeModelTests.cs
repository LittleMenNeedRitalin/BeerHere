using System.Text.Json;
using BeerHere.Application.Items;
using BeerHere.Domain.Items;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class KnifeModelTests
{
    private static string? Find(params string[] relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine([dir.FullName, "BeerHere", .. relative]);
            if (File.Exists(candidate) || Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    [Theory]
    [InlineData("★ Karambit | Fade", "karambit")]
    [InlineData("★ Butterfly Knife | Doppler", "butterfly-knife")]
    [InlineData("★ M9 Bayonet | Case Hardened", "m9-bayonet")]
    [InlineData("★ StatTrak™ Shadow Daggers | Slaughter", "shadow-daggers")]
    [InlineData("AK-47 | Redline", "ak-47")]
    public void The_model_of_a_skin_is_named_after_its_weapon(string skin, string slug)
    {
        var model = new InspectModel(skin, "🔪", "/skins/x.png", "#fff", null, Wear.FactoryNew, 0.01, 1, null, "Bar", DateTimeOffset.UnixEpoch, true, "Skin");
        Assert.Equal(slug, model.ModelSlug);
    }

    [Fact]
    public void Every_knife_in_the_skin_list_has_a_3d_model_and_every_model_is_a_real_glb_file()
    {
        var list = Find("skins", "skins.json");
        var models = Find("models");
        if (list is null || models is null || !Directory.EnumerateFiles(models, "*.glb").Any()) return;   // nothing downloaded or exported yet

        var skins = JsonSerializer.Deserialize<List<SkinInfo>>(File.ReadAllText(list), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var knives = skins.Where(s => s.Category == "Knives").Select(s => s.Name.Replace("★", "").Replace("StatTrak™", "").Split('|')[0].Trim().ToLowerInvariant())
            .Select(w => System.Text.RegularExpressions.Regex.Replace(w, "[^a-z0-9]+", "-").Trim('-')).Distinct().ToList();

        Assert.NotEmpty(knives);
        var missing = knives.Where(k => !File.Exists(Path.Combine(models, k + ".glb"))).ToList();
        Assert.True(missing.Count == 0, "no model for: " + string.Join(", ", missing));

        foreach (var file in Directory.EnumerateFiles(models, "*.glb"))
        {
            var head = File.ReadAllBytes(file).Take(4).ToArray();
            Assert.True(head.SequenceEqual("glTF"u8.ToArray()), file + " is not a glb file");
        }
    }
}
