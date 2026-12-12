using LabSolos_Server_DotNet8.BackgroundServices;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tests.BackgroundServices;

/// <summary>Laço do worker e validação do construtor, sem banco: a falha vem da resolução do repositório.</summary>
public sealed class PasswordRecoveryDeliveryWorkerLoopTests
{
    private const int ProcessingFailureEventId = 1801;

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var options = Options.Create(new AuthenticationProtectionOptions());
        var logger = new EventRecordingLogger<PasswordRecoveryDeliveryWorker>();

        Assert.Throws<ArgumentNullException>(() =>
            new PasswordRecoveryDeliveryWorker(null!, options, TimeProvider.System, logger));
        Assert.Throws<ArgumentNullException>(() =>
            new PasswordRecoveryDeliveryWorker(scopes, null!, TimeProvider.System, logger));
        Assert.Throws<ArgumentNullException>(() =>
            new PasswordRecoveryDeliveryWorker(scopes, options, null!, logger));
        Assert.Throws<ArgumentNullException>(() =>
            new PasswordRecoveryDeliveryWorker(scopes, options, TimeProvider.System, null!));
    }

    [Theory]
    [InlineData("db")]
    [InlineData("db-update")]
    [InlineData("timeout")]
    [InlineData("canceled")]
    [InlineData("crypto")]
    [InlineData("json")]
    public async Task ProcessingFailureIsLoggedAndThePollingLoopKeepsRunningUntilStopped(string kind)
    {
        var logger = new EventRecordingLogger<PasswordRecoveryDeliveryWorker>();
        using var provider = ProviderFailingWith(() => BackgroundFailures.Create(kind));
        var worker = CreateWorker(provider, logger);

        await worker.StartAsync(CancellationToken.None);
        await logger.FirstEntry.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.True(worker.ExecuteTask!.IsCompleted);
        Assert.NotEmpty(logger.Entries);
        Assert.All(logger.Entries, entry => Assert.Equal((LogLevel.Warning, ProcessingFailureEventId), entry));
    }

    [Fact]
    public async Task CancellationDuringProcessingEndsTheLoopWithoutLogging()
    {
        using var stopping = new CancellationTokenSource();
        var logger = new EventRecordingLogger<PasswordRecoveryDeliveryWorker>();
        using var provider = ProviderFailingWith(() =>
        {
            stopping.Cancel();
            return new OperationCanceledException(stopping.Token);
        });
        var worker = CreateWorker(provider, logger);

        await worker.StartAsync(stopping.Token);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task UnexpectedFailureEscapesTheLoop()
    {
        var logger = new EventRecordingLogger<PasswordRecoveryDeliveryWorker>();
        using var provider = ProviderFailingWith(() => new NotSupportedException("synthetic defect"));
        var worker = CreateWorker(provider, logger);

        var failure = await Record.ExceptionAsync(async () =>
        {
            await worker.StartAsync(CancellationToken.None);
            await worker.ExecuteTask!;
        });

        Assert.IsType<NotSupportedException>(failure);
        Assert.Empty(logger.Entries);
    }

    private static PasswordRecoveryDeliveryWorker CreateWorker(
        ServiceProvider provider,
        ILogger<PasswordRecoveryDeliveryWorker> logger) => new(
        provider.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new AuthenticationProtectionOptions()),
        TimeProvider.System,
        logger);

    private static ServiceProvider ProviderFailingWith(Func<Exception> failure) => new ServiceCollection()
        .AddScoped<PasswordRecoveryJobRepository>(_ => throw failure())
        .BuildServiceProvider();
}
