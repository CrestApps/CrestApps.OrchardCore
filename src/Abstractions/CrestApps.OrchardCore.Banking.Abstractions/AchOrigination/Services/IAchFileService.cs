using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// Makes bank files and keeps the register of them: the one way credits and debits leave the site as an ACH file, so
/// every file of a bank shares its trace numbers, no payment is in two files, and a return finds its entry.
/// </summary>
public interface IAchFileService
{
    /// <summary>
    /// Makes a file and records it with its entries, in the caller's unit of work. Asking again for the same record
    /// gives the same file. The file is refused, and nothing is recorded, when an entry can't be sent, a limit is passed
    /// or an entry is in another file already.
    /// </summary>
    /// <param name="request">The entries.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or why it was refused.</returns>
    Task<AchFileCreateResult> CreateAsync(AchFileCreateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the day entries should settle: a banking day that is not past, and today only for an originator that sends
    /// same-day entries. Making a file checks it too; a form asks first so the person can choose another day.
    /// </summary>
    /// <param name="profile">The originator.</param>
    /// <param name="arrivalDate">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the day can't be used, or <see langword="null"/>.</returns>
    Task<string> CheckArrivalDateAsync(AchOriginatorProfile profile, DateOnly arrivalDate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a file.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    Task<AchOriginatedFile> FindByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the file made for a record that was not rejected.
    /// </summary>
    /// <param name="ownerKind">The kind of record the entries belong to.</param>
    /// <param name="groupId">The id of the record the file was made for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    Task<AchOriginatedFile> FindByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a file's content, which holds full account numbers, and records that it was downloaded.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The content, or <see langword="null"/> when there is none or it can't be read.</returns>
    Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hands a file to its profile's transport. A transport that waits for a person leaves the file as it is.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file was sent.</returns>
    Task<AchFileActionResult> TransmitAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a file was sent to the bank. A file is sent once: a second call changes nothing.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="sentBy">The pipeline that sent it, or <see langword="null"/> for the signed-in person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> MarkTransmittedAsync(string id, string sentBy = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the bank took a file.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> AcknowledgeAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the bank refused a file, or that it was never sent. The records in it are told that no money moved.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> RejectAsync(string id, string reason, CancellationToken cancellationToken = default);
}
