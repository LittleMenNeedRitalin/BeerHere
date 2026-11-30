using BeerHere.Application.Abstractions;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Tests;

public class SuperAdminTests : IAsyncLifetime
{
    private const string OwnerEmail = "albin.westin@irm.se";
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task SeedAsync() => _app.RunAsync(sp => new SuperAdminSeeder(
        sp.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new SuperAdminOptions { Email = OwnerEmail }),
        NullLogger<SuperAdminSeeder>.Instance).StartAsync(CancellationToken.None));

    private async Task<UserId> RegisterWithPasswordAsync(string email)
    {
        var result = await _app.RunAsync(sp => sp.GetRequiredService<IAccountService>()
            .RegisterAsync(new RegisterAccountCommand(email, "Losenord123!", "Abbe", new DateOnly(1990, 1, 1))));
        return result.UserId!.Value;
    }

    private Task<bool> IsSuperAdminAsync(UserId id) => _app.RunAsync(sp =>
        sp.GetRequiredService<AppDbContext>().DomainUsers.AsNoTracking().Where(u => u.Id == id).Select(u => u.IsSuperAdmin).SingleAsync());

    [Fact]
    public async Task The_existing_account_with_the_owners_email_becomes_super_admin()
    {
        var abbe = await RegisterWithPasswordAsync(OwnerEmail);
        var other = await RegisterWithPasswordAsync("someone@example.com");

        await SeedAsync();

        Assert.True(await IsSuperAdminAsync(abbe));
        Assert.False(await IsSuperAdminAsync(other));
    }

    [Fact]
    public async Task Running_it_again_keeps_the_same_single_super_admin()
    {
        var abbe = await RegisterWithPasswordAsync(OwnerEmail);
        await SeedAsync();
        await SeedAsync();

        Assert.True(await IsSuperAdminAsync(abbe));
    }
}
