namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a purchase requisition or purchase order event.
/// </summary>
public sealed class InventoryDocumentAuditData
{
    /// <summary>Gets or sets the document's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the requisition's title or the order's supplier.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the status before the change, for a status change.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the document's currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the document's total cost, in its currency.</summary>
    public decimal Total { get; set; }
}
