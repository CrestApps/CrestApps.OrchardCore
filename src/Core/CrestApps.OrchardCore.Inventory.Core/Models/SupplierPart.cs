using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Makes an account a supplier the business buys stock from (plan M16: a supplier is an account with a supplier part).
/// The Purchase Orders feature adds the part to the Account type when the Accounts feature is on; purchase orders and
/// requisition lines name the supplier by the account's content item id.
/// </summary>
public sealed class SupplierPart : ContentPart
{
    /// <summary>
    /// Gets or sets whether the account is a supplier, offered when a purchase order or a requisition line names one.
    /// </summary>
    public bool IsSupplier { get; set; }

    /// <summary>
    /// Gets or sets the business's own code for the supplier, such as <c>NW-01</c>.
    /// </summary>
    public string SupplierCode { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address purchase orders are sent to, copied onto a new purchase order.
    /// </summary>
    public string OrderEmail { get; set; }

    /// <summary>
    /// Gets or sets the business's customer number with the supplier, quoted when it orders.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets how many days the supplier usually takes to deliver, or <see langword="null"/> when unknown; a new
    /// purchase order expects its stock that many days after it is started.
    /// </summary>
    public int? LeadTimeDays { get; set; }

    /// <summary>
    /// Gets or sets the currency the supplier prices in, or <see langword="null"/> for the store's first currency.
    /// </summary>
    public string Currency { get; set; }
}
