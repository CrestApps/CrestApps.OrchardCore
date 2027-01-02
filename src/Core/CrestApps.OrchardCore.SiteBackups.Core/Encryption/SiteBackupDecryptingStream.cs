using System.Security.Cryptography;

namespace CrestApps.OrchardCore.SiteBackups.Core.Encryption;

/// <summary>
/// Reads an encrypted part. It hands out only content whose seal was checked, and ends only at the chunk that is marked as
/// the last one.
/// </summary>
internal sealed class SiteBackupDecryptingStream : Stream
{
    private const int SealedSize = SiteBackupCipher.ChunkSize + SiteBackupCipher.TagSize;

    private readonly Stream _input;
    private readonly AesGcm _cipher;
    private readonly byte[] _header;
    private readonly byte[] _nonce = new byte[SiteBackupCipher.NonceSize];
    private readonly byte[] _plain = new byte[SiteBackupCipher.ChunkSize];
    private byte[] _sealed = new byte[SealedSize];
    private byte[] _next = new byte[SealedSize];
    private int _nextLength = -1;
    private uint _index;
    private int _position;
    private int _length;
    private bool _ended;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupDecryptingStream"/> class.
    /// </summary>
    /// <param name="input">The part, after its header.</param>
    /// <param name="cipher">The cipher with the key of the part.</param>
    /// <param name="header">The header, which every chunk is bound to.</param>
    public SiteBackupDecryptingStream(Stream input, AesGcm cipher, byte[] header)
    {
        _input = input;
        _cipher = cipher;
        _header = header;
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (_position == _length && !_ended)
        {
            await ReadChunkAsync(cancellationToken);
        }

        var count = Math.Min(buffer.Length, _length - _position);
        _plain.AsSpan(_position, count).CopyTo(buffer.Span);
        _position += count;

        return count;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
        => throw new NotSupportedException("A backup is read without blocking: use ReadAsync.");

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        _cipher.Dispose();
        await _input.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cipher.Dispose();
            _input.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task ReadChunkAsync(CancellationToken cancellationToken)
    {
        if (_nextLength < 0)
        {
            _nextLength = await _input.ReadAtLeastAsync(_next, SealedSize, throwOnEndOfStream: false, cancellationToken);
        }

        (_sealed, _next) = (_next, _sealed);
        var length = _nextLength;
        _nextLength = length == SealedSize
            ? await _input.ReadAtLeastAsync(_next, SealedSize, throwOnEndOfStream: false, cancellationToken)
            : 0;
        _ended = _nextLength == 0;

        if (length < SiteBackupCipher.TagSize)
        {
            throw Damaged(null);
        }

        SiteBackupCipher.SetNonce(_nonce, _index, _ended);
        _index = checked(_index + 1);
        _position = 0;
        _length = 0;

        var size = length - SiteBackupCipher.TagSize;

        try
        {
            _cipher.Decrypt(_nonce, _sealed.AsSpan(0, size), _sealed.AsSpan(size, SiteBackupCipher.TagSize), _plain.AsSpan(0, size), _header);
        }
        catch (CryptographicException exception)
        {
            throw Damaged(exception);
        }

        _length = size;
    }

    private static SiteBackupException Damaged(Exception exception)
        => new(SiteBackupErrors.BackupDamaged, "A part of the backup was changed or cut off.", exception);
}
