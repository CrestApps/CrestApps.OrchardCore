using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// One recurring line of an agreement on one of its invoices.
/// </summary>
/// <param name="AdditionId">The agreement's line.</param>
/// <param name="Frequency">How often the line is billed.</param>
/// <param name="First">The first day it is billed for.</param>
/// <param name="Last">The last day it is billed for.</param>
/// <param name="DueDate">The day it is invoiced.</param>
/// <param name="IsPart">Whether the line runs in only a part of the period.</param>
/// <param name="Net">The amount without tax.</param>
/// <param name="Tax">The tax.</param>
/// <param name="Total">The amount with its tax.</param>
public sealed record AgreementBillingForecastCharge(
    string AdditionId,
    AdditionFrequency Frequency,
    DateOnly First,
    DateOnly Last,
    DateOnly DueDate,
    bool IsPart,
    decimal Net,
    decimal Tax,
    decimal Total);
