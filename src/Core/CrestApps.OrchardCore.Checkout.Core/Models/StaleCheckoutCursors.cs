namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// Where the next look at the stale checkouts goes on from. A look reads one page, and a checkout that can't be finished yet,
/// such as one whose bank debit settles for days, stays stale: starting from the oldest every time, enough of them would fill
/// every page and keep the ones after them from ever being looked at.
/// </summary>
public sealed class StaleCheckoutCursors
{
    /// <summary>
    /// Gets or sets the document id.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets the document id of the last checkout each cursor returned, by the cursor's name. A cursor that isn't here starts
    /// from the oldest checkout.
    /// </summary>
    public Dictionary<string, long> AfterIds { get; init; } = new(StringComparer.Ordinal);
}
