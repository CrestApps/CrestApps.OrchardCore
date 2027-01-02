namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The kinds of billable item the modules that are on make, by source type (<c>AddBillableItemSource</c>). Charges
/// entered by hand (<see cref="BillingReviewQuery.ManualSource"/>) are always a source.
/// </summary>
public sealed class BillableItemSourceOptions
{
    /// <summary>
    /// Gets the sources, by source type.
    /// </summary>
    public IDictionary<string, BillableItemSource> Sources { get; } = new Dictionary<string, BillableItemSource>(StringComparer.Ordinal);
}
