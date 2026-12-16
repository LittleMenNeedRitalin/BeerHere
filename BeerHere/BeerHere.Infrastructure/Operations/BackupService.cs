using BeerHere.Domain.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Operations;

/// <summary>
/// Makes the nightly database copy. Checks every ten minutes: during the chosen hour (Swedish time) it makes a copy unless one is newer than 20 hours,
/// and a few minutes after start-up it makes one if the last is older than a day (a new server gets its first copy quickly).
/// </summary>
internal sealed class BackupService(DatabaseBackup backup, IOptions<BackupOptions> options, TimeProvider time, ILogger<BackupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3), time, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10), time);
            var first = true;
            do
            {
                var now = time.GetUtcNow();
                var newest = backup.List().FirstOrDefault()?.At;
                var due = first ? newest is null || now - newest > TimeSpan.FromHours(24)
                                : SwedenTime.Hour(now) == options.Value.Hour && (newest is null || now - newest > TimeSpan.FromHours(20));
                first = false;
                if (due)
                {
                    try { await backup.RunAsync(stoppingToken); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning("Backup failed, will try again in ten minutes: {Message}", ex.Message); }
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }
}
