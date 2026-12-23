using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// The feature a kind of entries belongs to: it closes its own record when the bank returns the entry. It runs in the
/// unit of work of the import, so its changes and the return are saved together.
/// </summary>
public interface IAchEntryHandler
{
    /// <summary>
    /// Gets the kind of record, the <see cref="AchFileCreateRequest.OwnerKind"/> its files are made with.
    /// </summary>
    string OwnerKind { get; }

    /// <summary>
    /// Finds an entry sent before files were recorded, so a return that arrives after the upgrade still finds it.
    /// </summary>
    /// <param name="traceNumber">The trace number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entry, not saved yet, or <see langword="null"/>.</returns>
    Task<AchOriginatedEntry> FindUnregisteredAsync(string traceNumber, CancellationToken cancellationToken = default)
        => Task.FromResult<AchOriginatedEntry>(null);

    /// <summary>
    /// Says why a file must not leave the site any more, such as a debit whose authorization was revoked after the file was
    /// made. Asked each time the file is sent or downloaded.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why not, or <see langword="null"/> when it may.</returns>
    Task<string> CheckSendAsync(AchOriginatedFile file, CancellationToken cancellationToken = default)
        => Task.FromResult<string>(null);

    /// <summary>
    /// Closes the record of a returned entry. Only plain returns get here: a dishonored or contested return waits for a
    /// person.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="item">The return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the record can't be returned, or <see langword="null"/> when it was.</returns>
    Task<string> ReturnAsync(AchOriginatedEntry entry, AchReturnItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the records of a file the bank refused, or that was never sent.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="entries">Its entries.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task RejectAsync(AchOriginatedFile file, IReadOnlyList<AchOriginatedEntry> entries, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called once at the end of an import, in its unit of work, with what it did to this handler's records.
    /// </summary>
    /// <param name="result">The returns and notices of this handler's entries, and the problems of those, of the file
    /// itself and of lines no entry was found for. The problems of another kind of record are left out.</param>
    /// <param name="actor">Who imported the file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ImportedAsync(AchReturnImportResult result, string actor, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
