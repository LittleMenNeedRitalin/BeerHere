using System.IO.Compression;
using System.Text.RegularExpressions;
using BeerHere.Domain.SharedKernel;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Operations;

public sealed record BackupFile(string Name, long Bytes, DateTimeOffset At);

/// <summary>How the last attempt went. Kept in memory for the overview; the files themselves are the real record.</summary>
public sealed record BackupAttempt(DateTimeOffset At, bool Succeeded, string? Error, BackupFile? File);

/// <summary>
/// Makes a consistent copy of the SQLite database (SQLite's own online backup, safe while the app is running), checks that the copy is intact,
/// compresses it, optionally puts a second copy somewhere else and removes the oldest ones.
/// </summary>
public sealed partial class DatabaseBackup
{
    [GeneratedRegex(@"^beerhere-\d{8}-\d{6}\.db\.gz$")]
    private static partial Regex NamePattern();

    private readonly string connectionString;
    private readonly string? source;
    private readonly BackupOptions options;
    private readonly TimeProvider time;
    private readonly ILogger<DatabaseBackup> logger;
    private readonly SemaphoreSlim gate = new(1, 1);

    public DatabaseBackup(IConfiguration configuration, IOptions<BackupOptions> options, TimeProvider time, ILogger<DatabaseBackup> logger)
    {
        this.options = options.Value;
        this.time = time;
        this.logger = logger;
        connectionString = configuration.GetConnectionString("Default") ?? "Data Source=beerhere.db";
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        source = string.IsNullOrWhiteSpace(dataSource) || dataSource.StartsWith(':') || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? null : Path.GetFullPath(dataSource);
        Directory = this.options.Directory is { Length: > 0 } d ? Path.GetFullPath(d)
            : Path.Combine(source is null ? AppContext.BaseDirectory : Path.GetDirectoryName(source)!, "backups");
    }

    public string Directory { get; }
    public string? DatabasePath => source;
    public string? ExtraDirectory => options.CopyTo is { Length: > 0 } c ? Path.GetFullPath(c) : null;
    public BackupAttempt? Last { get; private set; }

    public static bool ValidName(string? name) => name is { Length: <= 40 } && NamePattern().IsMatch(name);

    /// <summary>The full path of a copy we made, or null for any other name (so nothing outside the backup folder can be asked for).</summary>
    public string? PathOf(string? name)
    {
        if (!ValidName(name)) return null;
        var path = Path.Combine(Directory, name!);
        return File.Exists(path) ? path : null;
    }

    /// <summary>The copies in the backup folder, newest first.</summary>
    public IReadOnlyList<BackupFile> List() => List(Directory);

    private static List<BackupFile> List(string dir) =>
        !System.IO.Directory.Exists(dir) ? [] :
        new DirectoryInfo(dir).EnumerateFiles("beerhere-*.db.gz").Where(f => ValidName(f.Name))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f => new BackupFile(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero))).ToList();

    public async Task<BackupFile> RunAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var file = await MakeAsync(ct);
            Last = new BackupAttempt(time.GetUtcNow(), true, null, file);
            logger.LogInformation("Database backup made: {Name} ({Bytes} bytes)", file.Name, file.Bytes);
            return file;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Last = new BackupAttempt(time.GetUtcNow(), false, ex.Message, null);
            logger.LogError(ex, "The database backup failed");
            throw;
        }
        finally { gate.Release(); }
    }

    private async Task<BackupFile> MakeAsync(CancellationToken ct)
    {
        if (source is null) throw new DomainException("Databasen är inte en fil, så den går inte att kopiera.");
        System.IO.Directory.CreateDirectory(Directory);
        var now = time.GetUtcNow();
        var name = $"beerhere-{now:yyyyMMdd-HHmmss}.db.gz";
        var temp = Path.Combine(Directory, $"tmp-{Guid.NewGuid():N}.db");
        var target = Path.Combine(Directory, name);
        try
        {
            using (var from = new SqliteConnection(new SqliteConnectionStringBuilder(connectionString) { Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            using (var to = new SqliteConnection($"Data Source={temp};Pooling=False"))
            {
                await from.OpenAsync(ct);
                await to.OpenAsync(ct);
                from.BackupDatabase(to);
                using var check = to.CreateCommand();
                check.CommandText = "PRAGMA integrity_check";
                var result = Convert.ToString(await check.ExecuteScalarAsync(ct));
                if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase)) throw new DomainException("Kopian klarade inte kontrollen: " + result);
            }
            SqliteConnection.ClearAllPools();

            await using (var input = File.OpenRead(temp))
            await using (var output = File.Create(target + ".part"))
            await using (var gz = new GZipStream(output, CompressionLevel.Optimal))
                await input.CopyToAsync(gz, ct);
            File.Move(target + ".part", target, overwrite: true);
        }
        finally
        {
            TryDelete(temp);
            TryDelete(target + ".part");
        }

        if (ExtraDirectory is { } extra)
        {
            try
            {
                System.IO.Directory.CreateDirectory(extra);
                File.Copy(target, Path.Combine(extra, name), overwrite: true);
                Prune(extra);
            }
            catch (Exception ex) { logger.LogError(ex, "The second copy of the backup could not be written to {Folder}", extra); }
        }
        Prune(Directory);
        return new BackupFile(name, new FileInfo(target).Length, now);
    }

    private void Prune(string dir)
    {
        foreach (var old in List(dir).Skip(Math.Max(1, options.Keep))) TryDelete(Path.Combine(dir, old.Name));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
