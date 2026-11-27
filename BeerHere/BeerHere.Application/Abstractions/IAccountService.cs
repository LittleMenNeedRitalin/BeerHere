using BeerHere.Domain.Users;

namespace BeerHere.Application.Abstractions;

public sealed record RegisterAccountCommand(string Email, string Password, string DisplayName, DateOnly DateOfBirth);

public sealed record RegisterAccountResult(bool Succeeded, UserId? UserId, IReadOnlyList<string> Errors)
{
    public static RegisterAccountResult Success(UserId id) => new(true, id, []);
    public static RegisterAccountResult Failure(IEnumerable<string> errors) => new(false, null, errors.ToList());
}

/// <summary>Creates the login identity and the matching domain user as one operation.</summary>
public interface IAccountService
{
    Task<RegisterAccountResult> RegisterAsync(RegisterAccountCommand command, CancellationToken ct = default);
}
