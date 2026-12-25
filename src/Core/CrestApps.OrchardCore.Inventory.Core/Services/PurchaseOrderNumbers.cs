using System.Globalization;
using CrestApps.OrchardCore.Numbering;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Numbers purchase orders.
/// </summary>
public static class PurchaseOrderNumbers
{
    /// <summary>
    /// The locked sequence purchase order numbers are made from.
    /// </summary>
    public const string Sequence = "Inventory.PurchaseOrder";

    /// <summary>
    /// Makes a number staff can read out: the date and five characters made from the purchase order's place in a locked
    /// sequence, such as PO-261019-K3QZ7. Two purchase orders never get the same number.
    /// </summary>
    /// <param name="numberSequence">The locked number sequence.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    public static async Task<string> NewAsync(INumberSequence numberSequence, DateTime now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(numberSequence);

        var sequence = await numberSequence.NextAsync(Sequence, cancellationToken: cancellationToken);

        return $"PO-{now.ToString("yyMMdd", CultureInfo.InvariantCulture)}-{ReadableCodes.FromNumber(sequence, 5)}";
    }
}
