using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Decides how billable work is grouped into invoices, such as one invoice per project. Modules register theirs with
/// <c>AddInvoiceGroupingPolicy</c>; billing reads the one whose name the settings choose.
/// </summary>
public interface IInvoiceGroupingPolicy
{
    /// <summary>
    /// Gets the policy's name, such as <c>PerProject</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gives the key billable items with the same value are invoiced together under.
    /// </summary>
    /// <param name="item">The billable item.</param>
    /// <returns>The key; <see langword="null"/> leaves the item to the default grouping (by party and currency).</returns>
    string GroupKeyOf(BillableItem item);
}
