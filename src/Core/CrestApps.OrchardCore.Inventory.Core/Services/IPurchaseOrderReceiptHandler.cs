namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Takes part in stock received for a purchase order: it can refuse a line before anything is received, such as one
/// whose serial numbers are missing, and learns what was received after.
/// </summary>
public interface IPurchaseOrderReceiptHandler
{
    /// <summary>
    /// Checks the lines about to be received; nothing is received when a line is refused.
    /// </summary>
    /// <param name="context">The receipt.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReceivingAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Learns what was received, in the receipt's unit of work.
    /// </summary>
    /// <param name="context">The receipt, with what each line received.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReceivedAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default);
}
