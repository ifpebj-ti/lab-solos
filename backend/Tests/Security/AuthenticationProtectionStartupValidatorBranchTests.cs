using System.Security;
using System.Security.Cryptography;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class AuthenticationProtectionStartupValidatorBranchTests(PostgreSqlContainerFixture database)
{
    private const string ProductionHashPath = "/run/secrets/synthetic-throttle-key";
    private static readonly byte[] SyntheticRecoveryKey = Enumerable.Repeat((byte)7, 32).ToArray();

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        var scopes = Mock.Of<IServiceScopeFactory>();
        var options = Options.Create(new AuthenticationProtectionOptions());
        var environment = Environment("Production");
        var files = Mock.Of<ISecretFileReader>();

        Assert.Throws<ArgumentNullException>(() => new AuthenticationProtectionStartupValidator(null!, options, environment, files));
        Assert.Throws<ArgumentNullException>(() => new AuthenticationProtectionStartupValidator(scopes, null!, environment, files));
        Assert.Throws<ArgumentNullException>(() => new AuthenticationProtectionStartupValidator(scopes, options, null!, files));
        Assert.Throws<ArgumentNullException>(() => new AuthenticationProtectionStartupValidator(scopes, options, environment, null!));
    }

    [Fact]
    public async Task IntegrationPolicyWithoutOptionalSectionsStillRequiresADatabaseConnection()
    {
        var options = new AuthenticationProtectionOptions
        {
            Login = null!,
            RecoveryRequest = null!,
            RecoveryCode = null!,
            Delivery = null!,
            ForwardedHeaders = null!,
            Cors = null!
        };
        var files = new Mock<ISecretFileReader>(MockBehavior.Strict);
        await using var provider = Services(contextOptions => contextOptions.UseNpgsql());
        await using var validator = new AuthenticationProtectionStartupValidator(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(options),
            Environment("IntegrationTesting"),
            files.Object);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => validator.StartAsync(CancellationToken.None));

        Assert.Contains("could not connect", exception.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> UnavailableSecretFailures => new()
    {
        "io",
        "access",
        "argument",
        "not-supported",
        "security"
    };

    [Theory]
    [MemberData(nameof(UnavailableSecretFailures))]
    public async Task SecretFilesThatBecomeUnavailableAreReportedWithoutTheirPath(string failure)
    {
        var files = new Mock<ISecretFileReader>();
        files.Setup(reader => reader.ReadAllBytes(It.IsAny<string>())).Throws(failure switch
        {
            "io" => new IOException("synthetic io failure"),
            "access" => new UnauthorizedAccessException("synthetic access failure"),
            "argument" => new ArgumentException("synthetic argument failure"),
            "not-supported" => new NotSupportedException("synthetic unsupported path"),
            _ => new SecurityException("synthetic security failure")
        });
        await using var provider = Services(contextOptions => contextOptions.UseNpgsql());
        await using var validator = CreateValidator(provider, "Production", files.Object, ProductionOptions());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => validator.StartAsync(CancellationToken.None));

        Assert.Contains("secret files became unavailable", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ProductionHashPath, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnexpectedSecretReaderFailuresArePropagated()
    {
        var files = new Mock<ISecretFileReader>();
        files.Setup(reader => reader.ReadAllBytes(It.IsAny<string>()))
            .Throws(new InvalidCastException("synthetic reader defect"));
        await using var provider = Services(contextOptions => contextOptions.UseNpgsql());
        await using var validator = CreateValidator(provider, "Production", files.Object, ProductionOptions());

        await Assert.ThrowsAsync<InvalidCastException>(() => validator.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IntegrationEnvironmentReadsConfiguredSecretFilesInsteadOfSyntheticKeys()
    {
        var files = new Mock<ISecretFileReader>();
        files.Setup(reader => reader.ReadAllBytes(It.IsAny<string>()))
            .Returns(() => Enumerable.Repeat((byte)3, 32).ToArray());
        await using var provider = Services(contextOptions => contextOptions.UseNpgsql());
        await using var validator = CreateValidator(provider, "IntegrationTesting", files.Object, ProductionOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() => validator.StartAsync(CancellationToken.None));

        files.Verify(reader => reader.ReadAllBytes(ProductionHashPath), Times.Once);
        files.Verify(reader => reader.ReadAllBytes("/run/secrets/synthetic-recovery-keys"), Times.Once);
    }

    [Fact]
    public async Task IntegrationPolicyStartsOnceAgainstAMigratedDatabaseAndStopsCleanly()
    {
        await SecurityDatabase.EnsureMigratedAsync(database);
        await using var provider = Services(contextOptions => contextOptions.UseNpgsql(database.ConnectionString));
        var validator = CreateValidator(
            provider,
            "IntegrationTesting",
            new Mock<ISecretFileReader>(MockBehavior.Strict).Object,
            new AuthenticationProtectionOptions());
        try
        {
            await validator.StartAsync(CancellationToken.None);
            await validator.StartAsync(CancellationToken.None);

            var markers = await SecurityDatabase.ScalarAsync(database,
                "SELECT COUNT(*) FROM \"AuthenticationProtectionCapacity\" WHERE \"Scope\" LIKE 'policy:%';");
            Assert.Equal(1L, markers);
        }
        finally
        {
            await validator.StopAsync(CancellationToken.None);
            await validator.DisposeAsync();
        }
    }

    private static AuthenticationProtectionStartupValidator CreateValidator(
        ServiceProvider provider,
        string environmentName,
        ISecretFileReader files,
        AuthenticationProtectionOptions options) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), Environment(environmentName), files);

    private static AuthenticationProtectionOptions ProductionOptions() => new()
    {
        KeyHashSecretFile = ProductionHashPath,
        RecoveryEncryptionKeysFile = "/run/secrets/synthetic-recovery-keys"
    };

    private static ServiceProvider Services(Action<DbContextOptionsBuilder> configure)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(configure);
        services.AddSingleton<IRecoveryEncryptionKeyProvider>(new FixedKeyProvider());
        return services.BuildServiceProvider();
    }

    private static IHostEnvironment Environment(string name) =>
        Mock.Of<IHostEnvironment>(environment => environment.EnvironmentName == name);

    private sealed class FixedKeyProvider : IRecoveryEncryptionKeyProvider
    {
        public string ActiveKeyId => "synthetic-active";

        public byte[] CopyKey(string keyId) => keyId == ActiveKeyId
            ? SyntheticRecoveryKey.ToArray()
            : throw new CryptographicException("unknown synthetic key");
    }
}
