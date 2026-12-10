using BeerHere.Application.Shorts;
using Microsoft.Extensions.Configuration;

namespace BeerHere.Infrastructure.Shorts;

/// <summary>Keeps the films as files in a folder (Shorts:Directory; in the container it is on the data volume, so they survive a new version).</summary>
internal sealed class LocalShortStorage(IConfiguration configuration) : IShortStorage
{
    private string Directory => configuration["Shorts:Directory"] is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "App_Data", "shorts");

    // the name is made from an id and one of two known endings, never from anything the user typed
    private string Full(Guid id, string extension) => Path.Combine(Directory, id.ToString("N") + (extension == "webm" ? ".webm" : ".mp4"));

    public async Task SaveAsync(Guid id, string extension, Stream content, CancellationToken ct = default)
    {
        System.IO.Directory.CreateDirectory(Directory);
        await using var file = File.Create(Full(id, extension));
        await content.CopyToAsync(file, ct);
    }

    public string? PathOf(Guid id, string extension) => File.Exists(Full(id, extension)) ? Full(id, extension) : null;

    public void Delete(Guid id, string extension)
    {
        try { File.Delete(Full(id, extension)); } catch (IOException) { /* it stays as a stray file; the film is gone from the app either way */ }
    }
}
