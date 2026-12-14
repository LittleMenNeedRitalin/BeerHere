using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BeerHere.Infrastructure.Persistence;

/// <summary>
/// Settings for every SQLite connection. WAL lets readers and the writer work at the same time (the pages, the background services and the
/// quiz no longer wait for each other), and NORMAL sync is safe with WAL while being much faster than the default FULL.
/// </summary>
internal sealed class SqliteTuning : DbConnectionInterceptor
{
    private const string Pragmas = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY; PRAGMA busy_timeout=5000; PRAGMA cache_size=-20000;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Apply(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Apply(connection);
        return Task.CompletedTask;
    }

    private static void Apply(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Pragmas;
        command.ExecuteNonQuery();
    }
}
