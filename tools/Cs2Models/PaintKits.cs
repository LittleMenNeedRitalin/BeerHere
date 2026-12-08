using System.Text.Json;
using System.Text.RegularExpressions;
using SkiaSharp;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;

/// <summary>
/// Reads the paint of the weapon skins from the game: which paint kit a skin is ("AK-47 | Redline" is the kit "cu_ak47_cobra"), the material that
/// belongs to the kit (a pattern picture, a normal map, four colours and a few numbers) and the pictures themselves, scaled down and saved as JPEG.
/// </summary>
internal static class PaintKits
{
    // the weapons to do, as the game names them, and as the skin list names them
    private static readonly Dictionary<string, string> Weapons = new()
    {
        ["weapon_ak47"] = "AK-47", ["weapon_awp"] = "AWP", ["weapon_m4a1"] = "M4A4", ["weapon_m4a1_silencer"] = "M4A1-S", ["weapon_deagle"] = "Desert Eagle",
    };

    private static readonly string[] Pictures = ["g_tPattern", "g_tNormal", "g_tMasks", "g_tPaintRoughness", "g_tColor", "g_tAmbientOcclusion"];

    public static void Export(GameFileLoader loader, Package package, string textFolder, string output, int maxSize)
    {
        Directory.CreateDirectory(output);
        var items = File.ReadAllText(Path.Combine(textFolder, "items_game.txt"));
        // line by line: some texts contain quotation marks, which would put the pairs out of step if the file were read as a whole
        var english = File.ReadLines(Path.Combine(textFolder, "csgo_english.txt"))
            .Select(l => Regex.Match(l, "^\\s*\"([^\"]+)\"\\s+\"(.*)\"\\s*$")).Where(m => m.Success)
            .GroupBy(m => m.Groups[1].Value.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);

        // the kits: name -> the word the skin is called (the game's file has the kits in several places, so all of it is searched; a kit is a block with no blocks inside)
        var kits = new Dictionary<string, (string Tag, double Min, double Max)>();
        foreach (Match m in Regex.Matches(items, """
            "name"\s+"([^"]+)"([^{}]*?)"description_tag"\s+"#?([^"]+)"([^{}]*)\}
            """))
        {
            var body = m.Groups[2].Value + m.Groups[4].Value;
            double D(string key, double fallback) =>
                Regex.Match(body, "\"" + key + "\"\\s+\"([^\"]+)\"") is { Success: true } x ? double.Parse(x.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : fallback;
            kits[m.Groups[1].Value] = (m.Groups[3].Value, D("wear_remap_min", 0), D("wear_remap_max", 1));
        }

        // which kit belongs to which weapon: the item sets list them as "[kit]weapon_x"
        var pairs = Regex.Matches(items, "\"\\[([a-z0-9_]+)\\](weapon_[a-z0-9_]+)\"").Select(m => (Kit: m.Groups[1].Value, Weapon: m.Groups[2].Value)).Where(p => Weapons.ContainsKey(p.Weapon)).Distinct().ToList();

        var vmats = package.Entries.SelectMany(e => e.Value ?? []).Where(e => e.TypeName == "vmat_c" && e.DirectoryName == "materials/models/weapons/customization/paints/vmats").ToDictionary(e => e.FileName!, e => e);
        var index = new Dictionary<string, object>();
        var done = new Dictionary<string, string?>();   // the picture in the game -> the file it was saved as (a kit may share a picture with another)

        foreach (var (kit, weapon) in pairs.OrderBy(p => p.Weapon).ThenBy(p => p.Kit))
        {
            if (!kits.TryGetValue(kit, out var info) || !english.TryGetValue(info.Tag.ToLowerInvariant(), out var word)) { Console.WriteLine($"{kit}: no name"); continue; }
            var name = Weapons[weapon] + " | " + word;
            if (!vmats.TryGetValue(kit, out var vmat)) { Console.WriteLine($"{name}: no material ({kit})"); continue; }

            try
            {
                using var res = loader.LoadFile(vmat.GetFullPath());
                var mat = (Material)res!.DataBlock!;
                var style = mat.IntParams.GetValueOrDefault("F_PAINT_STYLE");
                var pictures = new Dictionary<string, string>();
                foreach (var key in Pictures)
                {
                    if (!mat.TextureParams.TryGetValue(key, out var path) || path.Contains("materials/default/", StringComparison.Ordinal)) continue;   // the stand-in pictures are not the skin's own
                    if (!done.ContainsKey(path)) done[path] = SavePicture(loader, path, output, kit + "/" + key[3..].ToLowerInvariant(), maxSize);
                    if (done[path] is { } saved) pictures[key[3..].ToLowerInvariant()] = saved;
                }
                float F(string key, float fallback) => mat.FloatParams.TryGetValue(key, out var v) ? v : fallback;
                var colors = Enumerable.Range(0, 4).Select(i => mat.VectorParams.TryGetValue("g_vColor" + i, out var v) ? new[] { v.X, v.Y, v.Z } : new[] { 1f, 1f, 1f }).ToList();
                index[name] = new
                {
                    kit, weapon = Weapons[weapon], style, pictures, colors,
                    roughness = F("g_flPaintRoughness", -1), metalness = F("g_flPaintMetalness", -1), brightness = F("g_flColorBrightness", 1),
                    patternScale = F("g_flPatternTexCoordScale", 1), wearMin = info.Min, wearMax = info.Max,
                    colorMode = mat.IntParams.GetValueOrDefault("g_nColorAdjustmentMode"),
                    patternRotation = F("g_flPatternTexCoordRotation", 0),
                    patternOffset = mat.VectorParams.TryGetValue("g_vPatternTexCoordOffset", out var po) ? new[] { po.X, po.Y } : new[] { 0f, 0f },
                };
                Console.WriteLine($"{name,-40} style {style} {string.Join(",", pictures.Keys)}");
            }
            catch (Exception ex) { Console.WriteLine($"{name}: failed ({ex.Message})"); }
        }
        File.WriteAllText(Path.Combine(output, "index.json"), JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"{index.Count} skins");
    }

    /// <summary>Saves a picture of the game as a JPEG, or as WebP when it has see-through parts (the pattern of some paints keeps a mask there). Returns the file name, relative to the output.</summary>
    private static string? SavePicture(GameFileLoader loader, string path, string output, string name, int maxSize)
    {
        try
        {
            using var res = loader.LoadFile(path + "_c");
            if (res?.DataBlock is not Texture texture) return null;
            using var bitmap = texture.GenerateBitmap();
            var scale = Math.Min(1.0, maxSize / (double)Math.Max(bitmap.Width, bitmap.Height));
            using var small = scale < 1 ? bitmap.Resize(new SKImageInfo((int)(bitmap.Width * scale), (int)(bitmap.Height * scale)), SKSamplingOptions.Default) : bitmap.Copy();
            var see = false;
            for (var y = 0; y < small.Height && !see; y++) for (var x = 0; x < small.Width; x++) if (small.GetPixel(x, y).Alpha < 250) { see = true; break; }
            var file = name + (see ? ".webp" : ".jpg");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(output, file))!);
            using var data = SKImage.FromBitmap(small).Encode(see ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Jpeg, see ? 92 : 82);
            File.WriteAllBytes(Path.Combine(output, file), data.ToArray());
            return file;
        }
        catch (Exception ex) { Console.WriteLine($"   picture {path}: {ex.Message}"); return null; }
    }
}
