using LabSolos_Server_DotNet8.BackgroundServices;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tests.BackgroundServices;

/// <summary>
/// Laço periódico da limpeza de buckets: cada tique abre um escopo próprio e a parada encerra o laço
/// sem resolver a limpeza. A limpeza em si é coberta pelos testes PostgreSQL de throttling.
/// </summary>
public sealed class AuthenticationThrottleCleanupWorkerTests
{
    [Fact]
    public async Task EachTickResolvesTheCleanupInItsOwnScope()
    {
        var resolved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var provider = new ServiceCollection()
            .AddScoped<PostgresAuthenticationThrottle>(_ =>
            {
                resolved.TrySetResult();
                throw new InvalidOperationException("synthetic cleanup failure");
            })
            .BuildServiceProvider();
        var worker = new AuthenticationThrottleCleanupWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuthenticationProtectionOptions { CleanupIntervalSeconds = 1 }));

        await worker.StartAsync(CancellationToken.None);
        await resolved.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var failure = await Record.ExceptionAsync(() => worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.IsType<InvalidOperationException>(failure);
    }

    [Fact]
    public async Task StoppingBeforeTheFirstTickNeverResolvesTheCleanup()
    {
        var resolved = false;
        using var provider = new ServiceCollection()
            .AddScoped<PostgresAuthenticationThrottle>(_ =>
            {
                resolved = true;
                throw new InvalidOperationException("must not be resolved");
            })
            .BuildServiceProvider();
        var worker = new AuthenticationThrottleCleanupWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuthenticationProtectionOptions { CleanupIntervalSeconds = 3600 }));

        await worker.StartAsync(CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);
        var outcome = await Record.ExceptionAsync(() => worker.ExecuteTask!);

        Assert.True(outcome is null or OperationCanceledException);
        Assert.False(resolved);
    }
}
