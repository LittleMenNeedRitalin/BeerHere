using BeerHere.Application.Abstractions;
using BeerHere.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace BeerHere.Infrastructure.Identity;

internal sealed class PasswordResets(UserManager<ApplicationUser> userManager) : IPasswordResets
{
    public async Task<string?> CreateTokenAsync(UserId user, CancellationToken ct = default) =>
        await userManager.FindByIdAsync(user.Value.ToString()) is { } identity ? await userManager.GeneratePasswordResetTokenAsync(identity) : null;

    public async Task<UserId?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        await userManager.FindByEmailAsync(email) is { } identity ? new UserId(identity.Id) : null;

    public async Task<IReadOnlyList<string>> ResetAsync(UserId user, string token, string newPassword, CancellationToken ct = default)
    {
        var identity = await userManager.FindByIdAsync(user.Value.ToString());
        if (identity is null) return ["Länken fungerar inte. Be om en ny."];

        var result = await userManager.ResetPasswordAsync(identity, token, newPassword);
        if (!result.Succeeded)
            return result.Errors.Select(e => e.Code switch
            {
                "InvalidToken" => "Länken har gått ut eller är redan använd. Be om en ny.",
                "PasswordTooShort" => "Lösenordet måste ha minst 8 tecken.",
                "PasswordRequiresDigit" => "Lösenordet måste ha minst en siffra.",
                "PasswordRequiresLower" => "Lösenordet måste ha minst en liten bokstav.",
                "PasswordRequiresUpper" => "Lösenordet måste ha minst en stor bokstav.",
                _ => e.Description,
            }).Distinct().ToList();

        // a person who got locked out by trying the old password can sign in again at once
        await userManager.SetLockoutEndDateAsync(identity, null);
        await userManager.ResetAccessFailedCountAsync(identity);
        return [];
    }
}
