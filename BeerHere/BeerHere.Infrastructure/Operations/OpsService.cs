using System.Diagnostics;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Operations;

public sealed record OpsSnapshot(
    DateTimeOffset Now, TimeSpan Uptime, string Version, long MemoryBytes,
    int Users, int Friendships, int Pings, int PingsLast24h, int Reports, int PushDevices, int Stamps,
    long DatabaseBytes, long BackupBytes, long? DiskFreeBytes, long? DiskTotalBytes, string DataFolder,
    IReadOnlyList<BackupFile> Backups, BackupAttempt? LastBackup, bool BackupEnabled, string? ExtraBackupFolder,
    IReadOnlyList<LogEntry> Problems);

/// <summary>The owner's overview: how the app is doing, without logging in to the server. Everything here requires the super admin.</summary>
public sealed class OpsService(AppDbContext db, DatabaseBackup backup, TimeProvider time, Microsoft.Extensions.Options.IOptions<BackupOptions> options, RecentLogs? logs = null)
{
    public async Task<OpsSnapshot> GetAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var now = time.GetUtcNow();
        var since = now.AddHours(-24);

        var dbPath = backup.DatabasePath;
        var dataFolder = dbPath is null ? AppContext.BaseDirectory : Path.GetDirectoryName(dbPath)!;
        long dbBytes = 0;
        if (dbPath is not null) foreach (var f in new[] { dbPath, dbPath + "-wal" }) if (File.Exists(f)) dbBytes += new FileInfo(f).Length;
        var backups = backup.List();

        long? free = null, total = null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dataFolder))!);
            free = drive.AvailableFreeSpace; total = drive.TotalSize;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }

        var started = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        return new OpsSnapshot(
            now, now - new DateTimeOffset(started, TimeSpan.Zero), typeof(OpsService).Assembly.GetName().Version?.ToString(3) ?? "?",
            Process.GetCurrentProcess().WorkingSet64,
            await db.DomainUsers.CountAsync(u => u.Id != User.BotId, ct),
            await db.Friendships.CountAsync(ct),
            await db.Pings.CountAsync(ct),
            await db.Pings.CountAsync(p => p.CreatedAt > since, ct),
            await db.Reports.CountAsync(ct),
            await db.PushSubscriptions.CountAsync(ct),
            await db.BarStamps.CountAsync(ct),
            dbBytes, backups.Sum(b => b.Bytes), free, total, dataFolder,
            backups.Take(10).ToList(), backup.Last, options.Value.Enabled, backup.ExtraDirectory,
            logs?.Latest() ?? []);
    }

    public async Task<BackupFile> BackupNowAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        return await backup.RunAsync(ct);
    }

    /// <summary>A copy to download, so it can be kept somewhere that is not the server. Null if there is no such copy.</summary>
    public async Task<(Stream Stream, string Name)?> OpenBackupAsync(UserId admin, string? name, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var path = backup.PathOf(name);
        return path is null ? null : (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), name!);
    }

    private async Task RequireOwnerAsync(UserId admin, CancellationToken ct)
    {
        if (!await db.DomainUsers.AnyAsync(u => u.Id == admin && u.IsSuperAdmin, ct)) throw new DomainException("Det här är bara för appens ägare.");
    }
}
