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

/// <summary>Per browser tab: lets pages tell the notification bell that notifications were read.</summary>
public sealed class UnreadState
{
    public event Action? Changed;
    public void Raise() => Changed?.Invoke();
}
