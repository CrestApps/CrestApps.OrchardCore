using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// What starting, resuming or running a recurring plan would bill.
/// </summary>
/// <param name="Plan">The plan.</param>
/// <param name="Due">The runs that are due, as many as one call makes.</param>
/// <param name="Next">The first run after today, or <see langword="null"/>.</param>
/// <param name="HasMoreDue">Whether more runs are due than one call makes.</param>
/// <param name="Problem">Why what the plan would bill could not be worked out, or <see langword="null"/>.</param>
internal sealed record RecurringPlanPreview(RecurringPlan Plan, IReadOnlyList<RecurringPlanRunPreview> Due, RecurringPlanRunPreview Next, bool HasMoreDue, string Problem = null);
