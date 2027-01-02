namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// A line of an invoice an agreement will have.
/// </summary>
/// <param name="Kind">What it bills.</param>
/// <param name="Description">What it says.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Unit">What the quantity counts, such as hours, or <see langword="null"/>.</param>
/// <param name="First">The first day it is for, or <see langword="null"/>.</param>
/// <param name="Last">The last day it is for, or <see langword="null"/>.</param>
/// <param name="DueDate">The day it is or was due.</param>
/// <param name="Net">The amount without tax.</param>
/// <param name="Tax">The tax.</param>
/// <param name="Total">The amount with its tax.</param>
public sealed record AgreementBillingPreviewLine(
    AgreementBillingChargeKind Kind,
    string Description,
    decimal Quantity,
    string Unit,
    DateOnly? First,
    DateOnly? Last,
    DateOnly DueDate,
    decimal Net,
    decimal Tax,
    decimal Total);
