using CrestApps.OrchardCore.Core.FileStorage;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Keeps the content of bank files encrypted with the tenant's Data Protection keys.
/// </summary>
public sealed class AchFileContentStore : IAchFileContentStore
{
    private readonly EncryptedFileStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchFileContentStore"/> class.
    /// </summary>
    /// <param name="store">The encrypted file store.</param>
    public AchFileContentStore(EncryptedFileStore store)
    {
        _store = store;
    }

    /// <inheritdoc />
    public Task WriteAsync(string fileId, byte[] content)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileId);
        ArgumentNullException.ThrowIfNull(content);

        return _store.WriteAsync(fileId, content);
    }

    /// <inheritdoc />
    public Task<byte[]> ReadAsync(string fileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileId);

        return _store.ReadAsync(fileId, cancellationToken);
    }
}
