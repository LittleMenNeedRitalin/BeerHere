using BeerHere.Domain.Users;

namespace BeerHere.Application.Abstractions;

public sealed record RegisterAccountCommand(string Email, string Password, string DisplayName, DateOnly DateOfBirth);

/// <summary>Sign-up through an external provider such as Google. The provider has verified the e-mail address.</summary>
public sealed record RegisterExternalCommand(string Email, string DisplayName, DateOnly DateOfBirth, string Provider, string ProviderKey);

public sealed record RegisterAccountResult(bool Succeeded, UserId? UserId, IReadOnlyList<string> Errors)
{
    public static RegisterAccountResult Success(UserId id) => new(true, id, []);
    public static RegisterAccountResult Failure(IEnumerable<string> errors) => new(false, null, errors.ToList());
}

/// <summary>Creates the login identity and the matching domain user as one operation.</summary>
public interface IAccountService
{
    Task<RegisterAccountResult> RegisterAsync(RegisterAccountCommand command, CancellationToken ct = default);

    /// <summary>Creates an account without a password, linked to the external login. The e-mail is marked as verified.</summary>
    Task<RegisterAccountResult> RegisterExternalAsync(RegisterExternalCommand command, CancellationToken ct = default);
}
