using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Services;

/// <summary>
/// Runs each call in its own DI scope (its own database connection).
///
/// In Blazor Server every component on a page shares one scope, and a database context must not be used by two
/// operations at the same time. With several live components (notification bell, page, map) and real-time updates
/// arriving on other threads, that would throw. One scope per call avoids it.
/// </summary>
public sealed class ServiceRunner(IServiceScopeFactory scopes)
{
    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = scopes.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public async Task RunAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = scopes.CreateScope();
        await action(scope.ServiceProvider);
    }

    public Task<TResult> UseAsync<TService, TResult>(Func<TService, Task<TResult>> action) where TService : notnull =>
        RunAsync(sp => action(sp.GetRequiredService<TService>()));

    public Task UseAsync<TService>(Func<TService, Task> action) where TService : notnull =>
        RunAsync(sp => action(sp.GetRequiredService<TService>()));
}

/// <summary>Per browser tab: lets one component tell the top bar that something it shows has changed.</summary>
public sealed class UnreadState
{
    /// <summary>Notifications were read, so the bell's count is out of date.</summary>
    public event Action? Changed;
    public void Raise() => Changed?.Invoke();

    /// <summary>The user changed their name or picture, so the top bar must show the new one.</summary>
    public event Action? ProfileChanged;
    public void RaiseProfileChanged() => ProfileChanged?.Invoke();
}
