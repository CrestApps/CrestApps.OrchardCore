using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A run of a recurring plan whose lines a <see cref="IRecurringPlanSource"/> writes.
/// </summary>
public sealed class RecurringPlanRunContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecurringPlanRunContext"/> class.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="occurrence">The day the run was due.</param>
    /// <param name="periodEnd">The day before the next run, or the day itself for the last.</param>
    /// <param name="invoice">The invoice the run makes.</param>
    public RecurringPlanRunContext(RecurringPlan plan, DateOnly occurrence, DateOnly periodEnd, Invoice invoice)
    {
        Plan = plan;
        Occurrence = occurrence;
        PeriodEnd = periodEnd;
        Invoice = invoice;
    }

    /// <summary>
    /// Gets the plan.
    /// </summary>
    public RecurringPlan Plan { get; }

    /// <summary>
    /// Gets the day the run was due, in the site's time zone.
    /// </summary>
    public DateOnly Occurrence { get; }

    /// <summary>
    /// Gets the day before the next run, or the day itself for the last.
    /// </summary>
    public DateOnly PeriodEnd { get; }

    /// <summary>
    /// Gets the invoice, filled from the plan but for its lines.
    /// </summary>
    public Invoice Invoice { get; }

    /// <summary>
    /// Gets or sets why the run can't be billed, ready to show; the run is recorded as failed.
    /// </summary>
    public string Failure { get; set; }
}
