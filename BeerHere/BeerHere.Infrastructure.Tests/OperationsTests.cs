using System.IO.Compression;
using BeerHere.Domain.SharedKernel;
using BeerHere.Infrastructure.Operations;
using BeerHere.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Tests;

public sealed class OperationsTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "beerhere-backup-" + Guid.NewGuid().ToString("N"));
    private TestApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await TestApp.CreateAsync(s => s.Configure<BackupOptions>(o => { o.Directory = Path.Combine(_dir, "main"); o.CopyTo = Path.Combine(_dir, "extra"); o.Keep = 3; }));

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private Task<T> Use<T>(Func<DatabaseBackup, Task<T>> action) => _app.RunAsync(sp => action(sp.GetRequiredService<DatabaseBackup>()));

    [Fact]
    public async Task A_backup_is_an_intact_copy_with_the_data_in_it()
    {
        await _app.AddUserAsync("Abbe");
        await _app.AddUserAsync("Kim");
        var file = await Use(b => b.RunAsync());

        var gz = Path.Combine(_dir, "main", file.Name);
        Assert.True(File.Exists(gz));
        var restored = Path.Combine(_dir, "restored.db");
        await using (var input = File.OpenRead(gz)) await using (var gzip = new GZipStream(input, CompressionMode.Decompress)) await using (var output = File.Create(restored))
            await gzip.CopyToAsync(output);

        using var conn = new SqliteConnection($"Data Source={restored};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Users";
        Assert.Equal(2L, cmd.ExecuteScalar());
        Assert.True(File.Exists(Path.Combine(_dir, "extra", file.Name)));          // and the second place got it too
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "main"), "tmp-*"));    // nothing left over
    }

    [Fact]
    public async Task Only_the_newest_copies_are_kept_in_both_places()
    {
        for (var i = 0; i < 5; i++)
        {
            await Use(b => b.RunAsync());
            _app.Clock.Advance(TimeSpan.FromHours(24));
        }
        Assert.Equal(3, Directory.GetFiles(Path.Combine(_dir, "main"), "beerhere-*.db.gz").Length);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(_dir, "extra"), "beerhere-*.db.gz").Length);
        var names = (await Use(b => Task.FromResult(b.List()))).Select(f => f.Name).ToList();
        Assert.Equal(names.OrderByDescending(n => n, StringComparer.Ordinal), names);   // newest first
    }

    [Theory]
    [InlineData("../beerhere.db")]
    [InlineData("beerhere-20260101-000000.db.gz/../x")]
    [InlineData("beerhere.db")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Only_copies_we_made_can_be_asked_for(string? name) =>
        Assert.Null(await Use(b => Task.FromResult(b.PathOf(name))));

    [Fact]
    public async Task The_overview_is_only_for_the_owner()
    {
        var friend = await _app.AddUserAsync("Vän");
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<OpsService>().GetAsync(friend)));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<OpsService>().BackupNowAsync(friend)));
        await Assert.ThrowsAsync<DomainException>(() => _app.RunAsync(sp => sp.GetRequiredService<OpsService>().OpenBackupAsync(friend, "beerhere-20260101-000000.db.gz")));
    }

    [Fact]
    public async Task The_owner_sees_the_numbers_and_can_make_and_download_a_backup()
    {
        var owner = await _app.AddUserAsync("Ägare");
        await _app.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            (await db.DomainUsers.SingleAsync(u => u.Id == owner)).MakeSuperAdmin();
            await db.SaveChangesAsync();
        });
        await _app.AddUserAsync("Vän");

        var made = await _app.RunAsync(sp => sp.GetRequiredService<OpsService>().BackupNowAsync(owner));
        var snap = await _app.RunAsync(sp => sp.GetRequiredService<OpsService>().GetAsync(owner));
        Assert.Equal(2, snap.Users);
        Assert.True(snap.DatabaseBytes > 0);
        Assert.Equal(made.Name, snap.Backups.Single().Name);
        Assert.True(snap.LastBackup!.Succeeded);

        var opened = await _app.RunAsync(sp => sp.GetRequiredService<OpsService>().OpenBackupAsync(owner, made.Name));
        Assert.NotNull(opened);
        await using (opened!.Value.Stream) Assert.True(opened.Value.Stream.Length > 0);
        Assert.Null(await _app.RunAsync(sp => sp.GetRequiredService<OpsService>().OpenBackupAsync(owner, "../x")));
    }

    [Fact]
    public void Recent_logs_keep_only_warnings_and_errors_and_a_limited_number()
    {
        var logs = new RecentLogs();
        var log = logs.CreateLogger("Test");
        log.LogInformation("not shown");
        log.LogWarning("first");
        log.LogError(new InvalidOperationException("boom"), "second");
        var latest = logs.Latest();
        Assert.Equal(["second", "first"], latest.Select(l => l.Message));
        Assert.Equal("InvalidOperationException: boom", latest[0].Exception);

        for (var i = 0; i < RecentLogs.Capacity + 20; i++) log.LogWarning("n{I}", i);
        Assert.Equal(RecentLogs.Capacity, logs.Latest(1000).Count);
    }
}
