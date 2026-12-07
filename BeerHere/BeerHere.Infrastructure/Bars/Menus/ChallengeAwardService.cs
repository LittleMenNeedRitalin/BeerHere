using BeerHere.Application.Stout;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Bars.Menus;

/// <summary>Hands out last week's Guinness challenge prize once the week is over, also when nobody has the app open.</summary>
internal sealed class ChallengeAwardService(IServiceScopeFactory scopes, ILogger<ChallengeAwardService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var stout = scope.ServiceProvider.GetRequiredService<StoutService>();
                await stout.EnsureChallengeAsync(DateTimeOffset.UtcNow, stoppingToken);   // the new week's bar is ready from the start
                await stout.AwardAsync(stoppingToken);
                await stout.RemindAsync(stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "The weekly Guinness challenge could not be settled"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
