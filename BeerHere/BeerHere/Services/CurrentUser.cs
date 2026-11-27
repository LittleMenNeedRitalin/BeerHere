using System.Security.Claims;
using BeerHere.Domain.Users;
using Microsoft.AspNetCore.Components.Authorization;

namespace BeerHere.Services;

/// <summary>Resolves the signed-in domain <see cref="UserId"/> from the authentication state.</summary>
public sealed class CurrentUser(AuthenticationStateProvider authState)
{
    public async Task<UserId?> GetIdAsync()
    {
        var state = await authState.GetAuthenticationStateAsync();
        var raw = state.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? new UserId(id) : null;
    }

    public async Task<UserId> RequireIdAsync() =>
        await GetIdAsync() ?? throw new InvalidOperationException("Ingen inloggad användare.");
}
