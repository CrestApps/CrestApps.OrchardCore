using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.SiteBackups.Core.Encryption;

/// <summary>
/// Encrypts the parts of backups and reads them back. A part is cut into chunks that are numbered and sealed with
/// AES-256-GCM, and the last one is marked, so a part that is changed, reordered or cut off is refused.
/// </summary>
public sealed class SiteBackupCipher
{
    internal const int ChunkSize = 64 * 1024;
    internal const int TagSize = 16;
    internal const int NonceSize = 12;
    internal const int SaltSize = 32;
    internal const int HeaderSize = 5 + SiteBackupKey.IdSize + SaltSize;

    private static readonly byte[] _magic = [(byte)'C', (byte)'A', (byte)'S', (byte)'B', 1];

    private readonly SiteBackupKey _current;
    private readonly List<SiteBackupKey> _keys = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupCipher"/> class.
    /// </summary>
    /// <param name="options">The host's configuration.</param>
    public SiteBackupCipher(IOptions<SiteBackupsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Value.EncryptionKey))
        {
            Error = SiteBackupErrors.NoKey;
        }
        else if (SiteBackupKey.TryParse(options.Value.EncryptionKey, out var current))
        {
            _current = current;
            _keys.Add(current);
        }
        else
        {
            Error = SiteBackupErrors.InvalidKey;
        }

        foreach (var value in options.Value.PreviousEncryptionKeys ?? [])
        {
            if (SiteBackupKey.TryParse(value, out var previous))
            {
                _keys.Add(previous);
            }
            else
            {
                Error ??= SiteBackupErrors.InvalidKey;
            }
        }
    }

    /// <summary>
    /// Gets why nothing can be encrypted, as one of <see cref="SiteBackupErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; }

    /// <summary>
    /// Names content of a site by what it is, so the same content is stored once.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="contentHash">The SHA-256 of the content, in hexadecimal.</param>
    /// <param name="isCompressed">Whether it is stored compressed, which makes it another part.</param>
    /// <returns>The name. It changes with the key, so a new key is used for all content from the next backup on.</returns>
    public string NameContent(string siteId, string contentHash, bool isCompressed)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteId);
        ArgumentException.ThrowIfNullOrEmpty(contentHash);

        return GetCurrentKey().NameContent(siteId, contentHash, isCompressed);
    }

    /// <summary>
    /// Encrypts a part.
    /// </summary>
    /// <param name="input">The content.</param>
    /// <param name="output">Where the encrypted part is written.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when all of it is written.</returns>
    public async Task EncryptAsync(Stream input, Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        var key = GetCurrentKey();
        var header = new byte[HeaderSize];
        _magic.CopyTo(header, 0);
        key.Id.CopyTo(header, _magic.Length);
        RandomNumberGenerator.Fill(header.AsSpan(HeaderSize - SaltSize));
        await output.WriteAsync(header, cancellationToken);

        using var cipher = new AesGcm(key.ForPart(header.AsSpan(HeaderSize - SaltSize)), TagSize);
        var current = new byte[ChunkSize];
        var next = new byte[ChunkSize];
        var sealedChunk = new byte[ChunkSize + TagSize];
        var nonce = new byte[NonceSize];
        var length = await input.ReadAtLeastAsync(current, ChunkSize, throwOnEndOfStream: false, cancellationToken);

        for (var index = 0u; ; index = checked(index + 1))
        {
            var nextLength = length == ChunkSize
                ? await input.ReadAtLeastAsync(next, ChunkSize, throwOnEndOfStream: false, cancellationToken)
                : 0;

            SetNonce(nonce, index, isLast: nextLength == 0);
            cipher.Encrypt(nonce, current.AsSpan(0, length), sealedChunk.AsSpan(0, length), sealedChunk.AsSpan(length, TagSize), header);
            await output.WriteAsync(sealedChunk.AsMemory(0, length + TagSize), cancellationToken);

            if (nextLength == 0)
            {
                return;
            }

            (current, next) = (next, current);
            length = nextLength;
        }
    }

    /// <summary>
    /// Opens an encrypted part for reading.
    /// </summary>
    /// <param name="input">The part. It is closed with the stream that is returned.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The content.</returns>
    /// <exception cref="SiteBackupException">It isn't a part, or was encrypted with a key that isn't here. Reading the
    /// content throws the same when the part was changed or cut off.</exception>
    public async Task<Stream> DecryptAsync(Stream input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var header = new byte[HeaderSize];

        if (await input.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, cancellationToken) < HeaderSize ||
            !header.AsSpan(0, _magic.Length).SequenceEqual(_magic))
        {
            throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "It isn't a part of a backup.");
        }

        var key = _keys.Find(candidate => header.AsSpan(_magic.Length, SiteBackupKey.IdSize).SequenceEqual(candidate.Id))
            ?? throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "It was encrypted with a key that isn't in the configuration.");

        return new SiteBackupDecryptingStream(input, new AesGcm(key.ForPart(header.AsSpan(HeaderSize - SaltSize)), TagSize), header);
    }

    internal static void SetNonce(byte[] nonce, uint index, bool isLast)
    {
        // The key is used for one part only, so a counter never repeats under it.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(NonceSize - 5), index);
        nonce[NonceSize - 1] = isLast ? (byte)1 : (byte)0;
    }

    private SiteBackupKey GetCurrentKey()
        => _current ?? throw new SiteBackupException(Error);
}
