using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Says when what the bank sent back can be about a payment, and keeps the payment or its file waiting for a person. The
/// bank may have sent the money back, so a payment with the return's trace number waits until the return is applied or a
/// person says that the payment was not returned. Looking at the return is not enough: whoever did may not have been
/// allowed to see the payment.
/// </summary>
internal static class AchReturnHolds
{
    /// <summary>
    /// Returns whether a return keeps a payment with its trace number from being recorded as paid.
    /// </summary>
    /// <param name="item">The return.</param>
    /// <param name="ownerId">The id of the record the payment belongs to.</param>
    /// <param name="isDebit">Whether the payment collects money. A return of a collection never means a deposit.</param>
    /// <param name="madeUtc">When the payment's file was made.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Holds(AchReturnItem item, string ownerId, bool isDebit, DateTime madeUtc)
        => item.Kind != AchReturnItemKind.NoticeOfChange
            && item.Status is AchReturnItemStatus.NeedsReview or AchReturnItemStatus.Unmatched or AchReturnItemStatus.Reviewed
            && CanBeAbout(item, ownerId, isDebit, madeUtc);

    /// <summary>
    /// Returns whether a return or notice of change keeps the site from sending the file of a payment with its trace number.
    /// The bank answers only what it has, so somebody may have uploaded the file without saying so. A line that no payment
    /// was found for counts whatever was noted about it: whoever imported it may not have been allowed to see the payment.
    /// </summary>
    /// <param name="item">The return or notice of change.</param>
    /// <param name="entry">The payment, in a file that is not recorded as sent.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool KeepsFromSending(AchReturnItem item, AchOriginatedEntry entry)
        => item.Status switch
        {
            AchReturnItemStatus.NeedsReview => item.CanRetry && !string.IsNullOrEmpty(item.EntryId) && item.EntryId == entry.ItemId,
            AchReturnItemStatus.Unmatched => CanBeAbout(item, entry.OwnerId, entry.IsDebit, entry.CreatedUtc),
            AchReturnItemStatus.Reviewed => string.IsNullOrEmpty(item.OwnerId) && CanBeAbout(item, entry.OwnerId, entry.IsDebit, entry.CreatedUtc),
            _ => false,
        };

    /// <summary>
    /// Returns whether a line of the bank was received before a payment was made, so it can't be about the payment: another
    /// system that used the same bank account may have given one of its own the same trace number.
    /// </summary>
    /// <param name="receivedUtc">When the line was received, or the default value when that is not known.</param>
    /// <param name="madeUtc">When the payment's file was made, or the default value when that is not known.</param>
    /// <returns><see langword="false"/> also when it can't be told.</returns>
    public static bool IsFromBefore(DateTime receivedUtc, DateTime madeUtc)
        => receivedUtc != default && receivedUtc < madeUtc;

    private static bool CanBeAbout(AchReturnItem item, string ownerId, bool isDebit, DateTime madeUtc)
        => (item.LineIsDebit is null || item.LineIsDebit == isDebit)
            && !IsFromBefore(item.ReceivedUtc, madeUtc)
            && !item.NotReturned.Contains(ownerId);
}
