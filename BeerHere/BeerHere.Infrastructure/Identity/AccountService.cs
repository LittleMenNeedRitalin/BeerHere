using BeerHere.Application.Abstractions;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace BeerHere.Infrastructure.Identity;

internal sealed class AccountService(
    UserManager<ApplicationUser> userManager,
    AppDbContext db,
    TimeProvider clock,
    Microsoft.Extensions.Options.IOptions<SuperAdminOptions> superAdmin) : IAccountService
{
    public async Task<RegisterAccountResult> RegisterExternalAsync(RegisterExternalCommand command, CancellationToken ct = default)
    {
        var id = UserId.New();
        User domainUser;
        try
        {
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            domainUser = User.Register(id, command.DisplayName, command.DateOfBirth, today);
        }
        catch (DomainException ex)
        {
            return RegisterAccountResult.Failure([ex.Message]);
        }

        if (await userManager.FindByEmailAsync(command.Email) is not null)
            return RegisterAccountResult.Failure(["E-postadressen används redan av ett annat konto."]);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // No password: the person signs in through the provider. The provider has verified the address.
        var identity = new ApplicationUser { Id = id.Value, UserName = command.Email, Email = command.Email, EmailConfirmed = true };
        var created = await userManager.CreateAsync(identity);
        if (!created.Succeeded)
            return RegisterAccountResult.Failure(created.Errors.Select(e => e.Description));

        var linked = await userManager.AddLoginAsync(identity, new UserLoginInfo(command.Provider, command.ProviderKey, command.Provider));
        if (!linked.Succeeded)
            return RegisterAccountResult.Failure(linked.Errors.Select(e => e.Description));

        // The provider has verified this address, so the owner can be recognised straight away.
        if (superAdmin.Value.Matches(command.Email)) domainUser.MakeSuperAdmin();

        db.DomainUsers.Add(domainUser);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return RegisterAccountResult.Success(id);
    }

    public async Task<RegisterAccountResult> RegisterAsync(RegisterAccountCommand command, CancellationToken ct = default)
    {
        var id = UserId.New();
        User domainUser;
        try
        {
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            domainUser = User.Register(id, command.DisplayName, command.DateOfBirth, today);
        }
        catch (DomainException ex)
        {
            return RegisterAccountResult.Failure([ex.Message]);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var identity = new ApplicationUser { Id = id.Value, UserName = command.Email, Email = command.Email };
        var created = await userManager.CreateAsync(identity, command.Password);
        if (!created.Succeeded)
            return RegisterAccountResult.Failure(created.Errors.Select(e => e.Description));

        db.DomainUsers.Add(domainUser);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return RegisterAccountResult.Success(id);
    }
}
