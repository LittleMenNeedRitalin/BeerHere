using BeerHere.Application;
using BeerHere.Components;
using BeerHere.Infrastructure;
using BeerHere.Infrastructure.Identity;
using BeerHere.Infrastructure.Persistence;
using BeerHere.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies(o =>
{
    o.ApplicationCookie?.Configure(c =>
    {
        c.LoginPath = "/login";
        c.Cookie.HttpOnly = true;
        c.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        c.Cookie.SameSite = SameSiteMode.Lax;
        c.SlidingExpiration = true;
        c.ExpireTimeSpan = TimeSpan.FromDays(30);
    });
});
builder.Services.AddAuthorization();

var app = builder.Build();

// Apply database migrations at start-up (default on). Fine for a single instance with SQLite;
// set Database:MigrateOnStartup=false if you run several instances or move to a server database.
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// For the host's health check (used by the deployment workflow to verify the new version started).
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();

app.MapPost("/logout", async ([FromServices] SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
{
    await signInManager.SignOutAsync();
    return Results.LocalRedirect("~/login");
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(BeerHere.Client._Imports).Assembly);

app.Run();
