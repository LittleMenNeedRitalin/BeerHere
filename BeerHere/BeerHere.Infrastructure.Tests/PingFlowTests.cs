using BeerHere.Application;
using BeerHere.Application.Friends;
using BeerHere.Application.Pings;
using BeerHere.Domain.Pings;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure;
using BeerHere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Tests;

/// <summary>Runs the application services against a real (temporary) SQLite database with all migrations applied.</summary>
public sealed class PingFlowTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"beerhere-test-{Guid.NewGuid():N}.db");
    private ServiceProvider _root = null!;

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = $"Data Source={_dbPath};Pooling=False" })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new TestHostEnvironment());
        services.AddApplication();
        services.AddInfrastructure(config);
        _root = services.BuildServiceProvider();

        using var scope = _root.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _root.DisposeAsync();
        foreach (var f in new[] { _dbPath, _dbPath + "-shm", _dbPath + "-wal" })
            if (File.Exists(f)) File.Delete(f);
    }

    private async Task<UserId> AddUserAsync(string name)
    {
        using var scope = _root.CreateScope();
        var id = UserId.New();
        var user = User.Register(id, name, new DateOnly(1990, 1, 1), DateOnly.FromDateTime(DateTime.UtcNow));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.DomainUsers.Add(user);
        await db.SaveChangesAsync();
        return id;
    }

    private async Task BefriendAsync(UserId a, UserId b)
    {
        using var scope = _root.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<FriendshipService>();
        await svc.SendRequestAsync(a, b);
        var overview = await svc.GetOverviewAsync(b);
        await svc.AcceptAsync(b, overview.Incoming.Single().Id);
    }

    private async Task<T> InScope<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = _root.CreateScope();
        return await action(scope.ServiceProvider);
    }

    [Fact]
    public async Task Friends_see_ping_respond_and_creator_sees_answer()
    {
        var anna = await AddUserAsync("Anna");
        var bosse = await AddUserAsync("Bosse");
        await BefriendAsync(anna, bosse);

        var pingId = await InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", "Götgatan 1", DateTimeOffset.UtcNow.AddHours(3), "Öl?", PingAudience.Friends)));

        var feed = await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(bosse));
        var ping = Assert.Single(feed);
        Assert.Equal("Pub Anchor", ping.VenueName);
        Assert.Equal("Anna", ping.Creator.DisplayName);

        await InScope(async sp => { await sp.GetRequiredService<PingService>().RespondAsync(bosse, pingId, ResponseKind.Going); return 0; });
        await InScope(async sp => { await sp.GetRequiredService<PingService>().RespondAsync(bosse, pingId, ResponseKind.Maybe); return 0; });

        var annasFeed = await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(anna));
        var mine = Assert.Single(annasFeed);
        Assert.True(mine.IsMine);
        Assert.Empty(mine.GoingNames);
        Assert.Equal(1, mine.MaybeCount);
    }

    [Fact]
    public async Task Ping_to_chosen_friends_is_seen_and_answered_only_by_them()
    {
        var anna = await AddUserAsync("Anna");
        var bosse = await AddUserAsync("Bosse");
        var cia = await AddUserAsync("Cia");
        await BefriendAsync(anna, bosse);
        await BefriendAsync(anna, cia);

        var pingId = await InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", null, DateTimeOffset.UtcNow.AddHours(3), null, PingAudience.Friends,
                RecipientIds: [bosse.Value])));

        Assert.Single(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(bosse)));
        Assert.Empty(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(cia)));
        await Assert.ThrowsAsync<DomainException>(() => InScope(async sp =>
        {
            await sp.GetRequiredService<PingService>().RespondAsync(cia, pingId, ResponseKind.Going);
            return 0;
        }));

        var mine = Assert.Single(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(anna)));
        Assert.Equal(["Bosse"], mine.RecipientNames);
        await InScope(async sp => { await sp.GetRequiredService<PingService>().RespondAsync(bosse, pingId, ResponseKind.Going); return 0; });
    }

    [Fact]
    public async Task Only_your_own_friends_can_be_chosen()
    {
        var anna = await AddUserAsync("Anna");
        var bosse = await AddUserAsync("Bosse");
        var stranger = await AddUserAsync("Stranger");
        await BefriendAsync(anna, bosse);

        await Assert.ThrowsAsync<DomainException>(() => InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", null, DateTimeOffset.UtcNow.AddHours(3), null, PingAudience.Friends,
                RecipientIds: [bosse.Value, stranger.Value]))));
        Assert.Empty(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(anna)));
    }

    [Fact]
    public async Task Answers_with_comments_are_shown_and_a_no_stays_private_to_the_creator()
    {
        var anna = await AddUserAsync("Anna");
        var bosse = await AddUserAsync("Bosse");
        var cia = await AddUserAsync("Cia");
        await BefriendAsync(anna, bosse);
        await BefriendAsync(anna, cia);
        var pingId = await InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", null, DateTimeOffset.UtcNow.AddHours(3), null, PingAudience.Friends)));

        await InScope(async sp => { await sp.GetRequiredService<PingService>().RespondAsync(bosse, pingId, ResponseKind.Going, "Kommer 20 min sent"); return 0; });
        await InScope(async sp => { await sp.GetRequiredService<PingService>().RespondAsync(cia, pingId, ResponseKind.No, "Jobbar tyvärr"); return 0; });

        var annas = Assert.Single(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(anna)));
        Assert.Contains(annas.Replies!, r => r.Name == "Bosse" && r.Comment == "Kommer 20 min sent");
        Assert.Contains(annas.Replies!, r => r.Name == "Cia" && r.Kind == ResponseKind.No && r.Comment == "Jobbar tyvärr");

        var bosses = Assert.Single(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(bosse)));
        Assert.Equal("Kommer 20 min sent", bosses.MyComment);
        Assert.DoesNotContain(bosses.Replies!, r => r.Kind == ResponseKind.No);

        var cias = Assert.Single(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(cia)));
        Assert.Contains(cias.Replies!, r => r.Name == "Du" && r.Kind == ResponseKind.No);
    }

    [Fact]
    public async Task Non_friends_cannot_see_or_respond()
    {
        var anna = await AddUserAsync("Anna");
        var stranger = await AddUserAsync("Stranger");

        var pingId = await InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", null, DateTimeOffset.UtcNow.AddHours(3), null, PingAudience.Friends)));

        Assert.Empty(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(stranger)));
        await Assert.ThrowsAsync<DomainException>(() => InScope(async sp =>
        {
            await sp.GetRequiredService<PingService>().RespondAsync(stranger, pingId, ResponseKind.Going);
            return 0;
        }));
    }

    [Fact]
    public async Task Cancelled_ping_disappears_from_feed()
    {
        var anna = await AddUserAsync("Anna");
        var pingId = await InScope(sp => sp.GetRequiredService<PingService>().CreateAsync(anna,
            new CreatePingCommand("Pub Anchor", null, DateTimeOffset.UtcNow.AddHours(3), null, PingAudience.Friends)));

        await InScope(async sp => { await sp.GetRequiredService<PingService>().CancelAsync(anna, pingId); return 0; });

        Assert.Empty(await InScope(sp => sp.GetRequiredService<PingService>().GetFeedAsync(anna)));
    }

    [Fact]
    public async Task Duplicate_friend_request_is_rejected()
    {
        var a = await AddUserAsync("A1");
        var b = await AddUserAsync("B1");
        await BefriendAsync(a, b);
        await Assert.ThrowsAsync<DomainException>(() => InScope(async sp =>
        {
            await sp.GetRequiredService<FriendshipService>().SendRequestAsync(b, a);
            return 0;
        }));
    }
}
