using CrestApps.OrchardCore.Core.FileStorage;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.FileStorage;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// Default <see cref="IRecordingMediaStore"/> implementation that persists conversation recordings to a
/// tenant-scoped file store, encrypting every recording at rest with the data protection provider. Recordings
/// are addressed by a deterministic storage key so a read or a right-to-erasure delete never needs any state
/// beyond the key the orchestration layer already holds. The bytes on disk are always the protected
/// ciphertext, and both writes and reads stream the recording through the chunked encryption of
/// <see cref="EncryptedFileStore"/>, so a whole recording is never buffered in memory.
/// </summary>
public sealed class LocalEncryptedRecordingMediaStore : IRecordingMediaStore, ISupportsTenantMediaPurge
{
    private readonly EncryptedFileStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalEncryptedRecordingMediaStore"/> class.
    /// </summary>
    /// <param name="fileStore">The tenant-scoped file store used to persist encrypted recordings.</param>
    /// <param name="dataProtectionProvider">The data protection provider used to encrypt recordings at rest.</param>
    public LocalEncryptedRecordingMediaStore(
        IFileStore fileStore,
        IDataProtectionProvider dataProtectionProvider)
    {
        _store = new EncryptedFileStore(fileStore, dataProtectionProvider, TelephonyConstants.RecordingMediaProtectorPurpose);
    }

    /// <inheritdoc/>
    public async Task<string> StoreAsync(RecordingMediaWriteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.StorageKey);
        ArgumentNullException.ThrowIfNull(request.Content);

        await _store.WriteStreamAsync(request.StorageKey, request.Content, cancellationToken);

        return request.StorageKey;
    }

    /// <inheritdoc/>
    public Task<Stream> OpenReadAsync(string storageReference, CancellationToken cancellationToken = default)
        => _store.OpenReadAsync(storageReference, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> DeleteAsync(string storageReference, CancellationToken cancellationToken = default)
        => _store.DeleteAsync(storageReference);

    /// <inheritdoc/>
    public Task<bool> TryPurgeAllAsync(CancellationToken cancellationToken = default)
        => _store.TryPurgeAllAsync(cancellationToken);
}
