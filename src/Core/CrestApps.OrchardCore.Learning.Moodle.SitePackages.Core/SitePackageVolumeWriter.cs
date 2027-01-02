using System.Security.Cryptography;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Cuts what is written into volumes, and encrypts each when there is a key. A volume has its final name only once it is
/// complete.
/// </summary>
internal sealed class SitePackageVolumeWriter : Stream
{
    /// <summary>
    /// The end of the name of a volume that is being written.
    /// </summary>
    public const string PartialExtension = ".part";

    private readonly string _folder;
    private readonly string _packageId;
    private readonly SitePackageKey _key;
    private readonly long _capacity;
    private readonly Action<SitePackageVolume> _completed;
    private readonly byte[] _chunk = new byte[SitePackageFormat.ChunkSize];
    private readonly byte[] _cipherText = new byte[SitePackageFormat.ChunkSize + SitePackageFormat.TagSize];
    private readonly List<SitePackageVolume> _volumes;

    private FileStream _file;
    private AesGcm _cipher;
    private IncrementalHash _hash;
    private long _skip;
    private long _plain;
    private long _size;
    private long _index;
    private int _buffered;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitePackageVolumeWriter"/> class.
    /// </summary>
    /// <param name="folder">The folder of the package.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="volumeSize">The largest size of a volume.</param>
    /// <param name="key">The key, or <see langword="null"/>.</param>
    /// <param name="written">The volumes an earlier try completed. The bytes of these are dropped.</param>
    /// <param name="completed">Is told of each volume that is complete.</param>
    public SitePackageVolumeWriter(string folder, string packageId, long volumeSize, SitePackageKey key, IReadOnlyList<SitePackageVolume> written, Action<SitePackageVolume> completed)
    {
        _folder = folder;
        _packageId = packageId;
        _key = key;
        _completed = completed;
        _volumes = [.. written];
        _capacity = key is null ? volumeSize
            : (volumeSize - SitePackageFormat.SaltSize) / _cipherText.Length * SitePackageFormat.ChunkSize;
        _skip = _volumes.Count * _capacity;
    }

    /// <summary>
    /// Gets the volumes that are complete.
    /// </summary>
    public IReadOnlyList<SitePackageVolume> Volumes => _volumes;

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    /// Gets the name of a volume.
    /// </summary>
    /// <param name="packageId">The package.</param>
    /// <param name="number">The number, counted from 1.</param>
    /// <returns>The name.</returns>
    public static string GetName(string packageId, int number)
        => FormattableString.Invariant($"{packageId}-{number:0000}{SitePackageFormat.VolumeExtension}");

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
        => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_skip > 0)
        {
            var skipped = (int)Math.Min(_skip, buffer.Length);
            _skip -= skipped;
            buffer = buffer[skipped..];
        }

        while (buffer.Length > 0)
        {
            if (_file is not null && _plain == _capacity)
            {
                CompleteVolume();
            }

            if (_file is null)
            {
                BeginVolume();
            }

            // A full chunk waits for the next byte, as only then it is known not to be the last one.
            if (_buffered == _chunk.Length)
            {
                WriteChunk(isLast: false);
            }

            var count = (int)Math.Min(Math.Min(_chunk.Length - _buffered, buffer.Length), _capacity - _plain);
            buffer[..count].CopyTo(_chunk.AsSpan(_buffered));
            _buffered += count;
            _plain += count;
            buffer = buffer[count..];
        }
    }

    /// <summary>
    /// Completes the last volume.
    /// </summary>
    public void Complete()
    {
        if (_file is not null)
        {
            CompleteVolume();
        }
    }

    /// <inheritdoc />
    public override void Flush()
        => _file?.Flush();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _file?.Dispose();
            _cipher?.Dispose();
            _hash?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void BeginVolume()
    {
        var number = _volumes.Count + 1;
        _file = new FileStream(Path.Combine(_folder, GetName(_packageId, number) + PartialExtension), FileMode.Create, FileAccess.Write, FileShare.None);
        _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        _plain = 0;
        _size = 0;
        _index = 0;

        if (_key is not null)
        {
            var salt = RandomNumberGenerator.GetBytes(SitePackageFormat.SaltSize);
            _cipher = _key.CreateCipher(salt, _packageId, number);
            Store(salt);
        }
    }

    private void CompleteVolume()
    {
        WriteChunk(isLast: true);
        _file.Flush(flushToDisk: true);
        _file.Dispose();
        _file = null;
        _cipher?.Dispose();
        _cipher = null;

        var name = GetName(_packageId, _volumes.Count + 1);
        var path = Path.Combine(_folder, name);
        File.Move(path + PartialExtension, path, overwrite: true);

        var volume = new SitePackageVolume { Name = name, Size = _size, Sha256 = Convert.ToHexStringLower(_hash.GetHashAndReset()) };
        _hash.Dispose();
        _hash = null;
        _volumes.Add(volume);
        _completed?.Invoke(volume);
    }

    private void WriteChunk(bool isLast)
    {
        var plain = _chunk.AsSpan(0, _buffered);

        if (_cipher is null)
        {
            Store(plain);
        }
        else
        {
            _cipher.Encrypt(
                SitePackageChunk.GetNonce(_index++),
                plain,
                _cipherText.AsSpan(0, _buffered),
                _cipherText.AsSpan(_buffered, SitePackageFormat.TagSize),
                SitePackageChunk.GetAssociatedData(isLast));
            Store(_cipherText.AsSpan(0, _buffered + SitePackageFormat.TagSize));
        }

        _buffered = 0;
    }

    private void Store(ReadOnlySpan<byte> bytes)
    {
        _file.Write(bytes);
        _hash.AppendData(bytes);
        _size += bytes.Length;
    }
}
