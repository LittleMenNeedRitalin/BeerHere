using System.Text.Json;

namespace BeerHere.Quiz;

/// <summary>The establishments the quiz can be run at: two built-in looks (BeerHere and Riggan) and the ones made on /quiz/venue, kept in <c>Quiz:VenueFile</c>.</summary>
public sealed class VenueLibrary
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, Venue> custom = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? file;
    private readonly Microsoft.Extensions.Logging.ILogger<VenueLibrary>? logger;

    public VenueLibrary(Microsoft.Extensions.Configuration.IConfiguration? configuration = null, Microsoft.Extensions.Logging.ILogger<VenueLibrary>? logger = null)
    {
        this.logger = logger;
        file = configuration?["Quiz:VenueFile"] is { Length: > 0 } path ? path : configuration is null ? null : Path.Combine(AppContext.BaseDirectory, "App_Data", "venues.json");
        Load();
    }

    public IReadOnlyList<Venue> All()
    {
        lock (gate) return [Venue.Default, Venue.Riggan.Clean() with { BuiltIn = true }, .. custom.Values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public Venue Get(string? id)
    {
        if (id == Venue.RigganId) return Venue.Riggan;
        if (!string.IsNullOrEmpty(id)) lock (gate) { if (custom.TryGetValue(id, out var v)) return v; }
        return Venue.Default;
    }

    public Venue Save(Venue venue)
    {
        if (venue.Id is Venue.DefaultId or Venue.RigganId) throw new InvalidOperationException("Förvalen kan inte ändras. Kopiera dem först.");
        var clean = venue.Clean() with { BuiltIn = false };
        if (clean.Name.Length == 0) clean = clean with { Name = "Nytt ställe" };
        lock (gate) custom[clean.Id] = clean;
        Persist();
        return clean;
    }

    public void Delete(string id) { lock (gate) custom.Remove(id); Persist(); }

    private void Persist()
    {
        if (file is null) return;
        try
        {
            List<Venue> list;
            lock (gate) list = custom.Values.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(list));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not save the venues"); }
    }

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try
        {
            var list = JsonSerializer.Deserialize<List<Venue>>(File.ReadAllText(file)) ?? [];
            lock (gate) foreach (var v in list) if (v.Id is not (Venue.DefaultId or Venue.RigganId) && v.Id.Length > 0) custom[v.Id] = v.Clean();
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not read the saved venues"); }
    }
}
