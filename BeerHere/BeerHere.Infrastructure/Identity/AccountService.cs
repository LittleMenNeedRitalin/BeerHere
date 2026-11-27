using BeerHere.Application.Abstractions;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace BeerHere.Infrastructure.Identity;

internal sealed class AccountService(
    UserManager<ApplicationUser> userManager,
    AppDbContext db,
    TimeProvider clock) : IAccountService
{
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
