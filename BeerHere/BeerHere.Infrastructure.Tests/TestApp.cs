using BeerHere.Application.Abstractions;
using BeerHere.Application;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Application.Profile;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Tests;

/// <summary>A clock tests can move forward.</summary>
public sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Test";
    public string ApplicationName { get; set; } = "BeerHere.Tests";
    public string ContentRootPath { get; set; } = Path.GetTempPath();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

public sealed class FakeEmailSender : IEmailSender
{
    public bool IsConfigured { get; set; }
    public string? PublicUrl { get; set; }
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    public Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        Sent.Add((to, subject, body));
        return Task.FromResult(true);
    }
}

public sealed class FakePushSender : IPushSender
{
    public string? PublicKey { get; set; } = "test-public-key";
    public PushResult Result { get; set; } = PushResult.Delivered;
    public List<(PushTarget Target, PushPayload Payload)> Sent { get; } = [];

    public Task<PushResult> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct = default)
    {
        Sent.Add((target, payload));
        return Task.FromResult(Result);
    }
}

/// <summary>The real application services on a temporary SQLite database with all migrations applied.</summary>
public sealed class TestApp : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    // A bar in Södermalm, Stockholm, and places at various distances from it.
    public const double VenueLat = 59.3100, VenueLon = 18.0700;
    public const double NearLat = 59.3200, NearLon = 18.0700;   // about 1.1 km
    public const double FarLat = 59.5000, FarLon = 18.0700;     // about 21 km

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beerhere-test-{Guid.NewGuid():N}.db");
    private ServiceProvider _root = null!;

    public ManualTimeProvider Clock { get; } = new(Start);
    public FakePushSender Push { get; } = new();
    public FakeEmailSender Mail { get; } = new();

    public static async Task<TestApp> CreateAsync(Action<IServiceCollection>? configure = null)
    {
        var app = new TestApp();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={app._dbPath};Pooling=False",
            ["Challenge:Enabled"] = "false",
            ["MenuScan:Enabled"] = "false",   // tests never go to the network for menus
            ["Skins:Enabled"] = "false",   // tests never go to the network for skins
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        services.AddDataProtection();   // needed by Identity's UserManager (token providers)
        services.AddApplication();
        services.AddInfrastructure(config);
        services.AddSingleton<TimeProvider>(app.Clock);   // replaces the system clock
        services.AddSingleton<IPushSender>(app.Push);     // no real push messages
        services.AddSingleton<IEmailSender>(app.Mail);    // no real e-mail
        configure?.Invoke(services);
        app._root = services.BuildServiceProvider();

        using var scope = app._root.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        return app;
    }

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = _root.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public Task RunAsync(Func<IServiceProvider, Task> action) =>
        RunAsync(async sp => { await action(sp); return 0; });

    public async Task<UserId> AddUserAsync(string name)
    {
        var id = UserId.New();
        await RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            db.DomainUsers.Add(User.Register(id, name, new DateOnly(1990, 1, 1), DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime)));
            await db.SaveChangesAsync();
        });
        return id;
    }

    /// <summary>Lets these people play the daily language puzzles (the owner gives that access by id).</summary>
    public Task GrantLingoAsync(params UserId[] people) => RunAsync(async sp =>
    {
        var users = sp.GetRequiredService<IUserRepository>();
        foreach (var id in people) (await users.GetAsync(id))!.SetLingoAccess(true);
        await sp.GetRequiredService<BeerHere.Domain.SharedKernel.IUnitOfWork>().SaveChangesAsync();
    });

    public Task BefriendAsync(UserId a, UserId b) => RunAsync(async sp =>
    {
        var svc = sp.GetRequiredService<FriendshipService>();
        await svc.SendRequestAsync(a, b);
        var overview = await svc.GetOverviewAsync(b);
        await svc.AcceptAsync(b, overview.Incoming.Single().Id);
    });

    /// <summary>Opts the user in to random pings and stores their (coarsened) position.</summary>
    public Task OpenToRandomAtAsync(UserId user, double lat, double lon, int? radiusKm = null) => RunAsync(async sp =>
    {
        var profile = sp.GetRequiredService<ProfileService>();
        await profile.SetOpenToRandomAsync(user, true);
        await profile.UpdatePositionAsync(user, lat, lon);
        if (radiusKm is { } km) await profile.SetRandomRadiusAsync(user, km);
    });

    public Task<IReadOnlyList<NotificationDto>> InboxAsync(UserId user) =>
        RunAsync(sp => sp.GetRequiredService<NotificationService>().GetInboxAsync(user));

    public async ValueTask DisposeAsync()
    {
        await _root.DisposeAsync();
        foreach (var f in new[] { _dbPath, _dbPath + "-shm", _dbPath + "-wal" })
            if (File.Exists(f)) File.Delete(f);
    }
}
