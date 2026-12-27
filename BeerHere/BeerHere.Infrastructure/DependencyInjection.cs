using BeerHere.Application.Abstractions;
using BeerHere.Application.Bars;
using BeerHere.Application.Events;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Push;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Social;
using BeerHere.Infrastructure.Notifications;
using BeerHere.Infrastructure.Bars;
using BeerHere.Infrastructure.Bars.Cache;
using Microsoft.Extensions.Options;
using BeerHere.Domain.Badges;
using BeerHere.Application.Chess;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Items;
using BeerHere.Application.Items;
using BeerHere.Infrastructure.Items;
using BeerHere.Domain.Pool;
using BeerHere.Infrastructure.Chess;
using BeerHere.Domain.Chat;
using BeerHere.Infrastructure.Badges;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using BeerHere.Infrastructure.Persistence;
using BeerHere.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default") ?? "Data Source=beerhere.db";
        EnsureSqliteDirectoryExists(connectionString);
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString).AddInterceptors(new Persistence.SqliteTuning())
            // Several collections in one query is fine at this size; the warning only drowned the real ones in the owner's overview.
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.MultipleCollectionIncludeWarning)));

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.Configure<OsmOptions>(configuration.GetSection(OsmOptions.SectionName));
        services.AddMemoryCache();
        services.AddSingleton<BeerHere.Application.Common.IReadCache, BeerHere.Infrastructure.Caching.MemoryReadCache>();
        services.AddHttpClient<OsmBarFinder>((sp, client) =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan; // per-attempt timeouts are applied in OsmBarFinder
            client.DefaultRequestHeaders.UserAgent.ParseAdd(sp.GetRequiredService<IOptions<OsmOptions>>().Value.UserAgent);
        });

        // Weapon skins from an open list. Switch off with Skins:Enabled=false (then only the bars' own things are found).
        services.Configure<SkinOptions>(configuration.GetSection(SkinOptions.SectionName));
        services.PostConfigure<SkinOptions>(o => o.CacheDirectory ??= Path.Combine(SqliteDirectory(connectionString), "skins"));
        services.AddHttpClient(nameof(CsSkinCatalog));
        if (configuration.GetValue("Skins:Enabled", true))
        {
            services.AddSingleton<ISkinCatalog, CsSkinCatalog>();
            services.AddHostedService<SkinCatalogWarmup>();
        }
        else services.AddSingleton<ISkinCatalog, NoSkinCatalog>();

        // Looking at the bars' own websites for stout. Switch off with MenuScan:Enabled=false.
        services.Configure<BeerHere.Infrastructure.Bars.Menus.MenuScanOptions>(configuration.GetSection(BeerHere.Infrastructure.Bars.Menus.MenuScanOptions.SectionName));
        services.AddHttpClient(BeerHere.Infrastructure.Bars.Menus.WebMenuFetcher.ClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(15);
            c.DefaultRequestHeaders.UserAgent.ParseAdd(BeerHere.Infrastructure.Bars.Menus.WebMenuFetcher.Agent + "/1.0");
        }).ConfigurePrimaryHttpMessageHandler(BeerHere.Infrastructure.Bars.Menus.WebMenuFetcher.CreateHandler);
        services.AddSingleton<BeerHere.Infrastructure.Bars.Menus.MenuScanQueue>();
        services.AddSingleton<BeerHere.Application.Stout.IMenuScanQueue>(sp => sp.GetRequiredService<BeerHere.Infrastructure.Bars.Menus.MenuScanQueue>());
        services.AddScoped<BeerHere.Application.Stout.IMenuFetcher, BeerHere.Infrastructure.Bars.Menus.WebMenuFetcher>();
        if (configuration.GetValue("MenuScan:Enabled", true)) services.AddHostedService<BeerHere.Infrastructure.Bars.Menus.MenuScanWorker>();

        services.AddSingleton<BarTileCache>();
        services.AddScoped<IBarFinder, CachedBarFinder>();
        services.AddHostedService<BarSeedService>();

        services.Configure<WebPushOptions>(configuration.GetSection(WebPushOptions.SectionName));
        services.AddSingleton<IPushSender, WebPushSender>();
        services.AddSingleton<IRealtimeHub, InProcessRealtimeHub>();
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationPreferenceRepository, NotificationPreferenceRepository>();
        services.AddScoped<ISafetyRepository, SafetyRepository>();
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IInviteRedemptionRepository, InviteRedemptionRepository>();
        services.AddScoped<IAvatarRepository, AvatarRepository>();
        services.AddScoped<IBarStampRepository, BarStampRepository>();
        services.AddScoped<IActivityRepository, ActivityRepository>();
        services.AddScoped<IStampPhotoRepository, StampPhotoRepository>();
        services.AddScoped<IStampReactionRepository, StampReactionRepository>();
        services.AddScoped<IPingArrivalRepository, PingArrivalRepository>();
        services.AddScoped<IFriendGroupRepository, FriendGroupRepository>();
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<IChessRepository, ChessRepository>();
        services.AddScoped<IPoolRepository, PoolRepository>();
        services.AddSingleton<BeerHere.Application.Pool.IBotScheduler, BeerHere.Infrastructure.Pool.BotScheduler>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IItemTradeRepository, ItemTradeRepository>();
        services.AddScoped<BeerHere.Domain.Stout.IStoutRepository, StoutRepository>();
        services.AddScoped<BeerHere.Domain.Fun.ISecretPinRepository, SecretPinRepository>();
        services.AddScoped<BeerHere.Domain.Lingo.ILingoProgressRepository, LingoProgressRepository>();
        services.AddScoped<BeerHere.Domain.Fun.ISprayDuelRepository, SprayDuelRepository>();
        services.AddScoped<BeerHere.Domain.Cards.IChicagoTableRepository, ChicagoTableRepository>();
        services.AddScoped<BeerHere.Domain.Hitster.IHitsterTableRepository, HitsterTableRepository>();
        services.AddScoped<BeerHere.Domain.Hitster.IHitsterTrackRepository, HitsterTrackRepository>();
        services.AddScoped<BeerHere.Domain.Trivia.ITriviaTableRepository, TriviaTableRepository>();
        services.AddScoped<BeerHere.Domain.Wordfeud.IWordfeudMatchRepository, WordfeudMatchRepository>();
        services.AddScoped<BeerHere.Domain.Shorts.IShortRepository, ShortRepository>();
        services.AddScoped<BeerHere.Domain.Bars.IBarProfileRepository, BarProfileRepository>();
        services.AddScoped<BeerHere.Domain.Clips.IClipRepository, ClipRepository>();
        services.Configure<BeerHere.Infrastructure.Hitster.SpotifyOptions>(configuration.GetSection(BeerHere.Infrastructure.Hitster.SpotifyOptions.SectionName));
        services.AddHttpClient(BeerHere.Infrastructure.Hitster.SpotifyTrackFinder.ClientName, c => { c.Timeout = TimeSpan.FromSeconds(15); c.DefaultRequestHeaders.UserAgent.ParseAdd("BeerHere/1.0"); });
        services.AddSingleton<BeerHere.Application.Hitster.ISpotifyTrackFinder, BeerHere.Infrastructure.Hitster.SpotifyTrackFinder>();
        services.AddHttpClient(BeerHere.Infrastructure.Clips.YoutubeClipChecker.ClientName, c => { c.Timeout = TimeSpan.FromSeconds(10); c.DefaultRequestHeaders.UserAgent.ParseAdd("BeerHere/1.0"); });
        services.AddScoped<BeerHere.Application.Clips.IClipChecker, BeerHere.Infrastructure.Clips.YoutubeClipChecker>();
        services.AddHostedService<BeerHere.Infrastructure.Bars.KnownBarsRefresher>();
        services.AddSingleton<BeerHere.Application.Shorts.IShortStorage, BeerHere.Infrastructure.Shorts.LocalShortStorage>();
        services.AddSingleton<IGameEvents, InProcessGameEvents>();
        services.AddHostedService<ChessClockService>();
        if (configuration.GetValue("Challenge:Enabled", true)) services.AddHostedService<BeerHere.Infrastructure.Bars.Menus.ChallengeAwardService>();
        services.AddHostedService<StampAwardService>();
        services.AddScoped<IFriendshipRepository, FriendshipRepository>();
        services.AddScoped<IPingRepository, PingRepository>();
        services.Configure<SuperAdminOptions>(configuration.GetSection(SuperAdminOptions.SectionName));
        services.AddHostedService<SuperAdminSeeder>();

        // Nightly copy of the database and the owner's overview (see Operations). Switch the copy off with Backup:Enabled=false.
        services.Configure<BeerHere.Infrastructure.Operations.BackupOptions>(configuration.GetSection(BeerHere.Infrastructure.Operations.BackupOptions.SectionName));
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<IConfiguration>(services, configuration);
        services.AddSingleton<BeerHere.Infrastructure.Operations.DatabaseBackup>();
        services.AddHostedService<BeerHere.Infrastructure.Operations.BackupService>();
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<BeerHere.Infrastructure.Operations.RecentLogs>(services);
        services.AddScoped<BeerHere.Infrastructure.Operations.OpsService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IPasswordResets, PasswordResets>();
        services.Configure<BeerHere.Infrastructure.Email.EmailOptions>(configuration.GetSection(BeerHere.Infrastructure.Email.EmailOptions.SectionName));
        services.AddSingleton<IEmailSender, BeerHere.Infrastructure.Email.SmtpEmailSender>();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));   // a reset link is good for two hours
        return services;
    }

    private static string SqliteDirectory(string connectionString)
    {
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        return string.IsNullOrWhiteSpace(dataSource) || dataSource.StartsWith(':') || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? AppContext.BaseDirectory
            : Path.GetDirectoryName(Path.GetFullPath(dataSource)) ?? AppContext.BaseDirectory;
    }

    /// <summary>SQLite creates the file but not its folder, e.g. /home/data on the hosting server.</summary>
    private static void EnsureSqliteDirectoryExists(string connectionString)
    {
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        if (string.IsNullOrWhiteSpace(dataSource) || dataSource.StartsWith(':') || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return;

        if (Path.GetDirectoryName(Path.GetFullPath(dataSource)) is { Length: > 0 } directory)
            Directory.CreateDirectory(directory);
    }
}
