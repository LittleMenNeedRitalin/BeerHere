// Reads the knife models straight out of an installed Counter-Strike 2 and writes them as .glb files.
//
//   dotnet run --project tools/Cs2Models -- "<Counter-Strike folder>" <output folder>
//
// Only the shape is exported (no textures): the inspect view lays the skin picture over it. The shapes are then turned and
// scaled by tools/export-knives.js, which runs this program.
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

var models = package.Entries.SelectMany(e => e.Value)
    .Where(e => e.TypeName == "vmdl_c" && e.DirectoryName!.StartsWith("weapons/models/knife/") && e.DirectoryName.Count(c => c == '/') == 3)
    .OrderBy(e => e.DirectoryName)
    .ToList();

if (args.Contains("--animations"))
{
    Animations.Export(loader, package, Path.Combine(output, "animations"));
    return 0;
}

foreach (var entry in models)
{
    var knife = entry.DirectoryName!.Split('/')[^1].Replace("knife_", "");
    try
    {
        using var resource = loader.LoadFile(entry.GetFullPath());
        if (resource is null) { Console.WriteLine($"{knife,-14} could not be read"); continue; }

        var exporter = new GltfModelExporter(loader) { ExportMaterials = false, ProgressReporter = new Progress<string>(_ => { }) };
        var file = Path.Combine(output, knife + ".glb");
        exporter.Export(resource, file);
        Console.WriteLine($"{knife,-14} {new FileInfo(file).Length / 1024,5} KB");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{knife,-14} failed: {ex.Message}");
    }
}
return 0;
