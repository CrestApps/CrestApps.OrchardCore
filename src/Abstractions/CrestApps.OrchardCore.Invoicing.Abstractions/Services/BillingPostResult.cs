namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What a posting did.
/// </summary>
public sealed class BillingPostResult
{
    /// <summary>
    /// The code of a posting refused because another one is running and didn't finish in time.
    /// </summary>
    public const string Busy = "busy";

    /// <summary>
    /// Gets or sets why it was refused, or <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets the draft invoices it made or added to.
    /// </summary>
    public List<BillingPostedInvoice> Invoices { get; } = [];

    /// <summary>
    /// Gets the items it posted.
    /// </summary>
    public List<string> PostedItemIds { get; } = [];

    /// <summary>
    /// Gets why items could not be posted.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether nothing failed.
    /// </summary>
    public bool Succeeded => Code is null && Errors.Count == 0;
}
