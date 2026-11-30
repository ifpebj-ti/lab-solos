using System.Text;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.Options;

namespace Tests.Security;

public sealed class AuthenticationProtectionOptionsTests
{
    private static readonly string HashSecretPath = Path.Join(Path.GetTempPath(), "authentication-key-hash");
    private static readonly string EncryptionKeysPath = Path.Join(Path.GetTempPath(), "recovery-keys.json");

    [Fact]
    public void DefaultsMatchApprovedInitialLimits()
    {
        var options = new AuthenticationProtectionOptions();

        Assert.Equal(5, options.Login.AccountFailures);
        Assert.Equal(30, options.Login.IpFailures);
        Assert.Equal(900, options.Login.WindowSeconds);
        Assert.Equal(3, options.RecoveryRequest.RecipientRequests);
        Assert.Equal(20, options.RecoveryRequest.IpRequests);
        Assert.Equal(3600, options.RecoveryRequest.WindowSeconds);
        Assert.Equal(60, options.RecoveryRequest.CooldownSeconds);
        Assert.Equal(5, options.RecoveryCode.RecipientFailures);
        Assert.Equal(30, options.RecoveryCode.IpFailures);
        Assert.Equal(900, options.RecoveryCode.WindowSeconds);
        Assert.Equal(10_000, options.MaxBucketsPerScope);
        Assert.Equal(5_000, options.MaxActiveRecoveryJobs);
        Assert.Equal(30, options.CleanupIntervalSeconds);
        Assert.Equal(100, options.CleanupBatchSize);
        Assert.Equal(2, options.LockTimeoutSeconds);
        Assert.Equal(5, options.OperationTimeoutSeconds);
        Assert.Equal(3, options.Delivery.MaxAttempts);
        Assert.Equal(60, options.Delivery.LeaseSeconds);
        Assert.Equal(15, options.Delivery.SendTimeoutSeconds);
        Assert.Equal(900, options.Delivery.RequestMaxAgeSeconds);
        Assert.Equal(1, options.Delivery.PollSeconds);
        Assert.Equal(1, options.ForwardedHeaders.ForwardLimit);
    }

    [Fact]
    public void ValidateAcceptsValidConfigurationAndSecretFiles()
    {
        var options = ValidOptions();
        options.Cors.DevelopmentOrigins = ["http://localhost:5173", "https://app.example.invalid"];

        var result = Validate(options, ValidFiles());

        Assert.True(result.Succeeded, string.Join(" ", result.Failures ?? Array.Empty<string>()));
    }

    [Fact]
    public void ValidateRejectsLimitsOutsideDocumentedBounds()
    {
        var options = ValidOptions();
        options.Login.AccountFailures = 0;
        options.MaxBucketsPerScope = 100_001;
        options.Delivery.MaxAttempts = 4;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        var failures = result.Failures ?? Array.Empty<string>();
        Assert.Contains(failures, message => message.Contains("Login", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("MaxBucketsPerScope", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("Delivery", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateAcceptsMaximumSupportedConfigurationLimits()
    {
        var options = ValidOptions();
        options.Login.WindowSeconds = 86_400;
        options.RecoveryRequest.WindowSeconds = 86_400;
        options.RecoveryCode.WindowSeconds = 86_400;
        options.MaxBucketsPerScope = 100_000;
        options.MaxActiveRecoveryJobs = 10_000;
        options.Delivery.MaxAttempts = 3;
        options.Delivery.RequestMaxAgeSeconds = 900;

        var result = Validate(options, ValidFiles());

        Assert.True(result.Succeeded, string.Join(" ", result.Failures ?? Array.Empty<string>()));
    }

    [Fact]
    public void ValidateRejectsZeroForBoundedPositiveSettings()
    {
        var options = ValidOptions();
        options.MaxBucketsPerScope = 0;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("MaxBucketsPerScope", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsRecoveryRequestCooldownLongerThanItsWindow()
    {
        var options = ValidOptions();
        options.RecoveryRequest.WindowSeconds = 120;
        options.RecoveryRequest.CooldownSeconds = 121;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("RecoveryRequest.CooldownSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsLockTimeoutEqualToOperationTimeout()
    {
        var options = ValidOptions();
        options.LockTimeoutSeconds = 5;
        options.OperationTimeoutSeconds = 5;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("LockTimeoutSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsDeliveryLeaseEqualToSendTimeout()
    {
        var options = ValidOptions();
        options.Delivery.LeaseSeconds = 15;
        options.Delivery.SendTimeoutSeconds = 15;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("Delivery.LeaseSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsForwardLimitOtherThanOne()
    {
        var options = ValidOptions();
        options.ForwardedHeaders.ForwardLimit = 2;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("ForwardedHeaders.ForwardLimit", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("unauthorized-access")]
    [InlineData("argument")]
    [InlineData("not-supported")]
    [InlineData("security")]
    public void ValidateConvertsExpectedSecretFileReaderFailuresToGenericValidationErrors(string exceptionType)
    {
        var result = Validate(ValidOptions(), new ThrowingSecretFileReader(exceptionType));

        Assert.False(result.Succeeded);
        var failures = result.Failures ?? Array.Empty<string>();
        Assert.Contains(failures, message =>
            message.Contains("KeyHashSecretFile could not be read or is invalid", StringComparison.Ordinal));
        Assert.Contains(failures, message =>
            message.Contains("RecoveryEncryptionKeysFile could not be read or is invalid", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidatePropagatesUnexpectedSecretFileReaderFailures()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Validate(ValidOptions(), new ThrowingSecretFileReader("unexpected")));

        Assert.Equal("Unexpected reader failure.", exception.Message);
    }

    [Fact]
    public void ValidateRejectsInvalidSecretFilesWithoutEchoingSecrets()
    {
        const string privateValue = "secret-value-that-must-not-appear-in-errors";
        var files = ValidFiles();
        files.Set(HashSecretPath, Encoding.UTF8.GetBytes(privateValue));
        files.Set(EncryptionKeysPath, Encoding.UTF8.GetBytes("{\"activeKeyId\":\"missing\",\"keys\":{\"old\":\"not-base64\"}}"));

        var result = Validate(ValidOptions(), files);

        Assert.False(result.Succeeded);
        var publicErrors = string.Join(" ", result.Failures ?? Array.Empty<string>());
        Assert.DoesNotContain(privateValue, publicErrors, StringComparison.Ordinal);
        Assert.DoesNotContain("not-base64", publicErrors, StringComparison.Ordinal);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message => message.Contains("RecoveryEncryptionKeysFile", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsHashSecretsShorterThanThirtyTwoBytes()
    {
        var files = ValidFiles();
        files.Set(HashSecretPath, new byte[31]);

        var result = Validate(ValidOptions(), files);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message => message.Contains("KeyHashSecretFile", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsNonAbsoluteSecretPathsAndUntrustedProxyConfiguration()
    {
        var options = ValidOptions();
        options.KeyHashSecretFile = "relative-key-file";
        options.ForwardedHeaders.KnownProxies = ["0.0.0.0/0"];

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        var failures = result.Failures ?? Array.Empty<string>();
        Assert.Contains(failures, message => message.Contains("KeyHashSecretFile", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("KnownProxies", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsWildcardNullAndNonOriginCorsEntries()
    {
        var options = ValidOptions();
        options.Cors.DevelopmentOrigins = ["*", "null", "https://client.example.invalid/path"];

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message => message.Contains("DevelopmentOrigins", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateRejectsMissingNestedProtectionConfiguration()
    {
        var options = ValidOptions();
        options.Login = null!;
        options.RecoveryRequest = null!;
        options.RecoveryCode = null!;
        options.Delivery = null!;
        options.ForwardedHeaders = null!;
        options.Cors = null!;

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        var failures = result.Failures ?? Array.Empty<string>();
        Assert.Contains(failures, message => message.Contains("Login options", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("RecoveryRequest options", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("RecoveryCode options", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("Delivery options", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("ForwardedHeaders.KnownProxies", StringComparison.Ordinal));
        Assert.Contains(failures, message => message.Contains("Cors.DevelopmentOrigins", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateReportsUnavailableSecretFilesWithoutExposingTheirPaths()
    {
        var options = ValidOptions();
        var result = Validate(options, new FakeSecretFileReader());

        Assert.False(result.Succeeded);
        var failures = string.Join(" ", result.Failures ?? Array.Empty<string>());
        Assert.Contains("KeyHashSecretFile could not be read", failures, StringComparison.Ordinal);
        Assert.Contains("RecoveryEncryptionKeysFile could not be read", failures, StringComparison.Ordinal);
        Assert.DoesNotContain(HashSecretPath, failures, StringComparison.Ordinal);
        Assert.DoesNotContain(EncryptionKeysPath, failures, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"activeKeyId\":\"missing\",\"keys\":{\"old\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=\"}}")]
    [InlineData("{\"activeKeyId\":\"key-1\",\"keys\":{}}")]
    public void ValidateRejectsMalformedOrInactiveRecoveryKeyRings(string json)
    {
        var files = ValidFiles();
        files.Set(EncryptionKeysPath, Encoding.UTF8.GetBytes(json));

        var result = Validate(ValidOptions(), files);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("RecoveryEncryptionKeysFile", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/path")]
    [InlineData("ftp://example.invalid")]
    [InlineData("https://user:secret@example.invalid")]
    [InlineData("https://example.invalid?query=1")]
    [InlineData("https://example.invalid#fragment")]
    [InlineData("https://example.invalid/path")]
    public void ValidateRejectsOriginsOutsideAnExactHttpAuthority(string origin)
    {
        var options = ValidOptions();
        options.Cors.DevelopmentOrigins = [origin];

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("DevelopmentOrigins", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-ip")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("127.0.0.1/32")]
    public void ValidateRejectsProxyEntriesThatAreNotExactAddresses(string proxy)
    {
        var options = ValidOptions();
        options.ForwardedHeaders.KnownProxies = [proxy];

        var result = Validate(options, ValidFiles());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures ?? Array.Empty<string>(), message =>
            message.Contains("KnownProxies entries", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateAcceptsCanonicalIpv6ProxyAndOrigin()
    {
        var options = ValidOptions();
        options.ForwardedHeaders.KnownProxies = ["2001:db8::1"];
        options.Cors.DevelopmentOrigins = ["https://client.example.invalid"];

        var result = Validate(options, ValidFiles());

        Assert.True(result.Succeeded, string.Join(" ", result.Failures ?? Array.Empty<string>()));
    }

    private static AuthenticationProtectionOptions ValidOptions() => new()
    {
        KeyHashSecretFile = HashSecretPath,
        RecoveryEncryptionKeysFile = EncryptionKeysPath,
        ForwardedHeaders = { KnownProxies = ["127.0.0.1"] }
    };

    private static AuthenticationProtectionOptionsValidator Validator(ISecretFileReader files) => new(files);

    private static ValidateOptionsResult Validate(AuthenticationProtectionOptions options, ISecretFileReader files) =>
        Validator(files).Validate(Options.DefaultName, options);

    private static FakeSecretFileReader ValidFiles()
    {
        var files = new FakeSecretFileReader();
        files.Set(HashSecretPath, Enumerable.Range(0, 32).Select(value => (byte)value).ToArray());
        files.Set(
            EncryptionKeysPath,
            Encoding.UTF8.GetBytes("{\"activeKeyId\":\"key-1\",\"keys\":{\"key-1\":\"" + Convert.ToBase64String(new byte[32]) + "\"}}"));
        return files;
    }

    private sealed class FakeSecretFileReader : ISecretFileReader
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

        public byte[] ReadAllBytes(string path) =>
            _files.TryGetValue(path, out var value)
                ? value.ToArray()
                : throw new FileNotFoundException();

        public void Set(string path, byte[] value) => _files[path] = value.ToArray();
    }

    private static Exception CreateSecretReadException(string exceptionType) => exceptionType switch
    {
        "unauthorized-access" => new UnauthorizedAccessException("Expected secret read failure."),
        "argument" => new ArgumentException("Expected secret read failure."),
        "not-supported" => new NotSupportedException("Expected secret read failure."),
        "security" => new System.Security.SecurityException("Expected secret read failure."),
        "unexpected" => new InvalidOperationException("Unexpected reader failure."),
        _ => throw new ArgumentOutOfRangeException(nameof(exceptionType), exceptionType, null)
    };

    private sealed class ThrowingSecretFileReader(string exceptionType) : ISecretFileReader
    {
        public byte[] ReadAllBytes(string path) => throw CreateSecretReadException(exceptionType);
    }
}
