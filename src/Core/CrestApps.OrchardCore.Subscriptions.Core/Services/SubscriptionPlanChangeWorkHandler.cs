using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Goes on with a change of plan that was interrupted or that is due.
/// </summary>
public sealed class SubscriptionPlanChangeWorkHandler : ILeasedWorkHandler<SubscriptionPlanChangeWork>
{
    private readonly ISubscriptionPlanChangeService _changes;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanChangeWorkHandler"/> class.
    /// </summary>
    /// <param name="changes">Changes plans.</param>
    public SubscriptionPlanChangeWorkHandler(ISubscriptionPlanChangeService changes)
    {
        _changes = changes;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(SubscriptionPlanChangeWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var result = await _changes.ContinueAsync(work.SubscriptionId, cancellationToken: cancellationToken);

        return result.Problem switch
        {
            SubscriptionPlanChangeProblem.Busy => LeasedWorkOutcome.Wait("Something else is changing the subscription."),

            // An error has the queue wait longer each time.
            SubscriptionPlanChangeProblem.InProgress => throw new InvalidOperationException($"The payment provider gave no answer about the change of plan of subscription '{work.SubscriptionId}': {result.Error}"),
            _ => LeasedWorkOutcome.Done,
        };
    }
}
