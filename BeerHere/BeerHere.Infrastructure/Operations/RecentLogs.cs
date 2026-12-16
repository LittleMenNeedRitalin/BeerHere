using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace BeerHere.Infrastructure.Operations;

public sealed record LogEntry(DateTimeOffset At, LogLevel Level, string Category, string Message, string? Exception);

/// <summary>Keeps the latest warnings and errors in memory (not on disk, and gone on restart) so the owner can see them in the app.</summary>
public sealed class RecentLogs : ILoggerProvider
{
    public const int Capacity = 100;
    private readonly ConcurrentQueue<LogEntry> entries = new();

    public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);
    public void Dispose() { }

    public IReadOnlyList<LogEntry> Latest(int count = 30) => entries.Reverse().Take(count).ToList();

    internal void Add(LogEntry entry)
    {
        entries.Enqueue(entry);
        while (entries.Count > Capacity) entries.TryDequeue(out _);
    }

    private sealed class Sink(RecentLogs owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var text = Trim(formatter(state, exception), 400);
            var ex = exception is null ? null : Trim(exception.GetType().Name + ": " + exception.Message, 300);
            owner.Add(new LogEntry(DateTimeOffset.UtcNow, logLevel, category, text, ex));
        }

        private static string Trim(string s, int max)
        {
            var line = s.ReplaceLineEndings(" ").Trim();
            return line.Length <= max ? line : line[..max] + "…";
        }
    }
}
