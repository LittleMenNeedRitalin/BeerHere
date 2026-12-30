using BeerHere.Application.Friends;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<FriendshipService>();
        services.AddScoped<FriendGroupService>();
        services.AddScoped<Pings.PingService>();
        services.AddScoped<Bars.BarService>();
        services.AddScoped<Notifications.NotificationService>();
        services.AddScoped<Safety.SafetyService>();
        services.AddScoped<Profile.ProfileService>();
        services.AddScoped<Stamps.StampService>();
        services.AddScoped<Chat.ChatService>();
        services.AddScoped<Chess.ChessService>();
        services.AddScoped<Pool.PoolService>();
        services.AddScoped<Items.InventoryService>();
        services.AddScoped<Items.ItemTradeService>();
        services.AddScoped<Items.AdminGiftService>();
        services.AddScoped<Fun.DookieService>();
        services.AddScoped<Fun.InnerCircleService>();
        services.AddScoped<Fun.LookService>();
        services.AddScoped<Lingo.LingoAccessService>();
        services.AddScoped<Fun.SecretMapService>();
        services.AddScoped<Lingo.LingoService>();
        services.AddScoped<Lingo.LingoLeagueService>();
        services.AddScoped<Fun.SprayDuelService>();
        services.AddScoped<Cards.ChicagoService>();
        services.AddSingleton<BeerHere.Domain.Wordfeud.IWordList>(_ => BeerHere.Domain.Wordfeud.SwedishWordList.Instance);
        services.AddScoped<Wordfeud.WordfeudService>();
        services.AddScoped<Hitster.HitsterService>();
        services.AddScoped<Hitster.HitsterLibraryService>();
        services.AddScoped<Trivia.TriviaService>();
        services.AddScoped<Shorts.ShortsService>();
        services.AddScoped<Bars.BarProfileService>();
        services.AddSingleton<Account.ResetMailThrottle>();
        services.AddScoped<Account.PasswordResetService>();
        services.AddScoped<Clips.ClipFeedService>();
        services.AddScoped<Items.ShowcaseService>();
        services.AddScoped<Items.TradeUpService>();
        services.AddScoped<Items.CasinoService>();
        services.AddScoped<Stout.StoutService>();
        services.AddScoped<Stout.MenuScanService>();

        // Register every IDomainEventHandler<T> in this assembly.
        foreach (var type in typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Events.IDomainEventHandler<>)))
                services.AddScoped(iface, type);
        return services;
    }
}
