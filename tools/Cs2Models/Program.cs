// Reads weapon models straight out of an installed Counter-Strike 2 and writes them as .glb files.
//
//   dotnet run --project tools/Cs2Models -- "<Counter-Strike folder>" <output folder> [--animations | --weapons]
//
//   (no option)    the knives, as <output>/<knife>.glb
//   --weapons      the guns (with their magazines) and the gloves, as <output>/weapons/*.glb and <output>/gloves/*.glb
//   --animations   the inspect and draw animations of the knives and the guns, as JSON
//
// Only the shape is exported (no textures): the inspect view lays the skin picture over it. The shapes are then turned and
// scaled by the scripts in tools/ (export-knives.js, export-weapons.js), which run this program.
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.IO;

var game = args.Length > 0 ? args[0] : @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive";
var output = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "raw");
Directory.CreateDirectory(output);

var vpk = Path.Combine(game, "game", "csgo", "pak01_dir.vpk");
if (!File.Exists(vpk)) { Console.Error.WriteLine($"Cannot find {vpk}"); return 1; }

using var package = new Package();
package.Read(vpk);
using var loader = new GameFileLoader(package, vpk);
var entries = package.Entries.SelectMany(e => e.Value ?? []).ToList();

if (args.Contains("--animations"))
{
    Animations.Export(loader, package, Path.Combine(output, "animations"));
    return 0;
}

if (args.Contains("--paintkits"))
{
    // needs the two text files from --dump-text in <output>/text
    PaintKits.Export(loader, package, Path.Combine(output, "text"), Path.Combine(output, "paintkits"), 512);
    return 0;
}

if (args.Contains("--dump-text"))
{
    foreach (var path in new[] { "scripts/items/items_game.txt", "resource/csgo_english.txt" })
    {
        var e = package.FindEntry(path)!; package.ReadEntry(e, out var bytes);
        File.WriteAllBytes(Path.Combine(output, Path.GetFileName(path)), bytes); Console.WriteLine(path + " " + bytes.Length);
    }
    return 0;
}

if (args.Contains("--vmat"))
{
    foreach (var name in args.SkipWhile(a => a != "--vmat").Skip(1))
    {
        var entry = entries.FirstOrDefault(e => e.TypeName == "vmat_c" && e.FileName == name);
        if (entry is null) { Console.WriteLine(name + ": not found"); continue; }
        using var res = loader.LoadFile(entry.GetFullPath());
        var mat = (ValveResourceFormat.ResourceTypes.Material)res!.DataBlock!;
        Console.WriteLine($"== {entry.GetFullPath()}  shader={mat.ShaderName}");
        foreach (var t in mat.TextureParams) Console.WriteLine("   tex  " + t.Key + " = " + t.Value);
        foreach (var f in mat.FloatParams) Console.WriteLine("   flt  " + f.Key + " = " + f.Value);
        foreach (var v in mat.VectorParams) Console.WriteLine("   vec  " + v.Key + " = " + v.Value);
        foreach (var i in mat.IntParams) Console.WriteLine("   int  " + i.Key + " = " + i.Value);
    }
    return 0;
}

if (args.Contains("--sounds"))
{
    Sounds.Export(package, Path.Combine(output, "sounds"));
    return 0;
}

if (args.Contains("--sounds-list"))
{
    var words = args.SkipWhile(a => a != "--sounds-list").Skip(1).ToArray();
    var found = entries.Where(e => e.TypeName is "vsnd_c" or "vsndevts_c" && words.All(w => e.GetFullPath().Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
    Console.WriteLine("sound entries: " + found.Count);
    foreach (var e in found.Take(60)) Console.WriteLine("  " + e.GetFullPath() + "  " + e.TotalLength);
    return 0;
}

if (args.Contains("--probe"))
{
    foreach (var e in entries.Where(e => e.FileName == "items_game" || e.FileName!.StartsWith("csgo_english") || e.FileName == "items_game_cdn")) Console.WriteLine("file: " + e.GetFullPath());
    var kits = entries.Where(e => e.GetFullPath().Contains("paintkit", StringComparison.OrdinalIgnoreCase)).ToList();
    Console.WriteLine("paintkit entries: " + kits.Count);
    foreach (var g in kits.GroupBy(e => e.TypeName).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Key}: {g.Count()}");
    foreach (var e in kits.Where(e => e.TypeName == "vtex_c").Take(25)) Console.WriteLine("  " + e.GetFullPath());
    foreach (var e in entries.Where(e => e.GetFullPath().Contains("ak47", StringComparison.OrdinalIgnoreCase) && e.TypeName is "vmat_c" or "vtex_c").Take(40)) Console.WriteLine("  ak: " + e.GetFullPath());
    return 0;
}

void Export(PackageEntry entry, string file, string label)
{
    try
    {
        using var resource = loader.LoadFile(entry.GetFullPath());
        if (resource is null) { Console.WriteLine($"{label,-22} could not be read"); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        new GltfModelExporter(loader) { ExportMaterials = false, ProgressReporter = new Progress<string>(_ => { }) }.Export(resource, file);
        Console.WriteLine($"{label,-22} {new FileInfo(file).Length / 1024,5} KB");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{label,-22} failed: {ex.Message}");
    }
}

if (args.Contains("--weapons"))
{
    // a gun is its body and, apart from it, its magazine: weapons/models/<gun>/weapon_*.vmdl_c and weapon_*_mag.vmdl_c
    var skip = new[] { "knife", "grenade", "shared", "c4", "defuser", "healthshot", "eholster" };
    foreach (var entry in entries.Where(e => e.TypeName == "vmdl_c" && e.DirectoryName!.StartsWith("weapons/models/") && e.DirectoryName.Count(c => c == '/') == 2 && e.FileName!.StartsWith("weapon_"))
                                 .Where(e => !skip.Contains(e.DirectoryName!.Split('/')[2]))
                                 .OrderBy(e => e.DirectoryName).ThenBy(e => e.FileName))
    {
        var gun = entry.DirectoryName!.Split('/')[2];
        var part = entry.FileName!.EndsWith("_mag") ? "mag" : "body";
        Export(entry, Path.Combine(output, "weapons", gun + (part == "mag" ? "_mag" : "") + ".glb"), $"{gun} {part}");
    }

    // the gloves are the arms with the glove on them
    foreach (var entry in entries.Where(e => e.TypeName == "vmdl_c" && e.DirectoryName!.StartsWith("agents/models/shared/arms/glove_") && e.DirectoryName.Count(c => c == '/') == 4).OrderBy(e => e.DirectoryName))
        Export(entry, Path.Combine(output, "gloves", entry.DirectoryName!.Split('/')[^1].Replace("glove_", "") + ".glb"), "glove " + entry.DirectoryName.Split('/')[^1]);
    return 0;
}

foreach (var entry in entries.Where(e => e.TypeName == "vmdl_c" && e.DirectoryName!.StartsWith("weapons/models/knife/") && e.DirectoryName.Count(c => c == '/') == 3).OrderBy(e => e.DirectoryName))
{
    var knife = entry.DirectoryName!.Split('/')[^1].Replace("knife_", "");
    Export(entry, Path.Combine(output, knife + ".glb"), knife);
}
return 0;
