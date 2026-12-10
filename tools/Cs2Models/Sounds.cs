using System.Text.Json;
using System.Text.RegularExpressions;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;

/// <summary>
/// Reads the sounds of the weapons straight from the game: the shots, the draw and the sounds that go with the inspect animation (each is named after the
/// animation frame it belongs to). Saved as they are in the game (mp3 or wav) with an index that says which is which.
/// </summary>
internal static class Sounds
{
    // the name the inspect view uses, the folder in the game and the files in it (a regular expression on the file name)
    private sealed record Weapon(string Slug, string Folder, string Fire, string Draw, string? Inspect);

    private static readonly Weapon[] Weapons =
    [
        new("ak-47", "ak47", "^ak47_0[1-4]$", "^ak47_draw$", @"^ak47_inspect_f(\d+)$"),
        new("m4a4", "m4a1", "^m4a1_0[1-4]$", "^m4a1_draw$", null),
        new("m4a1-s", "m4a1", "^m4a1_silencer_01$", "^m4a1_draw$", null),
        new("desert-eagle", "deagle", "^deagle_0[1-2]$", "^de_draw$", @"^deagle_special_lookat_f(\d+)$"),
    ];

    public static void Export(Package package, string output)
    {
        Directory.CreateDirectory(output);
        var entries = package.Entries.SelectMany(e => e.Value ?? []).Where(e => e.TypeName == "vsnd_c").ToList();
        var index = new Dictionary<string, object>();

        foreach (var w in Weapons)
        {
            var inFolder = entries.Where(e => e.DirectoryName == "sounds/weapons/" + w.Folder).ToList();
            var fire = inFolder.Where(e => Regex.IsMatch(e.FileName!, w.Fire)).OrderBy(e => e.FileName).Select(e => Save(package, e, output, w.Slug)).Where(f => f is not null).ToList();
            var draw = inFolder.Where(e => Regex.IsMatch(e.FileName!, w.Draw)).Select(e => Save(package, e, output, w.Slug)).FirstOrDefault(f => f is not null);
            var inspect = w.Inspect is null ? [] : inFolder.Select(e => (Entry: e, Match: Regex.Match(e.FileName!, w.Inspect))).Where(x => x.Match.Success)
                .OrderBy(x => int.Parse(x.Match.Groups[1].Value)).Select(x => new { frame = int.Parse(x.Match.Groups[1].Value), file = Save(package, x.Entry, output, w.Slug) }).Where(x => x.file is not null).ToList();
            index[w.Slug] = new { fire, draw, inspect };
            Console.WriteLine($"{w.Slug,-14} fire {fire.Count}  draw {(draw is null ? "-" : "yes")}  inspect {inspect.Count}");
        }

        // the knives share a few draw sounds
        var knifeDraws = entries.Where(e => e.DirectoryName == "sounds/weapons/knife" && Regex.IsMatch(e.FileName!, "^knife_draw_med_clean_0[1-4]$")).OrderBy(e => e.FileName)
            .Select(e => Save(package, e, output, "knife")).Where(f => f is not null).ToList();
        index["knife"] = new { fire = new List<string?>(), draw = knifeDraws.FirstOrDefault(), drawAll = knifeDraws, inspect = new List<object>() };
        Console.WriteLine($"knife          draw {knifeDraws.Count}");

        File.WriteAllText(Path.Combine(output, "index.json"), JsonSerializer.Serialize(index));
    }

    private static string? Save(Package package, PackageEntry entry, string output, string folder)
    {
        try
        {
            using var resource = new Resource();
            using var stream = new MemoryStream();
            package.ReadEntry(entry, out var bytes);
            resource.Read(new MemoryStream(bytes));
            if (resource.DataBlock is not Sound sound) return null;
            using var audio = sound.GetSoundStream();
            var ext = sound.SoundType == Sound.AudioFileType.MP3 ? "mp3" : "wav";
            var file = folder + "/" + entry.FileName + "." + ext;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(output, file))!);
            using var target = File.Create(Path.Combine(output, file));
            audio.CopyTo(target);
            return file;
        }
        catch (Exception ex) { Console.WriteLine($"   {entry.FileName}: {ex.Message}"); return null; }
    }
}
