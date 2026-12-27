using BeerHere.Application.Abstractions;
using BeerHere.Application.Account;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class PasswordResetTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _admin, _anna, _otherAdmin;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync();
        _admin = await Register("abbe@example.com", "Abbe");
        _anna = await Register("anna@example.com", "Anna");
        _otherAdmin = await Register("bo@example.com", "Bo");
        await _app.RunAsync(async sp =>
        {
            var users = sp.GetRequiredService<IUserRepository>();
            (await users.GetAsync(_admin))!.MakeSuperAdmin();
            (await users.GetAsync(_otherAdmin))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private async Task<UserId> Register(string email, string name)
    {
        var result = await _app.RunAsync(sp => sp.GetRequiredService<IAccountService>()
            .RegisterAsync(new RegisterAccountCommand(email, "Gammalt1234", name, new DateOnly(1990, 1, 1))));
        Assert.True(result.Succeeded);
        return result.UserId!.Value;
    }

    private Task<T> Run<T>(Func<PasswordResetService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<PasswordResetService>()));

    private Task<bool> PasswordIs(UserId user, string password) => _app.RunAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        return await users.CheckPasswordAsync((await users.FindByIdAsync(user.Value.ToString()))!, password);
    });

    [Fact]
    public async Task The_owner_makes_a_link_and_the_person_sets_a_new_password_with_it_once()
    {
        var token = await Run(s => s.CreateLinkTokenAsync(_admin, _anna));
        Assert.DoesNotContain('+', token); Assert.DoesNotContain('/', token); Assert.DoesNotContain('=', token);   // safe in an address

        Assert.Empty(await Run(s => s.ResetAsync(_anna, token, "Nytt12345")));
        Assert.True(await PasswordIs(_anna, "Nytt12345"));
        Assert.False(await PasswordIs(_anna, "Gammalt1234"));

        Assert.NotEmpty(await Run(s => s.ResetAsync(_anna, token, "Annat12345")));   // the link is good once
        Assert.True(await PasswordIs(_anna, "Nytt12345"));
    }

    [Fact]
    public async Task A_link_for_one_person_does_not_work_for_another_and_a_broken_one_does_not_work_at_all()
    {
        var token = await Run(s => s.CreateLinkTokenAsync(_admin, _anna));
        Assert.NotEmpty(await Run(s => s.ResetAsync(_otherAdmin, token, "Nytt12345")));
        Assert.NotEmpty(await Run(s => s.ResetAsync(_anna, token + "x", "Nytt12345")));
        Assert.NotEmpty(await Run(s => s.ResetAsync(_anna, "!!!", "Nytt12345")));
        Assert.True(await PasswordIs(_anna, "Gammalt1234"));
    }

    [Fact]
    public async Task A_link_is_good_for_two_hours()
    {
        // Identity checks the age against the real clock, so the setting is what can be tested here
        var lifespan = await _app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>().Value.TokenLifespan));
        Assert.Equal(TimeSpan.FromHours(2), lifespan);
    }

    [Fact]
    public async Task A_new_password_must_be_a_proper_one()
    {
        var token = await Run(s => s.CreateLinkTokenAsync(_admin, _anna));
        var errors = await Run(s => s.ResetAsync(_anna, token, "kort"));
        Assert.Contains(errors, e => e.Contains("minst 8 tecken"));
        Assert.Empty(await Run(s => s.ResetAsync(_anna, token, "Langtlosen1")));      // the token was not used up by the failed try
    }

    [Fact]
    public async Task Only_the_owner_can_make_links_and_not_for_other_owners()
    {
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CreateLinkTokenAsync(_anna, _anna)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SearchAsync(_anna, "Abbe")));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.CreateLinkTokenAsync(_admin, _otherAdmin)));
        Assert.NotNull(await Run(s => s.CreateLinkTokenAsync(_admin, _admin)));            // but the owner's own is fine
        Assert.Equal("Anna", (await Run(s => s.SearchAsync(_admin, "Ann"))).Single().DisplayName);
    }

    [Fact]
    public async Task Forgetting_puts_a_note_in_the_owners_inbox_and_says_nothing_about_who_has_an_account()
    {
        await Run(async s => { await s.RequestAsync("anna@example.com"); return 0; });
        await Run(async s => { await s.RequestAsync("ingen@example.com"); return 0; });   // unknown address: nothing happens, and no error
        await Run(async s => { await s.RequestAsync(null); return 0; });

        var inbox = await _app.InboxAsync(_admin);
        Assert.Single(inbox, n => n.Title.Contains("Anna"));
        Assert.Empty(await _app.InboxAsync(_anna));
    }

    [Fact]
    public async Task With_mail_set_up_the_link_is_mailed_to_the_person_and_works()
    {
        _app.Mail.IsConfigured = true;
        _app.Mail.PublicUrl = "https://beerhere.example";
        await Run(async s => { await s.RequestAsync("anna@example.com", "http://localhost/"); return 0; });

        var mail = Assert.Single(_app.Mail.Sent);
        Assert.Equal("anna@example.com", mail.To);
        Assert.Contains("https://beerhere.example/reset/" + _anna.Value + "/", mail.Body);
        Assert.Empty(await _app.InboxAsync(_admin));   // the owner is not bothered when the mail went out

        var token = mail.Body.Split("/reset/" + _anna.Value + "/")[1].Split('\n')[0].Trim();
        Assert.Empty(await Run(s => s.ResetAsync(_anna, token, "Mejlat12345")));
        Assert.True(await PasswordIs(_anna, "Mejlat12345"));
    }

    [Fact]
    public async Task Mail_is_limited_and_unknown_addresses_get_nothing()
    {
        _app.Mail.IsConfigured = true;
        _app.Mail.PublicUrl = "https://beerhere.example";
        await Run(async s => { await s.RequestAsync("anna@example.com"); await s.RequestAsync("anna@example.com"); await s.RequestAsync("ingen@example.com"); return 0; });
        Assert.Single(_app.Mail.Sent);   // second ask within 5 minutes and the unknown address send nothing
    }
}
