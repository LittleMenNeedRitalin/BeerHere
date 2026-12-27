using BeerHere.Application.Abstractions;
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

    /// <summary>Recovery for a locked-out owner: while this is true, the app writes a one-time password reset link for the account above to its log at startup. Turn it off again afterwards.</summary>
    public bool LogResetLink { get; set; }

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

            if (options.Value.LogResetLink && await scope.ServiceProvider.GetRequiredService<IPasswordResets>().CreateTokenAsync(new UserId(identity.Id), ct) is { } token)
                logger.LogWarning("Password reset link for the owner (valid 2 hours, one use): /reset/{UserId}/{Token}", identity.Id, BeerHere.Application.Account.PasswordResetService.EncodeToken(token));

            // The e-mail address is unique, so an existing account with it belongs to its owner. A password account's
            // address is not verified though, so after the first super admin exists, only an account that signs in
            // through a provider (Google, which has verified the address) can be promoted.
            var id = new UserId(identity.Id);
            var hasProviderLogin = (await userManager.GetLoginsAsync(identity)).Count > 0;
            var otherSuperAdminExists = await db.DomainUsers.AnyAsync(u => u.IsSuperAdmin && u.Id != id, ct);
            if (!hasProviderLogin && otherSuperAdminExists)
            {
                logger.LogWarning("There is already a super admin and this account has no verified provider login; not promoting it.");
                return;
            }


            var user = await db.DomainUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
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
