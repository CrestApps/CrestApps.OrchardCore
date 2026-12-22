using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// Takes in the bank's returns and notices of change: each is matched to the entry the site sent and applied once,
/// however often its file is imported.
/// </summary>
public interface IAchReturnService
{
    /// <summary>
    /// Imports a file. Everything in it is saved together, so a file that failed part way is simply imported again.
    /// </summary>
    /// <param name="request">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the import did.</returns>
    Task<AchReturnImportResult> ImportAsync(AchReturnImportRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports the files waiting at the transports of the originators that are on. A transport is told that a file was taken
    /// only after its import is saved, so a file whose import fails is read again next time.
    /// </summary>
    /// <param name="applyNotices">Whether notices of change are applied at once.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the imports did together.</returns>
    Task<AchReturnImportResult> ReceiveAsync(bool applyNotices, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a waiting notice of change to the bank account the entry was sent to. It is left for a person when the
    /// account's numbers changed since, so a correction never lands on other numbers than it was given for.
    /// </summary>
    /// <param name="id">The notice's id.</param>
    /// <param name="access">The sources the person may act on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The notice as it stands, or <see langword="null"/> when there is none.</returns>
    Task<AchReturnItem> ApplyNoticeAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies every waiting notice of change.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were applied.</returns>
    Task<int> ApplyPendingNoticesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Tries again what waits only because the feature its payment belongs to was off, or because its file was not
    /// recorded as sent (<see cref="AchReturnItem.CanRetry"/>). A return is applied; a notice of change waits to be applied.
    /// </summary>
    /// <param name="id">The id of the return or notice.</param>
    /// <param name="access">The sources the person may act on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The return or notice as it stands, or <see langword="null"/> when there is none.</returns>
    Task<AchReturnItem> RetryAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the payments a return that waits for a person can be applied to: those with its trace number that were not
    /// returned or rejected.
    /// </summary>
    /// <param name="id">The return's id.</param>
    /// <param name="access">The sources the person may act on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The payments; empty when the return is not one a person applies.</returns>
    Task<IReadOnlyList<AchOriginatedEntry>> ListPaymentsAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a return that waits for a person to the payment the person says it is about, though its bank, amount or
    /// account number differ or other payments have its trace number.
    /// </summary>
    /// <param name="id">The return's id.</param>
    /// <param name="ownerId">The payment, the <see cref="AchOriginatedEntry.OwnerId"/> of one of
    /// <see cref="ListPaymentsAsync"/>.</param>
    /// <param name="access">The sources the person may act on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    Task<AchReturnActionResult> ApplyToPaymentAsync(string id, string ownerId, SourceAccessFilter access, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a person settled a return or notice by hand. It changes no payment and no bank account.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="note">What the person did.</param>
    /// <param name="access">The sources the person may act on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it changed.</returns>
    Task<bool> ReviewAsync(string id, string note, SourceAccessFilter access, CancellationToken cancellationToken = default);
}
