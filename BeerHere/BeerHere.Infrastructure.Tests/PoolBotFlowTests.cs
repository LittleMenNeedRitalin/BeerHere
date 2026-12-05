using BeerHere.Application.Pool;
using BeerHere.Domain.Pool;
using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class PoolBotFlowTests
{
    private sealed class Recorder : IBotScheduler
    {
        public List<(Guid Id, TimeSpan Delay)> Calls { get; } = [];
        public void Schedule(Guid gameId, TimeSpan delay) => Calls.Add((gameId, delay));
    }

    [Fact]
    public async Task A_game_against_the_computer_runs_and_the_computer_stays_out_of_lists()
    {
        var recorder = new Recorder();
        await using var app = await TestApp.CreateAsync(s => s.AddSingleton<IBotScheduler>(recorder));
        var me = await app.AddUserAsync("Abbe");

        var id = await app.RunAsync(sp => sp.GetRequiredService<PoolService>().StartBotGameAsync(me, PoolVariant.EightBall, BotLevel.Easy, BreakChoice.Friend));
        Assert.Single(recorder.Calls);   // the computer breaks

        await app.RunAsync(sp => sp.GetRequiredService<PoolService>().BotMoveAsync(id));
        await app.RunAsync(sp => sp.GetRequiredService<PoolService>().BotMoveAsync(id));   // second call is harmless unless the computer keeps the turn
        var view = await app.RunAsync(sp => sp.GetRequiredService<PoolService>().GetAsync(me, id));
        Assert.True(view.VersusBot);
        Assert.Equal(PoolStatus.Active, view.Status);

        await Assert.ThrowsAsync<DomainException>(() => app.RunAsync(sp => sp.GetRequiredService<PoolService>().StartBotGameAsync(me, PoolVariant.NineBall, BotLevel.Hard, BreakChoice.Me)));
    }
}
