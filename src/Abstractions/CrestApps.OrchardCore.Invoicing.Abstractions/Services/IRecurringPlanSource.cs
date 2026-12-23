using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Decides what each run of the recurring plans that name it bills (<see cref="RecurringPlan.Source"/>), such as an
/// agreement's recurring lines. The plan keeps the schedule, the customer and what a run does with its invoice; the source
/// writes the lines when a run is due, whoever runs it, so they are never out of date. A plan with a source is changed
/// where the source keeps its terms, not in the recurring plan pages.
/// </summary>
public interface IRecurringPlanSource
{
    /// <summary>
    /// Gets the name plans give in <see cref="RecurringPlan.Source"/>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Writes the lines of a run on its invoice, or says why it can't (<see cref="RecurringPlanRunContext.Failure"/>).
    /// A run left without a line that has an amount makes no invoice. The source keeps nothing yet: the invoice may
    /// still be refused.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task PrepareAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called once the invoice of a run is valid, right before it is saved: what the source saves now, in the same
    /// session, is written in the same transaction as the invoice, or not at all.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task InvoicingAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default);
}
