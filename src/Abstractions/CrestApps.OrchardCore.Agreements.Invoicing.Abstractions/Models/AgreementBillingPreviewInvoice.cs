namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// An invoice an agreement will have.
/// </summary>
/// <param name="DueDate">The day it is made: today for what was due before.</param>
/// <param name="NeedsApproval">Whether its total makes it wait for approval before it is issued.</param>
/// <param name="Lines">Its lines.</param>
public sealed record AgreementBillingPreviewInvoice(DateOnly DueDate, bool NeedsApproval, IReadOnlyList<AgreementBillingPreviewLine> Lines)
{
    /// <summary>
    /// Gets the amount without tax.
    /// </summary>
    public decimal Net
        => Lines.Sum(line => line.Net);

    /// <summary>
    /// Gets the tax.
    /// </summary>
    public decimal Tax
        => Lines.Sum(line => line.Tax);

    /// <summary>
    /// Gets the amount with its tax.
    /// </summary>
    public decimal Total
        => Lines.Sum(line => line.Total);
}
