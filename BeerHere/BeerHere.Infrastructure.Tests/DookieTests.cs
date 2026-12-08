using BeerHere.Application.Fun;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class DookieTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _abbe, _hampus, _other;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _abbe = await _app.AddUserAsync("Abbe");
        _hampus = await _app.AddUserAsync("Hampusstonemountain");
        _other = await _app.AddUserAsync("Stina");
        await _app.RunAsync(async sp =>
        {
            (await sp.GetRequiredService<IUserRepository>().GetAsync(_abbe))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Run<T>(Func<DookieService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<DookieService>()));

    [Fact]
    public async Task Only_the_two_are_part_of_it()
    {
        Assert.True(await Run(s => s.IsInvolvedAsync(_abbe)));
        Assert.True(await Run(s => s.IsInvolvedAsync(_hampus)));
        Assert.False(await Run(s => s.IsInvolvedAsync(_other)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(_other)));
        Assert.Empty(await _app.InboxAsync(_abbe));
        Assert.Empty(await _app.InboxAsync(_hampus));
    }

    [Fact]
    public async Task It_goes_both_ways_and_to_nobody_else()
    {
        Assert.Equal("Hampusstonemountain", await Run(s => s.SendAsync(_abbe)));
        Assert.Contains("Abbe tog just en dookie", Assert.Single(await _app.InboxAsync(_hampus)).Title);

        Assert.Equal("Abbe", await Run(s => s.SendAsync(_hampus)));
        Assert.Contains("Hampusstonemountain tog just en dookie", Assert.Single(await _app.InboxAsync(_abbe)).Title);
        Assert.Empty(await _app.InboxAsync(_other));
    }
}
