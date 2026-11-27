using BeerHere.Application.Friends;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<FriendshipService>();
        return services;
    }
}
