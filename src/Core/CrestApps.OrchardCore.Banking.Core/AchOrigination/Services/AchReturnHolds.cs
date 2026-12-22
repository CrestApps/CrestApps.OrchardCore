using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Says when a return keeps a payment from being recorded as paid. The bank may have sent the money back, so a payment
/// with the return's trace number waits until the return is applied or a person says that the payment was not returned.
/// Looking at the return is not enough: whoever did may not have been allowed to see the payment.
/// </summary>
internal static class AchReturnHolds
{
    /// <summary>
    /// Returns whether a return keeps a payment with its trace number from being recorded as paid.
    /// </summary>
    /// <param name="item">The return.</param>
    /// <param name="ownerId">The id of the record the payment belongs to.</param>
    /// <param name="isDebit">Whether the payment collects money. A return of a collection never means a deposit.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Holds(AchReturnItem item, string ownerId, bool isDebit)
        => item.Kind != AchReturnItemKind.NoticeOfChange
            && item.Status is AchReturnItemStatus.NeedsReview or AchReturnItemStatus.Unmatched or AchReturnItemStatus.Reviewed
            && (item.LineIsDebit is null || item.LineIsDebit == isDebit)
            && !item.NotReturned.Contains(ownerId);
}
