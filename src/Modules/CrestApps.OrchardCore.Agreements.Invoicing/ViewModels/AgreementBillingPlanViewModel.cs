using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;

/// <summary>
/// A recurring plan of an agreement.
/// </summary>
public class AgreementBillingPlanViewModel
{
    /// <summary>
    /// Gets or sets the plan.
    /// </summary>
    public string PlanId { get; set; }

    /// <summary>
    /// Gets or sets how often it bills.
    /// </summary>
    public AdditionFrequency Frequency { get; set; }

    /// <summary>
    /// Gets or sets whether it bills before or after the period.
    /// </summary>
    public AdditionTiming Timing { get; set; }

    /// <summary>
    /// Gets or sets its status.
    /// </summary>
    public RecurringPlanStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the day of its next invoice.
    /// </summary>
    public DateOnly? NextRunDate { get; set; }

    /// <summary>
    /// Gets or sets the total of its next invoice as things stand, tax included; <see langword="null"/> when the user may not see prices.
    /// </summary>
    public decimal? Total { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }
}
