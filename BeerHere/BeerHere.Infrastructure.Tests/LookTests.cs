using BeerHere.Application.Fun;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class LookTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _abbe, _lizbeth, _other;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _abbe = await _app.AddUserAsync("Abbe");
        _lizbeth = await _app.AddUserAsync("Lizbeth");
        _other = await _app.AddUserAsync("Stina");
        await _app.RunAsync(async sp =>
        {
            (await sp.GetRequiredService<IUserRepository>().GetAsync(_abbe))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Run<T>(Func<LookService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<LookService>()));

    [Fact]
    public async Task A_name_gives_nothing_only_the_owners_choice_gives_the_dachshund_look()
    {
        // a person called Lizbeth has no look until the owner gives it, by id
        Assert.False(await Run(s => s.HasDachshundAsync(_lizbeth)));
        await _app.RunAsync(sp => sp.GetRequiredService<LookService>().SetDachshundAsync(_abbe, _lizbeth, true));
        Assert.True(await Run(s => s.HasDachshundAsync(_lizbeth)));
        Assert.False(await Run(s => s.HasDachshundAsync(_other)));
        Assert.Single(await Run(s => s.ListDachshundAsync(_abbe)));

        await _app.RunAsync(sp => sp.GetRequiredService<LookService>().SetDachshundAsync(_abbe, _lizbeth, false));
        Assert.False(await Run(s => s.HasDachshundAsync(_lizbeth)));
    }

    [Fact]
    public async Task Only_the_owner_can_hand_out_looks()
    {
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<LookService>().SetDachshundAsync(_lizbeth, _lizbeth, true)));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<LookService>().ListDachshundAsync(_other)));
        Assert.False(await Run(s => s.HasDachshundAsync(_lizbeth)));
    }

    [Fact]
    public async Task The_owner_can_find_people_by_name_and_see_who_has_it()
    {
        var found = await Run(s => s.SearchAsync(_abbe, "Lizb"));
        Assert.Contains(found, m => m.Id == _lizbeth && !m.HasDachshund);
    }
}
