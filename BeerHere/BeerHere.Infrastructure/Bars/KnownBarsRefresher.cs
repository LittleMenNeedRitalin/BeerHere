using BeerHere.Application.Bars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Bars;

/// <summary>A little after start, and then every day, reads the websites of the known bars (Riggan) that have no stored profile or an old one.</summary>
internal sealed class KnownBarsRefresher(IServiceScopeFactory scopes, ILogger<KnownBarsRefresher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var bar in KnownBars.All)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<BarProfileService>();
                    if (await service.NeedsRefreshAsync(bar, stoppingToken)) { await service.RefreshAsync(bar, stoppingToken); logger.LogInformation("Read the website of {Bar}", bar.Name); }
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { logger.LogWarning(ex, "Could not read the website of {Bar}", bar.Name); }
            }
            try { await Task.Delay(TimeSpan.FromHours(24), stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
