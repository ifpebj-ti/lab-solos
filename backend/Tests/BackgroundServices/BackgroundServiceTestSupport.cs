using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.Extensions.Logging;

namespace Tests.BackgroundServices;

/// <summary>Logger que guarda apenas nível e EventId, para conferir o ramo sem depender do texto.</summary>
public sealed class EventRecordingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<(LogLevel Level, int EventId)> _entries = new();
    private readonly TaskCompletionSource _firstEntry = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IReadOnlyCollection<(LogLevel Level, int EventId)> Entries => _entries.ToArray();

    public Task FirstEntry => _firstEntry.Task;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        _entries.Enqueue((logLevel, eventId.Id));
        _firstEntry.TrySetResult();
    }
}

public sealed class SyntheticDbException() : DbException("synthetic database failure");

public static class BackgroundFailures
{
    public static Exception Create(string kind) => kind switch
    {
        "db" => new SyntheticDbException(),
        "db-update" => new Microsoft.EntityFrameworkCore.DbUpdateException("synthetic"),
        "io" => new IOException("synthetic"),
        "smtp" => new System.Net.Mail.SmtpException("synthetic"),
        "timeout" => new TimeoutException("synthetic"),
        "invalid-operation" => new InvalidOperationException("synthetic"),
        "argument" => new ArgumentException("synthetic"),
        "format" => new FormatException("synthetic"),
        "crypto" => new System.Security.Cryptography.CryptographicException("synthetic"),
        "json" => new System.Text.Json.JsonException("synthetic"),
        "canceled" => new OperationCanceledException("synthetic"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };
}
