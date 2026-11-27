using Microsoft.AspNetCore.Identity;

namespace BeerHere.Infrastructure.Identity;

/// <summary>Login identity. Shares its Id with the domain <c>User</c>.</summary>
public sealed class ApplicationUser : IdentityUser<Guid>;
