using BeerHere.Application.Pool;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Pool;

/// <summary>Plays the computer's pool shot after a wait, in a scope of its own (it runs when nobody is making a request).</summary>
internal sealed class BotScheduler(IServiceScopeFactory scopes, ILogger<BotScheduler> logger) : IBotScheduler
{
    public void Schedule(Guid gameId, TimeSpan delay) =>
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay);
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PoolService>().BotMoveAsync(gameId);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "The computer could not take its shot in game {Game}", gameId);   // the sweep tries again
            }
        });
}
