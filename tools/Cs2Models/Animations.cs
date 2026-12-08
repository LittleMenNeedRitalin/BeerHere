using System.Numerics;
using System.Text.Json;
using SteamDatabase.ValvePak;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

/// <summary>
/// Reads the inspect, draw and idle animations of every knife out of the game, as the viewmodel plays them: where the knife is in front of the camera
/// at each moment, and how the knife's own parts (handles, blade) move. Written as one JSON file per knife.
/// </summary>
internal static class Animations
{
    private static readonly string[] Wanted = ["lookat", "draw", "idle"];

    public static void Export(GameFileLoader loader, Package package, string output)
    {
        Directory.CreateDirectory(output);
        var viewmodelSkeleton = ReadSkeleton(loader, "animation/skeletons/characters/viewmodel.vnmskel_c");
        var wpn = Array.IndexOf(viewmodelSkeleton.Names, "wpn");
        if (wpn < 0) throw new InvalidOperationException("The viewmodel skeleton has no wpn bone.");

        var clipEntries = package.Entries.SelectMany(e => e.Value ?? []).Where(e => e.TypeName == "vnmclip_c").ToList();

        // the knives: animation/anims/viewmodel/knife/knife_<name>/<clip>_<name>
        foreach (var folder in clipEntries.Where(e => e.DirectoryName!.StartsWith("animation/anims/viewmodel/knife/knife_")).GroupBy(e => e.DirectoryName!).OrderBy(g => g.Key))
        {
            var knife = folder.Key.Split('/')[^1].Replace("knife_", "");
            ExportFolder(loader, folder, knife, "_" + knife, viewmodelSkeleton, wpn, output);
        }

        // the guns: .../rifle/rifle_<gun>/<clip>_<gun> (and _default_rifle, _default_pistol for the guns that share them). The gun is named by its own skeleton.
        foreach (var folder in clipEntries.Where(e => e.DirectoryName!.StartsWith("animation/anims/viewmodel/rifle/") || e.DirectoryName.StartsWith("animation/anims/viewmodel/pistol/")).GroupBy(e => e.DirectoryName!).OrderBy(g => g.Key))
        {
            var tail = folder.Key.Split('/')[^1].TrimStart('_');
            var suffix = "_" + tail[(tail.IndexOf('_') + 1)..];
            var first = folder.FirstOrDefault(e => e.FileName!.StartsWith("lookat"));
            if (first is null) continue;
            using var probe = loader.LoadFile(first.GetFullPath());
            if (probe?.DataBlock is not AnimationClip c || c.SecondaryAnimations.Length == 0) continue;
            var gun = c.SecondaryAnimations[0].SkeletonName.Split('/')[^1].Replace(".vnmskel", "");
            ExportFolder(loader, folder, gun, suffix, viewmodelSkeleton, wpn, output);
        }
    }

    private static void ExportFolder(GameFileLoader loader, IEnumerable<PackageEntry> folder, string name, string suffix, Skeleton viewmodelSkeleton, int wpn, string output)
    {
        var clips = new List<object>();
        foreach (var entry in folder.Where(e => Wanted.Any(w => e.FileName!.StartsWith(w))).OrderBy(e => e.FileName))
        {
            try
            {
                using var resource = loader.LoadFile(entry.GetFullPath());
                if (resource?.DataBlock is not AnimationClip clip || clip.NumFrames < 2) continue;
                clips.Add(Read(loader, clip, entry.FileName!.Replace(suffix, ""), viewmodelSkeleton, wpn));
            }
            catch (Exception ex) { Console.WriteLine($"  {name}/{entry.FileName}: {ex.Message}"); }
        }
        File.WriteAllText(Path.Combine(output, name + ".json"), JsonSerializer.Serialize(new { knife = name, clips }));
        Console.WriteLine($"{name,-14} {clips.Count} animations");
    }

    private sealed record Skeleton(string[] Names, int[] Parents, float[][] Rest);

    private static Skeleton ReadSkeleton(GameFileLoader loader, string file)
    {
        using var resource = loader.LoadFile(file) ?? throw new FileNotFoundException(file);
        var root = ((BinaryKV3)resource.DataBlock!).Data.Root;
        var names = root["m_boneIDs"].Children.Select(c => c.Value.ToString()!).ToArray();
        var parents = root["m_parentIndices"].Children.Select(c => c.Value.ToInt32(null)).ToArray();
        // the resting pose of each bone: position (3), rotation (4) and size
        var rest = root["m_parentSpaceReferencePose"].Children.Select(c => c.Value.Children.Select(v => v.Value.ToSingle(null)).ToArray()).ToArray();
        return new Skeleton(names, parents, rest);
    }

    private static Matrix4x4 Local(FrameBone b) =>
        Matrix4x4.CreateScale(b.Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(b.Angle)) * Matrix4x4.CreateTranslation(b.Position);

    private static float[] Pose(Matrix4x4 world)
    {
        Matrix4x4.Decompose(world, out _, out var rotation, out var position);
        rotation = Quaternion.Normalize(rotation);
        return [position.X, position.Y, position.Z, rotation.X, rotation.Y, rotation.Z, rotation.W];
    }

    private static object Read(GameFileLoader loader, AnimationClip clip, string name, Skeleton viewmodel, int wpn)
    {
        // where the knife is in front of the camera: the wpn bone, followed up through its parents
        var knife = new List<float[]>();
        var bones = new FrameBone[viewmodel.Names.Length];
        for (var f = 0; f < clip.NumFrames; f++)
        {
            clip.ReadFrame(f, bones);
            var world = Matrix4x4.Identity;
            for (var b = wpn; b >= 0; b = viewmodel.Parents[b]) world *= Local(bones[b]);
            knife.Add(Pose(world));
        }

        // how the knife's own parts move (the handles of a butterfly knife, say)
        object? parts = null;
        if (clip.SecondaryAnimations.Length > 0)
        {
            var secondary = clip.SecondaryAnimations[0];
            var skeleton = ReadSkeleton(loader, secondary.SkeletonName + "_c");
            var partBones = new FrameBone[skeleton.Names.Length];
            var frames = new List<float[][]>();
            for (var f = 0; f < secondary.NumFrames; f++)
            {
                secondary.ReadFrame(f, partBones);
                frames.Add(partBones.Select(b => Pose(Local(b))).ToArray());
            }
            parts = new { names = skeleton.Names, parents = skeleton.Parents, rest = skeleton.Rest, frames };
        }

        return new { name, frames = clip.NumFrames, duration = clip.Duration, fps = clip.NumFrames / clip.Duration, knife, parts };
    }
}
