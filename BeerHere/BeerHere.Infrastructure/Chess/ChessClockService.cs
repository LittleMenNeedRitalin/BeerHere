using BeerHere.Application.Chess;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Chess;

/// <summary>Every 15 seconds: ends chess games and passes pool turns where a clock has run out and clears old invitations, also when nobody is watching.</summary>
internal sealed class ChessClockService(IServiceScopeFactory scopes, ILogger<ChessClockService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ChessService>().SweepAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<BeerHere.Application.Pool.PoolService>().SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not check the chess clocks");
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
