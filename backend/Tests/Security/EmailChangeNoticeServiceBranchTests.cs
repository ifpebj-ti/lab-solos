using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class EmailChangeNoticeServiceBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private const string KeyId = "notice-key";
    private static readonly byte[] Key = Enumerable.Range(10, 32).Select(value => (byte)value).ToArray();
    private readonly RecoveryPayloadProtector _protector = new(new NoticeKeyProvider());
    private readonly SteppingTimeProvider _clock = new(SecurityScenario.Instant);

    public async Task InitializeAsync()
    {
        await SecurityDatabase.EnsureMigratedAsync(database);
        await SecurityDatabase.ExecuteAsync(database, "DELETE FROM \"EmailChangeNoticeJobs\";");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        using var context = SecurityDatabase.CreateUnreachableContext();
        var email = Mock.Of<IEmailService>();
        var logger = NullLogger<EmailChangeNoticeService>.Instance;

        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeService(null!, _protector, email, _clock, logger));
        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeService(context, null!, email, _clock, logger));
        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeService(context, _protector, null!, _clock, logger));
        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeService(context, _protector, email, null!, logger));
        Assert.Throws<ArgumentNullException>(() => new EmailChangeNoticeService(context, _protector, email, _clock, null!));
    }

    [Fact]
    public async Task PurgesRetainedRecordsAndExpiresOverdueJobsWithoutSending()
    {
        var now = SecurityScenario.Instant;
        var purged = await AddJobAsync("purged@example.test", job =>
        {
            job.CreatedAt = now.AddDays(-40);
            job.DeadlineAt = now.AddDays(-39);
            job.RetainUntil = now;
            job.Status = EmailChangeNoticeStatus.Delivered;
        });
        var overdue = await AddJobAsync("overdue@example.test", job =>
        {
            job.CreatedAt = now.AddHours(-2);
            job.DeadlineAt = now;
        });
        var email = new Mock<IEmailService>(MockBehavior.Strict);
        var logger = new CountingLogger();

        var processed = await ProcessAsync(email.Object, logger);

        Assert.Equal(0, processed);
        Assert.Null(await FindAsync(purged));
        var expired = await FindAsync(overdue);
        Assert.Equal(EmailChangeNoticeStatus.Failed, expired!.Status);
        Assert.Equal("delivery_deadline_expired", expired.LastFailureCode);
        Assert.Contains(1901, logger.EventIds);
        Assert.Contains(1902, logger.EventIds);
    }

    [Fact]
    public async Task UnusableJobsBecomeTerminalWithSanitizedFailureCodes()
    {
        var exhausted = await AddJobAsync("exhausted@example.test", job => job.Attempts = 3);
        var tampered = await AddJobAsync("tampered@example.test", job => job.PayloadTag = new byte[16]);
        var undecodable = await AddJobAsync([0xFF, 0xFE, 0xFD]);
        var invalidAddresses = new List<Guid>();
        foreach (var address in new[]
                 {
                     " ",
                     new string('a', 250) + "@example.test",
                     "control\u0001@example.test",
                     "not-an-email",
                     "Display Name <display@example.test>"
                 })
        {
            invalidAddresses.Add(await AddJobAsync(address));
        }

        var email = new Mock<IEmailService>(MockBehavior.Strict);
        var logger = new CountingLogger();

        var processed = await ProcessAsync(email.Object, logger);

        Assert.Equal(8, processed);
        Assert.Equal("delivery_attempts_exhausted", (await FindAsync(exhausted))!.LastFailureCode);
        Assert.Equal("notice_payload_unavailable", (await FindAsync(tampered))!.LastFailureCode);
        Assert.Equal("notice_payload_unavailable", (await FindAsync(undecodable))!.LastFailureCode);
        foreach (var id in invalidAddresses)
        {
            var job = await FindAsync(id);
            Assert.Equal(EmailChangeNoticeStatus.Failed, job!.Status);
            Assert.Equal("notice_recipient_invalid", job.LastFailureCode);
            Assert.Empty(job.PayloadCiphertext);
        }

        Assert.Equal(8, logger.EventIds.Count(id => id == 1904));
    }

    [Fact]
    public async Task DeadlineReachedDuringProcessingIsTerminal()
    {
        var id = await AddJobAsync("deadline@example.test", job => job.DeadlineAt = SecurityScenario.Instant.AddSeconds(1));
        _clock.StepAfterFirstRead = TimeSpan.FromSeconds(2);

        await ProcessAsync(new Mock<IEmailService>(MockBehavior.Strict).Object);

        Assert.Equal("delivery_deadline_expired", (await FindAsync(id))!.LastFailureCode);
    }

    [Fact]
    public async Task JobWhoseLeaseCannotCoverTheSendTimeoutIsLeftForLaterReclamation()
    {
        var id = await AddJobAsync("short-lease@example.test");
        _clock.StepAfterFirstRead = TimeSpan.FromSeconds(50);

        await ProcessAsync(new Mock<IEmailService>(MockBehavior.Strict).Object);

        var job = await FindAsync(id);
        Assert.Equal(EmailChangeNoticeStatus.Processing, job!.Status);
        Assert.Equal(0, job.Attempts);
    }

    [Fact]
    public async Task DeliversNoticesForBothRecipientsUsingAnAlreadyOpenConnection()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var previous = await AddJobAsync("previous@example.test", job =>
        {
            job.UserId = user.Id;
            job.Recipient = EmailChangeNoticeRecipient.PreviousAddress;
        });
        var next = await AddJobAsync("next@example.test", job => job.Recipient = EmailChangeNoticeRecipient.NewAddress);
        var retried = await AddJobAsync("retry-open@example.test");
        var invalid = await AddJobAsync("not-an-email");
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                "retry-open@example.test", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmtpException("synthetic smtp failure"));

        await using var context = SecurityDatabase.CreateContext(database);
        await context.Database.OpenConnectionAsync();
        var processed = await CreateService(context, email.Object).ProcessPendingAsync();

        Assert.Equal(4, processed);
        Assert.Equal(EmailChangeNoticeStatus.Delivered, (await FindAsync(previous))!.Status);
        Assert.Equal(EmailChangeNoticeStatus.Delivered, (await FindAsync(next))!.Status);
        Assert.Equal(EmailChangeNoticeStatus.Pending, (await FindAsync(retried))!.Status);
        Assert.Equal("notice_recipient_invalid", (await FindAsync(invalid))!.LastFailureCode);
        email.Verify(service => service.EnviarEmailAsync(
            "previous@example.test", It.Is<string>(subject => subject.Contains("Aviso", StringComparison.Ordinal)),
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(service => service.EnviarEmailAsync(
            "next@example.test", It.Is<string>(subject => subject.Contains("Confirmação", StringComparison.Ordinal)),
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(0, 3600, EmailChangeNoticeStatus.Pending, 1)]
    [InlineData(1, 3600, EmailChangeNoticeStatus.Pending, 2)]
    [InlineData(2, 3600, EmailChangeNoticeStatus.Failed, 3)]
    [InlineData(0, 20, EmailChangeNoticeStatus.Failed, 1)]
    public async Task SendFailuresAreRetriedUntilTheAttemptOrDeadlineLimit(
        int previousAttempts,
        int deadlineSeconds,
        EmailChangeNoticeStatus expectedStatus,
        int expectedAttempts)
    {
        var id = await AddJobAsync("failing@example.test", job =>
        {
            job.Attempts = previousAttempts;
            job.DeadlineAt = SecurityScenario.Instant.AddSeconds(deadlineSeconds);
        });
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("synthetic transport failure"));
        var logger = new CountingLogger();

        await ProcessAsync(email.Object, logger);

        var job = await FindAsync(id);
        Assert.Equal(expectedStatus, job!.Status);
        Assert.Equal(expectedAttempts, job.Attempts);
        Assert.Equal("delivery_failed", job.LastFailureCode);
        Assert.Contains(expectedStatus == EmailChangeNoticeStatus.Failed ? 1904 : 1903, logger.EventIds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task FailureAfterTheLeaseWasLostDoesNotOverwriteTheNewOwner(int previousAttempts)
    {
        var id = await AddJobAsync("stolen@example.test", job => job.Attempts = previousAttempts);
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"EmailChangeNoticeJobs\" SET \"LeaseId\" = gen_random_uuid() WHERE \"Id\" = '{id}';");
                throw new TimeoutException("synthetic send timeout");
            });
        var logger = new CountingLogger();

        await ProcessAsync(email.Object, logger);

        var job = await FindAsync(id);
        Assert.Equal(EmailChangeNoticeStatus.Processing, job!.Status);
        Assert.Equal(previousAttempts, job.Attempts);
        Assert.DoesNotContain(1903, logger.EventIds);
        Assert.DoesNotContain(1904, logger.EventIds);
    }

    [Fact]
    public async Task UnexpectedDependencyFailureIsLoggedAndTheBatchContinues()
    {
        var first = await AddJobAsync("crypto-failure@example.test");
        var second = await AddJobAsync("delivered-after@example.test", job => job.NextAttemptAt = SecurityScenario.Instant.AddSeconds(-1));
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                "crypto-failure@example.test", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CryptographicException("synthetic provider failure"));
        var logger = new CountingLogger();

        var processed = await ProcessAsync(email.Object, logger);

        Assert.Equal(2, processed);
        Assert.Contains(1906, logger.EventIds);
        Assert.Equal(EmailChangeNoticeStatus.Processing, (await FindAsync(first))!.Status);
        Assert.Equal(EmailChangeNoticeStatus.Delivered, (await FindAsync(second))!.Status);
    }

    [Fact]
    public async Task InternalSendCancellationIsTreatedAsADeliveryFailure()
    {
        var id = await AddJobAsync("internal-cancel@example.test");
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException("synthetic send timeout"));

        await ProcessAsync(email.Object);

        Assert.Equal(EmailChangeNoticeStatus.Pending, (await FindAsync(id))!.Status);
    }

    [Fact]
    public async Task CallerCancellationDuringSendIsPropagated()
    {
        await AddJobAsync("caller-cancel@example.test");
        using var cancellation = new CancellationTokenSource();
        var email = new Mock<IEmailService>();
        email.Setup(service => service.EnviarEmailAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                cancellation.Cancel();
                return Task.FromException(new OperationCanceledException(cancellation.Token));
            });
        await using var context = SecurityDatabase.CreateContext(database);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateService(context, email.Object).ProcessPendingAsync(cancellation.Token));
    }

    private async Task<int> ProcessAsync(IEmailService email, ILogger<EmailChangeNoticeService>? logger = null)
    {
        await using var context = SecurityDatabase.CreateContext(database);
        return await CreateService(context, email, logger).ProcessPendingAsync();
    }

    private EmailChangeNoticeService CreateService(
        AppDbContext context,
        IEmailService email,
        ILogger<EmailChangeNoticeService>? logger = null) =>
        new(context, _protector, email, _clock, logger ?? NullLogger<EmailChangeNoticeService>.Instance);

    private Task<Guid> AddJobAsync(string address, Action<EmailChangeNoticeJob>? configure = null) =>
        AddJobAsync(Encoding.UTF8.GetBytes(address), configure);

    private async Task<Guid> AddJobAsync(byte[] plaintext, Action<EmailChangeNoticeJob>? configure = null)
    {
        var now = SecurityScenario.Instant;
        var id = Guid.NewGuid();
        var payload = _protector.Protect(id, RecoveryPayloadPurpose.EmailChangeNotice, plaintext);
        var job = new EmailChangeNoticeJob
        {
            Id = id,
            OperationId = Guid.NewGuid(),
            Recipient = EmailChangeNoticeRecipient.PreviousAddress,
            RecipientKeyHash = SHA256.HashData(id.ToByteArray()),
            PayloadCiphertext = payload.Ciphertext,
            PayloadNonce = payload.Nonce,
            PayloadTag = payload.Tag,
            EncryptionKeyId = payload.EncryptionKeyId,
            CreatedAt = now.AddMinutes(-1),
            DeadlineAt = now.AddHours(1),
            RetainUntil = now.AddDays(30),
            NextAttemptAt = now,
            Status = EmailChangeNoticeStatus.Pending
        };
        configure?.Invoke(job);
        await using var context = SecurityDatabase.CreateContext(database);
        context.EmailChangeNoticeJobs.Add(job);
        await context.SaveChangesAsync();
        return id;
    }

    private async Task<EmailChangeNoticeJob?> FindAsync(Guid id)
    {
        await using var context = SecurityDatabase.CreateContext(database);
        return await context.EmailChangeNoticeJobs.AsNoTracking().SingleOrDefaultAsync(job => job.Id == id);
    }

    private sealed class NoticeKeyProvider : IRecoveryEncryptionKeyProvider
    {
        public string ActiveKeyId => KeyId;

        public byte[] CopyKey(string keyId) => keyId == KeyId
            ? Key.ToArray()
            : throw new CryptographicException("unknown synthetic key");
    }

    /// <summary>Relógio que avança depois da primeira leitura, simulando tempo gasto entre reserva e envio.</summary>
    private sealed class SteppingTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private int _reads;

        public TimeSpan StepAfterFirstRead { get; set; }

        public override DateTimeOffset GetUtcNow() =>
            Interlocked.Increment(ref _reads) == 1 ? start : start.Add(StepAfterFirstRead);
    }

    private sealed class CountingLogger : ILogger<EmailChangeNoticeService>
    {
        private readonly List<int> _eventIds = [];

        public IReadOnlyList<int> EventIds
        {
            get
            {
                lock (_eventIds)
                {
                    return _eventIds.ToArray();
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (_eventIds)
            {
                _eventIds.Add(eventId.Id);
            }
        }
    }
}
