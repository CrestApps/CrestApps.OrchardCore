using System.Security.Cryptography;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Gives the volumes of a package as one stream, decrypted. It reads each volume once from its start to its end, and
/// throws a <see cref="SitePackageException"/> with the name of the volume that isn't what was written.
/// </summary>
internal sealed class SitePackageVolumeReader : Stream
{
    private readonly SitePackageManifest _manifest;
    private readonly SitePackageKey _key;
    private readonly Func<SitePackageVolume, Stream> _open;
    private readonly byte[] _stored = new byte[SitePackageFormat.ChunkSize + SitePackageFormat.TagSize];
    private readonly byte[] _plain = new byte[SitePackageFormat.ChunkSize];

    private Stream _file;
    private AesGcm _cipher;
    private IncrementalHash _hash;
    private int _number;
    private long _index;
    private long _left;
    private int _offset;
    private int _count;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitePackageVolumeReader"/> class.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="key">The key, or <see langword="null"/>.</param>
    /// <param name="open">Opens a volume, or gives <see langword="null"/> when it is not there.</param>
    public SitePackageVolumeReader(SitePackageManifest manifest, SitePackageKey key, Func<SitePackageVolume, Stream> open)
    {
        _manifest = manifest;
        _key = key;
        _open = open;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    private SitePackageVolume Volume => _manifest.Volumes[_number - 1];

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
        => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        while (_offset == _count)
        {
            if (_file is null && !BeginVolume())
            {
                return 0;
            }

            if (_left == 0)
            {
                CompleteVolume();
            }
            else
            {
                ReadChunk();
            }
        }

        var copied = Math.Min(buffer.Length, _count - _offset);
        _plain.AsSpan(_offset, copied).CopyTo(buffer);
        _offset += copied;

        return copied;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Close(ref _file);
            Close(ref _cipher);
            Close(ref _hash);
        }

        base.Dispose(disposing);
    }

    private bool BeginVolume()
    {
        if (_number == _manifest.Volumes.Count)
        {
            return false;
        }

        _number++;
        _file = _open(Volume) ?? throw new SitePackageException(SitePackageErrors.VolumeMissing, Volume.Name);
        _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        _index = 0;
        _left = Volume.Size;

        if (_key is not null)
        {
            var salt = new byte[SitePackageFormat.SaltSize];
            Fill(salt);
            _cipher = _key.CreateCipher(salt, _manifest.PackageId, _number);
        }

        return true;
    }

    private void ReadChunk()
    {
        var size = (int)Math.Min(_left, _key is null ? _plain.Length : _stored.Length);
        var stored = _stored.AsSpan(0, size);
        Fill(stored);

        if (_cipher is null)
        {
            stored.CopyTo(_plain);
            _count = size;
        }
        else
        {
            _count = size - SitePackageFormat.TagSize;

            try
            {
                if (_count < 0)
                {
                    throw new CryptographicException();
                }

                _cipher.Decrypt(SitePackageChunk.GetNonce(_index++), stored[.._count], stored[_count..], _plain.AsSpan(0, _count), SitePackageChunk.GetAssociatedData(isLast: _left == 0));
            }
            catch (CryptographicException)
            {
                throw new SitePackageException(SitePackageErrors.VolumeAltered, Volume.Name);
            }
        }

        _offset = 0;
    }

    private void CompleteVolume()
    {
        if (_file.ReadByte() >= 0)
        {
            throw new SitePackageException(SitePackageErrors.VolumeTooLarge, Volume.Name);
        }

        if (Convert.ToHexStringLower(_hash.GetHashAndReset()) != Volume.Sha256)
        {
            throw new SitePackageException(SitePackageErrors.VolumeAltered, Volume.Name);
        }

        Close(ref _file);
        Close(ref _cipher);
        Close(ref _hash);
    }

    private void Fill(Span<byte> buffer)
    {
        if (buffer.Length > _left || _file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) < buffer.Length)
        {
            throw new SitePackageException(SitePackageErrors.VolumeTruncated, Volume.Name);
        }

        _left -= buffer.Length;
        _hash.AppendData(buffer);
    }

    private static void Close<T>(ref T disposable)
        where T : class, IDisposable
    {
        disposable?.Dispose();
        disposable = null;
    }
}
