using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A draft invoice a posting made or added to.
/// </summary>
public sealed class BillingPostedInvoice
{
    /// <summary>
    /// Gets or sets the invoice.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets who it bills.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets its currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the name of the grouping policy that grouped its items.
    /// </summary>
    public string GroupingPolicy { get; set; }

    /// <summary>
    /// Gets or sets the key the policy grouped them under, or <see langword="null"/> for the items it left to the
    /// default grouping.
    /// </summary>
    public string GroupKey { get; set; }

    /// <summary>
    /// Gets or sets whether the posting made the draft, rather than adding to one.
    /// </summary>
    public bool Created { get; set; }

    /// <summary>
    /// Gets or sets the items it posted onto the draft.
    /// </summary>
    public List<string> ItemIds { get; set; } = [];
}
