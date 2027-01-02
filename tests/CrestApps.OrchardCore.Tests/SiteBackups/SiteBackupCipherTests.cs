using System.Security.Cryptography;
using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Core.Encryption;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// What is stored is only read again when nobody changed it, and only with the key it was encrypted with.
/// </summary>
public sealed class SiteBackupCipherTests
{
    private const int Chunk = SiteBackupCipher.ChunkSize;
    private const int SealedChunk = SiteBackupCipher.ChunkSize + SiteBackupCipher.TagSize;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Chunk - 1)]
    [InlineData(Chunk)]
    [InlineData(Chunk + 1)]
    [InlineData(Chunk * 3)]
    public async Task Content_OfEverySize_IsReadAsItWasWritten(int size)
    {
        // Arrange
        var content = RandomNumberGenerator.GetBytes(size);
        var cipher = Create();

        // Act
        var stored = await EncryptAsync(cipher, content);
        var read = await DecryptAsync(cipher, stored);

        // Assert
        Assert.Equal(content, read);
        Assert.NotEqual(stored, await EncryptAsync(cipher, content));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(20)]
    [InlineData(SiteBackupCipher.HeaderSize)]
    [InlineData(SiteBackupCipher.HeaderSize + SealedChunk + 5)]
    [InlineData(-1)]
    public async Task AChangedByte_AnywhereInAPart_IsRefused(int position)
    {
        // Arrange
        var cipher = Create();
        var stored = await EncryptAsync(cipher, RandomNumberGenerator.GetBytes(Chunk * 2));
        stored[position < 0 ? stored.Length + position : position] ^= 1;

        // Act & Assert
        await AssertDamagedAsync(cipher, stored);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(SiteBackupCipher.TagSize)]
    [InlineData(SealedChunk)]
    [InlineData(SealedChunk * 2)]
    [InlineData((SealedChunk * 3) + 10)]
    public async Task APartThatIsCutOff_EvenBetweenTwoChunks_IsRefused(int missing)
    {
        // Arrange
        var cipher = Create();
        var stored = await EncryptAsync(cipher, RandomNumberGenerator.GetBytes(Chunk * 3));

        // Act & Assert
        await AssertDamagedAsync(cipher, stored[..^missing]);
    }

    [Fact]
    public async Task ChunksInAnotherOrder_OrAdded_AreRefused()
    {
        // Arrange
        var cipher = Create();
        var stored = await EncryptAsync(cipher, RandomNumberGenerator.GetBytes(Chunk * 3));
        var header = stored[..SiteBackupCipher.HeaderSize];
        var chunks = stored[SiteBackupCipher.HeaderSize..].Chunk(SealedChunk).ToArray();

        // Act & Assert
        await AssertDamagedAsync(cipher, [.. header, .. chunks[1], .. chunks[0], .. chunks[2]]);
        await AssertDamagedAsync(cipher, [.. stored, .. chunks[2]]);
    }

    [Fact]
    public async Task AnOlderKey_ReadsWhatItWrote_AndAnUnknownOneDoesNot()
    {
        // Arrange
        var stored = await EncryptAsync(Create(), [1, 2, 3]);
        var rotated = Create(options =>
        {
            options.EncryptionKey = SiteBackupTestSite.OtherKey;
            options.PreviousEncryptionKeys = [SiteBackupTestSite.Key];
        });

        // Act & Assert
        Assert.Equal([1, 2, 3], await DecryptAsync(rotated, stored));
        await AssertDamagedAsync(Create(options => options.EncryptionKey = SiteBackupTestSite.OtherKey), stored);
        await AssertDamagedAsync(Create(), await EncryptAsync(rotated, [1]));
    }

    [Theory]
    [InlineData(null, SiteBackupErrors.NoKey)]
    [InlineData(" ", SiteBackupErrors.NoKey)]
    [InlineData("a password", SiteBackupErrors.InvalidKey)]
    [InlineData("AAECAwQFBgcICQoLDA0ODw==", SiteBackupErrors.InvalidKey)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", SiteBackupErrors.InvalidKey)]
    public void AKeyThatIsMissingOrTooWeak_IsRefused(string key, string expected)
    {
        // Act
        var cipher = Create(options => options.EncryptionKey = key);

        // Assert
        Assert.Equal(expected, cipher.Error);
        Assert.Equal(expected, Assert.Throws<SiteBackupException>(() => cipher.NameContent("site", "hash", false)).Error);
    }

    [Fact]
    public void TheNameOfContent_DiffersBetweenSites_SoNobodyCanTellThatTwoSitesHaveTheSameFile()
    {
        // Arrange
        var cipher = Create();

        // Act & Assert
        Assert.Equal(cipher.NameContent("one", "hash", false), cipher.NameContent("one", "hash", false));
        Assert.NotEqual(cipher.NameContent("one", "hash", false), cipher.NameContent("two", "hash", false));
        Assert.NotEqual(cipher.NameContent("one", "hash", false), cipher.NameContent("one", "hash", true));
    }

    private static SiteBackupCipher Create(Action<SiteBackupsOptions> configure = null)
    {
        var options = new SiteBackupsOptions { EncryptionKey = SiteBackupTestSite.Key };
        configure?.Invoke(options);

        return new SiteBackupCipher(Options.Create(options));
    }

    private static async Task<byte[]> EncryptAsync(SiteBackupCipher cipher, byte[] content)
    {
        using var output = new MemoryStream();
        await cipher.EncryptAsync(new MemoryStream(content), output, TestContext.Current.CancellationToken);

        return output.ToArray();
    }

    private static async Task<byte[]> DecryptAsync(SiteBackupCipher cipher, byte[] stored)
    {
        await using var content = await cipher.DecryptAsync(new MemoryStream(stored), TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await content.CopyToAsync(output, TestContext.Current.CancellationToken);

        return output.ToArray();
    }

    private static async Task AssertDamagedAsync(SiteBackupCipher cipher, byte[] stored)
        => Assert.Equal(SiteBackupErrors.BackupDamaged, (await Assert.ThrowsAsync<SiteBackupException>(() => DecryptAsync(cipher, stored))).Error);
}
