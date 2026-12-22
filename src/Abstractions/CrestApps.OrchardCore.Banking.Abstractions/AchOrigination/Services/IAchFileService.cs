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
    /// Lists the files of a kind of record that wait to be sent, oldest first, downloaded ones included.
    /// </summary>
    /// <param name="ownerKind">The kind of record the entries belong to.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The files.</returns>
    Task<IReadOnlyList<AchOriginatedFile>> ListWaitingAsync(string ownerKind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a bank file that was made before files were recorded, with its entries, and saves it. From then on it is
    /// sent, settled and rejected as any other. Asking again for the same record gives the same file.
    /// </summary>
    /// <param name="request">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or why it was refused.</returns>
    Task<AchFileCreateResult> RegisterAsync(AchFileRegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a file's content, which holds full account numbers, once it is saved that the file was downloaded and by whom.
    /// The site doesn't send a downloaded file until a person says that it was not uploaded
    /// (<see cref="ConfirmNotUploadedAsync"/>). A rejected file is never given out: its payments may be in another file.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The content, or <see langword="null"/> when the file was rejected, can't be read or is being
    /// changed.</returns>
    Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a person downloaded the file but did not upload it, so the site may send it.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> ConfirmNotUploadedAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the site may send a file now: it waits, nobody downloaded it, the bank sent back nothing about it, and
    /// the day its money arrives has not passed. Sending and taking a file check the same.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the file can't be sent, or <see langword="null"/>.</returns>
    Task<string> CheckSendAsync(AchOriginatedFile file, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the bank may have a file, also one that is not recorded as sent: someone downloaded it, or the bank
    /// sent something back that can be about one of its payments. Ask a person before you give out such a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    Task<bool> MayBeAtBankAsync(AchOriginatedFile file, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hands a file to its profile's transport. A transport that waits for a person leaves the file as it is.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file was sent.</returns>
    Task<AchFileActionResult> TransmitAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a file to send it by other means than its transport, such as a data pipeline: it is saved as
    /// <see cref="AchFileStatus.Transmitting"/> before anything leaves the site, so nobody else sends it, and it is not
    /// sent again by itself when the sending fails. The result's file holds a <see cref="AchOriginatedFile.ClaimToken"/>:
    /// give it to <see cref="CompleteClaimAsync"/> once the bank has the file.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="claimedBy">What sends it, such as the pipeline's name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the caller may send the file.</returns>
    Task<AchFileActionResult> ClaimAsync(string id, string claimedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the bank has a file taken with <see cref="ClaimAsync"/>. It is refused when someone else said something
    /// about the file meanwhile. Tell a person then: the file may go out twice, or its payments may be made another way.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="claimToken">The token the file was taken with.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file is recorded as sent by the caller.</returns>
    Task<AchFileActionResult> CompleteClaimAsync(string id, string claimToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a send that stopped half way did not reach the bank, so the file waits to be sent again. Only a person
    /// who asked the bank may say so, and not while the file may still be on its way
    /// (<see cref="AchFileStatuses.SendingTime"/>).
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> ReopenAsync(string id, CancellationToken cancellationToken = default);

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
    /// Records that the bank refused a file, or that it was never sent. The records in it are told that no money moved, so
    /// they can be paid again. It is refused when the bank sent back anything about the file, which proves it processed
    /// it, while the file may still be on its way, and while the feature the payments belong to is off.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="reason">Why.</param>
    /// <param name="notProcessed">Whether the person confirmed with the bank that it did not process the file, which any
    /// file but a waiting one that nobody downloaded needs.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the file changed.</returns>
    Task<AchFileActionResult> RejectAsync(string id, string reason, bool notProcessed = false, CancellationToken cancellationToken = default);
}
