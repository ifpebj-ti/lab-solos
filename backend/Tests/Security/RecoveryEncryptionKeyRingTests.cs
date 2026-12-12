using System.Security.Cryptography;
using System.Text;
using LabSolos_Server_DotNet8.Services.Security;

namespace Tests.Security;

public sealed class RecoveryEncryptionKeyRingTests
{
    private const string ActiveKeyId = "recovery-active";
    private static readonly string SecretFilePath = Path.Join(Path.GetTempPath(), "secrets", "recovery-keys.json");
    private static readonly string ValidKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

    [Fact]
    public void RejectsARelativeKeyFilePathBeforeReadingIt()
    {
        var reader = new SecurityTestSecretFileReader(KeyFile(ActiveKeyId, (ActiveKeyId, ValidKey)));

        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(Path.Join("secrets", "recovery-keys.json"), reader));
        Assert.Equal(0, reader.ReadCount);
    }

    [Fact]
    public void RejectsAReaderThatReturnsNoContents()
    {
        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, new SecurityTestSecretFileReader((byte[]?)null)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65_537)]
    public void RejectsEmptyOrOversizedKeyFiles(int length)
    {
        var contents = Enumerable.Repeat((byte)' ', length).ToArray();

        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, new SecurityTestSecretFileReader(contents)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"keys\":{}}")]
    [InlineData("{\"activeKeyId\":7,\"keys\":{}}")]
    [InlineData("{\"activeKeyId\":null,\"keys\":{}}")]
    [InlineData("{\"activeKeyId\":\"recovery-active\"}")]
    [InlineData("{\"activeKeyId\":\"recovery-active\",\"keys\":[]}")]
    public void RejectsDocumentsWithoutTheExpectedShape(string document)
    {
        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, Reader(document)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\\u0001id")]
    public void RejectsInvalidActiveKeyIdentifiers(string activeKeyId)
    {
        var document = $"{{\"activeKeyId\":\"{activeKeyId}\",\"keys\":{{\"{ActiveKeyId}\":\"{ValidKey}\"}}}}";

        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, Reader(document)));
    }

    [Fact]
    public void RejectsAnActiveKeyIdentifierLongerThanTheLimit()
    {
        var longId = new string('k', 129);

        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, Reader(KeyFile(longId, (longId, ValidKey)))));
    }

    [Fact]
    public void AcceptsAnActiveKeyIdentifierAtTheLengthLimit()
    {
        var longestId = new string('k', 128);

        using var keyRing = RecoveryEncryptionKeyRing.Load(
            SecretFilePath,
            Reader(KeyFile(longestId, (longestId, ValidKey))));

        Assert.Equal(longestId, keyRing.ActiveKeyId);
        Assert.Equal(32, keyRing.CopyKey(longestId).Length);
    }

    [Theory]
    [InlineData("{\"activeKeyId\":\"recovery-active\",\"keys\":{\"recovery-active\":\"KEY\",\"\":\"KEY\"}}")]
    [InlineData("{\"activeKeyId\":\"recovery-active\",\"keys\":{\"recovery-active\":\"KEY\",\"bad\\u0002id\":\"KEY\"}}")]
    [InlineData("{\"activeKeyId\":\"recovery-active\",\"keys\":{\"recovery-active\":\"KEY\",\"numeric\":42}}")]
    [InlineData("{\"activeKeyId\":\"recovery-active\",\"keys\":{\"recovery-active\":\"KEY\",\"recovery-active\":\"KEY\"}}")]
    public void RejectsInvalidOrDuplicatedKeyEntriesAfterAValidEntry(string template)
    {
        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, Reader(template.Replace("KEY", ValidKey, StringComparison.Ordinal))));
    }

    [Fact]
    public void RejectsAWrongSizedKeyAfterAValidEntryWithoutKeepingPartialState()
    {
        var shortKey = Convert.ToBase64String(new byte[16]);

        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(
                SecretFilePath,
                Reader(KeyFile(ActiveKeyId, (ActiveKeyId, ValidKey), ("second", shortKey)))));
    }

    [Fact]
    public void RejectsAnEmptyKeyMap()
    {
        Assert.Throws<CryptographicException>(
            () => RecoveryEncryptionKeyRing.Load(SecretFilePath, Reader("{\"activeKeyId\":\"recovery-active\",\"keys\":{}}")));
    }

    [Fact]
    public void CopyKeyReturnsAnIndependentCopyAndRejectsUnknownIdentifiers()
    {
        using var keyRing = RecoveryEncryptionKeyRing.Load(
            SecretFilePath,
            Reader(KeyFile(ActiveKeyId, (ActiveKeyId, ValidKey))));

        var first = keyRing.CopyKey(ActiveKeyId);
        first[0] ^= 0xFF;
        var second = keyRing.CopyKey(ActiveKeyId);

        Assert.NotEqual(first, second);
        Assert.Equal(Convert.FromBase64String(ValidKey), second);
        Assert.Throws<CryptographicException>(() => keyRing.CopyKey("unknown-key"));
        Assert.ThrowsAny<ArgumentException>(() => keyRing.CopyKey(" "));
    }

    [Fact]
    public void DisposedKeyRingRejectsCopiesAndCanBeDisposedAgain()
    {
        using var keyRing = RecoveryEncryptionKeyRing.Load(
            SecretFilePath,
            Reader(KeyFile(ActiveKeyId, (ActiveKeyId, ValidKey))));

        keyRing.Dispose();
        keyRing.Dispose();

        Assert.Throws<ObjectDisposedException>(() => keyRing.CopyKey(ActiveKeyId));
    }

    private static SecurityTestSecretFileReader Reader(string document) =>
        new(Encoding.UTF8.GetBytes(document));

    private static string KeyFile(string activeKeyId, params (string Id, string Key)[] keys)
    {
        var entries = string.Join(",", keys.Select(entry => $"\"{entry.Id}\":\"{entry.Key}\""));
        return $"{{\"activeKeyId\":\"{activeKeyId}\",\"keys\":{{{entries}}}}}";
    }
}
