using LabSolos_Server_DotNet8.BackgroundServices;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Tests.BackgroundServices;

public sealed class EmailChangeNoticeBackgroundServiceTests
{
    private const int ProcessingFailureEventId = 1905;

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();

        Assert.Throws<ArgumentNullException>(() =>
            new EmailChangeNoticeBackgroundService(null!, new EventRecordingLogger<EmailChangeNoticeBackgroundService>()));
        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeBackgroundService(scopes, null!));
    }

    [Theory]
    [InlineData("db")]
    [InlineData("db-update")]
    [InlineData("io")]
    [InlineData("smtp")]
    [InlineData("timeout")]
    [InlineData("invalid-operation")]
    [InlineData("argument")]
    [InlineData("format")]
    [InlineData("crypto")]
    [InlineData("canceled")]
    public async Task RecoverableProcessingFailureIsLoggedAndTheLoopStopsCleanlyWhileWaiting(string kind)
    {
        var logger = new EventRecordingLogger<EmailChangeNoticeBackgroundService>();
        using var provider = ProviderFailingWith(() => BackgroundFailures.Create(kind));
        var service = new EmailChangeNoticeBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(), logger);

        await service.StartAsync(CancellationToken.None);
        await logger.FirstEntry.WaitAsync(TimeSpan.FromSeconds(5));
        await service.StopAsync(CancellationToken.None);

        Assert.Equal((LogLevel.Error, ProcessingFailureEventId), Assert.Single(logger.Entries));
        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task CancellationRequestedDuringProcessingEndsTheLoopWithoutLogging()
    {
        using var stopping = new CancellationTokenSource();
        var logger = new EventRecordingLogger<EmailChangeNoticeBackgroundService>();
        using var provider = ProviderFailingWith(() =>
        {
            stopping.Cancel();
            return new OperationCanceledException(stopping.Token);
        });
        var service = new EmailChangeNoticeBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(), logger);

        await service.StartAsync(stopping.Token);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task UnexpectedProcessingFailureEscapesTheLoop()
    {
        var logger = new EventRecordingLogger<EmailChangeNoticeBackgroundService>();
        using var provider = ProviderFailingWith(() => new NotSupportedException("synthetic defect"));
        var service = new EmailChangeNoticeBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(), logger);

        // Hosting.Abstractions 10 executa ExecuteAsync fora de StartAsync; a falha chega pela ExecuteTask.
        var failure = await Record.ExceptionAsync(async () =>
        {
            await service.StartAsync(CancellationToken.None);
            await service.ExecuteTask!;
        });

        Assert.IsType<NotSupportedException>(failure);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task AlreadyCancelledHostDoesNotResolveTheNoticeService()
    {
        var resolved = false;
        using var provider = new ServiceCollection()
            .AddScoped<EmailChangeNoticeService>(_ =>
            {
                resolved = true;
                throw new InvalidOperationException("must not be resolved");
            })
            .BuildServiceProvider();
        var service = new EmailChangeNoticeBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new EventRecordingLogger<EmailChangeNoticeBackgroundService>());

        await service.StartAsync(new CancellationToken(canceled: true));
        var outcome = await Record.ExceptionAsync(() => service.ExecuteTask!);

        Assert.True(outcome is null or OperationCanceledException);
        Assert.True(service.ExecuteTask!.IsCompleted);
        Assert.False(resolved);
    }

    private static ServiceProvider ProviderFailingWith(Func<Exception> failure) => new ServiceCollection()
        .AddScoped<EmailChangeNoticeService>(_ => throw failure())
        .BuildServiceProvider();
}
