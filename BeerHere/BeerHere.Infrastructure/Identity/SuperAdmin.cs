using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Identity;

public sealed class SuperAdminOptions
{
    public const string SectionName = "SuperAdmin";

    /// <summary>The account with this e-mail address becomes super admin. It must sign in through a provider (e.g. Google) that has verified the address.</summary>
    public string? Email { get; set; }

    public bool Matches(string? email) =>
        !string.IsNullOrWhiteSpace(Email) && string.Equals(Email.Trim(), email?.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Makes the configured account super admin at startup (for accounts that already exist).</summary>
internal sealed class SuperAdminSeeder(
    IServiceScopeFactory scopes, IOptions<SuperAdminOptions> options, ILogger<SuperAdminSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Email)) return;
        try
        {
            using var scope = scopes.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var identity = await userManager.FindByEmailAsync(options.Value.Email.Trim());
            if (identity is null) return;

            // A password account's e-mail is not verified, so only a provider login (Google) proves it is the owner.
            if ((await userManager.GetLoginsAsync(identity)).Count == 0)
            {
                logger.LogWarning("The super admin account has no verified provider login; not promoting it.");
                return;
            }

            var user = await db.DomainUsers.FirstOrDefaultAsync(u => u.Id == new UserId(identity.Id), ct);
            if (user is null || user.IsSuperAdmin) return;
            user.MakeSuperAdmin();
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Promoted {Name} to super admin", user.DisplayName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never stop the app over this.
            logger.LogWarning(ex, "Could not apply the super admin setting");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
