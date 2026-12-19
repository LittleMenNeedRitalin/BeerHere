using BeerHere.Application.Fun;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class DookieTests : IAsyncLifetime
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
            (await users.GetAsync(_hampus))!.SetGothicFromStart(true);
            (await users.GetAsync(_bantman))!.SetInnerCircle(true);
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Run<T>(Func<DookieService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<DookieService>()));

    [Fact]
    public async Task Only_the_owner_and_the_chosen_ones_are_part_of_it()
    {
        Assert.True(await Run(s => s.IsInvolvedAsync(_abbe)));
        Assert.True(await Run(s => s.IsInvolvedAsync(_hampus)));
        Assert.True(await Run(s => s.IsInvolvedAsync(_bantman)));
        Assert.False(await Run(s => s.IsInvolvedAsync(_other)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(_other)));
        Assert.Empty(await _app.InboxAsync(_abbe));
    }

    [Fact]
    public async Task The_owner_chooses_who_and_each_chosen_one_reaches_only_the_owner()
    {
        Assert.Equal("Hampusstonemountain", await Run(s => s.SendAsync(_abbe, _hampus)));
        Assert.Equal("Bantman", await Run(s => s.SendAsync(_abbe, _bantman)));
        Assert.Contains("Abbe tog just en dookie", Assert.Single(await _app.InboxAsync(_hampus)).Title);
        Assert.Contains("Abbe tog just en dookie", Assert.Single(await _app.InboxAsync(_bantman)).Title);

        Assert.Equal("Abbe", await Run(s => s.SendAsync(_bantman)));
        Assert.Contains("Bantman tog just en dookie", Assert.Single(await _app.InboxAsync(_abbe)).Title);
        Assert.Single(await _app.InboxAsync(_hampus));   // the one from Bantman did not reach Hampus
        Assert.Empty(await _app.InboxAsync(_other));
    }

    [Fact]
    public async Task The_owner_with_two_to_choose_from_must_say_who()
    {
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(_abbe)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(_abbe, _other)));       // not one of the chosen
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(_bantman, _hampus)));   // the chosen ones cannot reach each other
        Assert.Empty(await _app.InboxAsync(_hampus));
    }

    [Fact]
    public async Task The_owner_and_the_chosen_ones_can_choose_the_gothic_look_but_only_Hampus_has_it_from_the_start()
    {
        Assert.True(await Run(s => s.CanChooseGothicAsync(_abbe)));
        Assert.True(await Run(s => s.CanChooseGothicAsync(_hampus)));
        Assert.True(await Run(s => s.CanChooseGothicAsync(_bantman)));
        Assert.False(await Run(s => s.CanChooseGothicAsync(_other)));

        Assert.True(await Run(s => s.GothicByDefaultAsync(_hampus)));
        Assert.False(await Run(s => s.GothicByDefaultAsync(_abbe)));
        Assert.False(await Run(s => s.GothicByDefaultAsync(_bantman)));
        Assert.False(await Run(s => s.GothicByDefaultAsync(_other)));
    }

    [Fact]
    public async Task A_name_gives_no_access_only_the_owners_choice_does()
    {
        var copycat = await _app.AddUserAsync("Bantman");   // the same name as a chosen one, but not chosen
        Assert.False(await Run(s => s.IsInvolvedAsync(copycat)));
        Assert.False(await Run(s => s.CanChooseGothicAsync(copycat)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(copycat)));
        // the owner is offered the chosen ones only, so the copycat gets nothing from the owner either
        Assert.DoesNotContain(await Run(s => s.ChoicesAsync(_abbe)), c => c.Id == copycat);
    }

    [Fact]
    public async Task Only_the_owner_can_change_who_is_in_the_circle()
    {
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<InnerCircleService>().SetAsync(_hampus, _other, true, false)));
        await _app.RunAsync(sp => sp.GetRequiredService<InnerCircleService>().SetAsync(_abbe, _other, true, true));
        Assert.True(await Run(s => s.IsInvolvedAsync(_other)));
        Assert.True(await Run(s => s.GothicByDefaultAsync(_other)));
        await _app.RunAsync(sp => sp.GetRequiredService<InnerCircleService>().SetAsync(_abbe, _other, false, true));
        Assert.False(await Run(s => s.IsInvolvedAsync(_other)));
        Assert.False(await Run(s => s.GothicByDefaultAsync(_other)));   // goth needs the circle
    }
}
