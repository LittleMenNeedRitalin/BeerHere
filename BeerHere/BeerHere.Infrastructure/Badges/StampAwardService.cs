using BeerHere.Application.Stamps;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Badges;

/// <summary>Every minute, reminds people to check in at pings that have started, and every few minutes tells people about new ranks (see <see cref="StampService"/>).</summary>
internal sealed class StampAwardService(IServiceScopeFactory scopes, TimeProvider clock, ILogger<StampAwardService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private const int RankEveryNthTick = 5;
    private int ticks;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<StampService>()
                    .SendCheckInPromptsAsync(clock.GetUtcNow(), stoppingToken);
                await scope.ServiceProvider.GetRequiredService<StampService>().SendStreakRemindersAsync(clock.GetUtcNow(), stoppingToken);
                if (ticks++ % RankEveryNthTick == 0)
                    await scope.ServiceProvider.GetRequiredService<StampService>().AnnounceRankChangesAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not hand out bar stamps");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
