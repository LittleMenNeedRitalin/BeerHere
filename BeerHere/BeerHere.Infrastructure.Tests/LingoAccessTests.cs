using BeerHere.Application.Lingo;
using BeerHere.Domain.Lingo;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class LingoAccessTests : IAsyncLifetime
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

    private Task<T> Access<T>(Func<LingoAccessService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<LingoAccessService>()));
    private Task Set(UserId admin, UserId target, bool on) => _app.RunAsync(sp => sp.GetRequiredService<LingoAccessService>().SetAsync(admin, target, on));

    [Fact]
    public async Task A_name_gives_nothing_only_the_owners_choice_lets_someone_play()
    {
        Assert.False(await Access(s => s.HasAccessAsync(_lizbeth)));
        await Set(_abbe, _lizbeth, true);
        Assert.True(await Access(s => s.HasAccessAsync(_lizbeth)));
        Assert.False(await Access(s => s.HasAccessAsync(_other)));
        Assert.True(await Access(s => s.HasAccessAsync(_abbe)));   // the owner always may, to try the puzzles
        Assert.Single(await Access(s => s.ListAsync(_abbe)));

        await Set(_abbe, _lizbeth, false);
        Assert.False(await Access(s => s.HasAccessAsync(_lizbeth)));
    }

    [Fact]
    public async Task Only_the_owner_can_hand_out_access()
    {
        await Assert.ThrowsAsync<DomainException>(() => Set(_lizbeth, _lizbeth, true));
        await Assert.ThrowsAsync<DomainException>(() => Access(s => s.ListAsync(_other)));
        Assert.False(await Access(s => s.HasAccessAsync(_lizbeth)));
    }

    [Fact]
    public async Task Someone_without_access_cannot_open_or_save_the_puzzles()
    {
        var today = LingoGenerator.Today(_app.Clock.GetUtcNow());
        var none = new Dictionary<string, string>();
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<LingoService>().GetAsync(_other)));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<LingoService>().SaveAsync(_other, today, LingoKind.Sentences, 3, ["x"], 0, false, none)));

        await Set(_abbe, _other, true);
        var overview = await _app.RunAsync(sp => sp.GetRequiredService<LingoService>().GetAsync(_other));
        Assert.Empty(overview.Chapters);
    }
}
