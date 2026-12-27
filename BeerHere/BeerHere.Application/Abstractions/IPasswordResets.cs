using BeerHere.Domain.Users;

namespace BeerHere.Application.Abstractions;

/// <summary>The login side of resetting a password: one-time tokens and setting the new password.</summary>
public interface IPasswordResets
{
    /// <summary>A one-time token for the person (null if they have no login). It stops working after it has been used, and after a couple of hours.</summary>
    Task<string?> CreateTokenAsync(UserId user, CancellationToken ct = default);

    Task<UserId?> FindByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Sets the new password if the token is right. Gives back the reasons it did not work (empty when it did).</summary>
    Task<IReadOnlyList<string>> ResetAsync(UserId user, string token, string newPassword, CancellationToken ct = default);
}
