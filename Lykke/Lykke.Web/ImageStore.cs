using System.Security.Cryptography;

namespace Lykke.Web;

/// <summary>
/// Pictures the staff upload for events. Only real jpeg, png, gif and webp files are accepted (the file's first bytes are checked, not its name),
/// they are stored under a random name, and served from /uploads. Svg is not allowed since it can carry scripts.
/// </summary>
public sealed class ImageStore
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxPerEvent = 4;
    private readonly string dir;

    public ImageStore(IConfiguration? configuration = null)
    {
        var configured = configuration?["Lykke:ImagesPath"];
        var content = configuration?["Lykke:ContentFile"];
        dir = configured is { Length: > 0 } ? configured
            : content is { Length: > 0 } ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(content))!, "images")
            : Path.Combine(AppContext.BaseDirectory, "App_Data", "images");
    }

    /// <summary>The file extension for what the bytes really are, or null when it is not a picture we accept.</summary>
    public static string? Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return "jpg";
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "png";
        if (head.Length >= 6 && (head[..6].SequenceEqual("GIF87a"u8) || head[..6].SequenceEqual("GIF89a"u8))) return "gif";
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    /// <summary>A name we made ourselves: 16 hex characters and a known extension. Anything else is never read from disk.</summary>
    public static bool ValidName(string? name) =>
        name is { Length: > 5 and <= 24 } && System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-f0-9]{16}\\.(jpg|png|gif|webp)$");

    public static string ContentType(string name) => Path.GetExtension(name) switch { ".jpg" => "image/jpeg", ".png" => "image/png", ".gif" => "image/gif", _ => "image/webp" };

    public string? PathFor(string? name) => ValidName(name) ? Path.Combine(dir, name!) : null;

    /// <summary>Saves one upload. Returns the stored name, or an error text in Swedish.</summary>
    public async Task<(string? Name, string? Error)> SaveAsync(IFormFile file)
    {
        if (file.Length == 0) return (null, null);
        if (file.Length > MaxBytes) return (null, $"{Safe(file.FileName)} är för stor (högst 5 MB).");
        await using var input = file.OpenReadStream();
        var head = new byte[12];
        var read = await input.ReadAsync(head);
        var ext = Detect(head.AsSpan(0, read));
        if (ext is null) return (null, $"{Safe(file.FileName)} är ingen bild vi kan visa (jpg, png, gif eller webp).");
        Directory.CreateDirectory(dir);
        var name = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant() + "." + ext;
        input.Position = 0;
        await using var output = File.Create(Path.Combine(dir, name));
        await input.CopyToAsync(output);
        return (name, null);
    }

    /// <summary>Deletes pictures nobody uses any more. Files from the last day are kept, since a preview may still point at them.</summary>
    public int Cleanup(IEnumerable<string> inUse, TimeSpan? olderThan = null)
    {
        if (!Directory.Exists(dir)) return 0;
        var keep = inUse.ToHashSet(StringComparer.Ordinal);
        var limit = DateTime.UtcNow - (olderThan ?? TimeSpan.FromDays(1));
        var removed = 0;
        foreach (var path in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(path);
            if (!ValidName(name) || keep.Contains(name) || File.GetLastWriteTimeUtc(path) > limit) continue;
            try { File.Delete(path); removed++; } catch (IOException) { }
        }
        return removed;
    }

    private static string Safe(string name) => "\"" + new string(Path.GetFileName(name).Where(c => !char.IsControl(c)).Take(40).ToArray()) + "\"";
}
