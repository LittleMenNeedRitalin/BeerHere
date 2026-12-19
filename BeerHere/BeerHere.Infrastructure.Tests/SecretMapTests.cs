using BeerHere.Application.Fun;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class SecretMapTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _abbe, _hampus, _bantman, _other;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _abbe = await _app.AddUserAsync("Abbe");
        _hampus = await _app.AddUserAsync("Hampusstonemountain");
        _bantman = await _app.AddUserAsync("Bantman");
        _other = await _app.AddUserAsync("Stina");
        await _app.RunAsync(async sp =>
        {
            var users = sp.GetRequiredService<IUserRepository>();
            (await users.GetAsync(_abbe))!.MakeSuperAdmin();
            (await users.GetAsync(_hampus))!.SetInnerCircle(true);
            (await users.GetAsync(_bantman))!.SetInnerCircle(true);
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Map<T>(Func<SecretMapService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<SecretMapService>()));
    private Task Map(Func<SecretMapService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<SecretMapService>()));

    [Fact]
    public async Task Only_the_owner_and_the_chosen_ones_can_get_in()
    {
        Assert.True(await Map(s => s.CanAccessAsync(_abbe)));
        Assert.True(await Map(s => s.CanAccessAsync(_hampus)));
        Assert.True(await Map(s => s.CanAccessAsync(_bantman)));
        Assert.False(await Map(s => s.CanAccessAsync(_other)));

        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.ListAsync(_other)));
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_other, 59.3, 18.0, "Plats", null, false)));
    }

    [Fact]
    public async Task A_marker_is_seen_by_all_three_and_by_nobody_else()
    {
        var pin = await Map(s => s.AddAsync(_bantman, 59.31, 18.07, "Bänken", "Bakom häcken", calm: true));

        foreach (var who in new[] { _abbe, _hampus, _bantman })
        {
            var seen = Assert.Single(await Map(s => s.ListAsync(who)));
            Assert.Equal((pin.Id, "Bänken", "Bantman", true), (seen.Id, seen.Title, seen.By, seen.Calm));
        }
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.ListAsync(_other)));
    }

    [Fact]
    public async Task A_marker_is_removed_by_the_one_who_put_it_there_and_by_the_owner_only()
    {
        var pin = await Map(s => s.AddAsync(_bantman, 59.31, 18.07, "Plats", null, false));

        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.RemoveAsync(_hampus, pin.Id)));   // not theirs
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.RemoveAsync(_other, pin.Id)));
        Assert.Single(await Map(s => s.ListAsync(_bantman)));
        Assert.True(Assert.Single(await Map(s => s.ListAsync(_abbe))).CanRemove);                      // the owner may
        Assert.False(Assert.Single(await Map(s => s.ListAsync(_hampus))).CanRemove);

        await Map(s => s.RemoveAsync(_abbe, pin.Id));
        Assert.Empty(await Map(s => s.ListAsync(_bantman)));
    }

    [Fact]
    public async Task A_marker_needs_a_title_a_real_place_and_short_texts()
    {
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_abbe, 59.3, 18.0, "  ", null, false)));
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_abbe, 95, 18.0, "Plats", null, false)));
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_abbe, 59.3, double.NaN, "Plats", null, false)));
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_abbe, 59.3, 18.0, new string('a', 61), null, false)));
        await Assert.ThrowsAsync<DomainException>(() => Map(s => s.AddAsync(_abbe, 59.3, 18.0, "Plats", new string('a', 301), false)));
        Assert.Empty(await Map(s => s.ListAsync(_abbe)));
    }
}
