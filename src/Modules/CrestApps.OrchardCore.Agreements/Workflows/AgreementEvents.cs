using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Agreements.Workflows;

/// <summary>
/// A workflow event about an agreement. Its input names the agreement and, for some events, the entitlement, purchase,
/// renewal or amendment.
/// </summary>
public abstract class AgreementEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    protected AgreementEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Agreements"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    /// <summary>
    /// Gives the workflow input of an agreement.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The input.</returns>
    public static Dictionary<string, object> Input(Agreement agreement)
        => new()
        {
            ["AgreementId"] = agreement.ItemId,
            ["Number"] = agreement.Number,
            ["Name"] = agreement.Name,
            ["Status"] = agreement.Status.ToString(),
            ["Kind"] = agreement.Kind,
            ["AccountId"] = agreement.AccountId,
            ["StartDate"] = agreement.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["EndDate"] = agreement.EndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["VersionNumber"] = agreement.VersionNumber,
        };

    /// <summary>
    /// Starts the workflows of an event after the request's work is saved.
    /// </summary>
    /// <param name="name">The event.</param>
    /// <param name="agreement">The agreement.</param>
    /// <param name="more">More input.</param>
    public static void Trigger(string name, Agreement agreement, IDictionary<string, object> more = null)
    {
        var input = Input(agreement);

        foreach (var (key, value) in more ?? new Dictionary<string, object>())
        {
            input[key] = value;
        }

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, agreement.ItemId));
    }
}

#pragma warning disable SA1402 // The events are one line each; they read best together.

/// <summary>Starts when an agreement is created.</summary>
public sealed class AgreementCreatedEvent(IStringLocalizer<AgreementCreatedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Created"];
}

/// <summary>Starts when an agreement is changed.</summary>
public sealed class AgreementUpdatedEvent(IStringLocalizer<AgreementUpdatedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Updated"];
}

/// <summary>Starts when an agreement is deleted.</summary>
public sealed class AgreementDeletedEvent(IStringLocalizer<AgreementDeletedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Deleted"];
}

/// <summary>Starts when an agreement's state changes; input FromStatus.</summary>
public sealed class AgreementStatusChangedEvent(IStringLocalizer<AgreementStatusChangedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementStatusChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Status Changed"];
}

/// <summary>Starts when an agreement becomes active.</summary>
public sealed class AgreementActivatedEvent(IStringLocalizer<AgreementActivatedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementActivatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Activated"];
}

/// <summary>Starts when an agreement is suspended.</summary>
public sealed class AgreementSuspendedEvent(IStringLocalizer<AgreementSuspendedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementSuspendedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Suspended"];
}

/// <summary>Starts when an agreement is within its notice of its end.</summary>
public sealed class AgreementExpiringEvent(IStringLocalizer<AgreementExpiringEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementExpiringEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Expiring"];
}

/// <summary>Starts when an agreement expires.</summary>
public sealed class AgreementExpiredEvent(IStringLocalizer<AgreementExpiredEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementExpiredEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Expired"];
}

/// <summary>Starts when an agreement is renewed; input RenewalId.</summary>
public sealed class AgreementRenewedEvent(IStringLocalizer<AgreementRenewedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementRenewedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Renewed"];
}

/// <summary>Starts when an agreement is amended; input AmendmentId, Sequence, Reason and Changes.</summary>
public sealed class AgreementAmendedEvent(IStringLocalizer<AgreementAmendedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementAmendedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Amended"];
}

/// <summary>Starts when an entitlement's period passes a share of what it gives; input EntitlementId and Percent.</summary>
public sealed class AgreementThresholdReachedEvent(IStringLocalizer<AgreementThresholdReachedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementThresholdReachedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Threshold Reached"];
}

/// <summary>Starts when an entitlement's period has used all it gives; input EntitlementId.</summary>
public sealed class AgreementExhaustedEvent(IStringLocalizer<AgreementExhaustedEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementExhaustedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Exhausted"];
}

/// <summary>Starts when an entitlement is topped up; input EntitlementId, PurchaseId, Amount, From and To.</summary>
public sealed class AgreementToppedUpEvent(IStringLocalizer<AgreementToppedUpEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementToppedUpEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Topped Up"];
}

/// <summary>Starts when a milestone becomes billable; input MilestoneId, MilestoneName and Amount.</summary>
public sealed class AgreementMilestoneBillableEvent(IStringLocalizer<AgreementMilestoneBillableEvent> stringLocalizer) : AgreementEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementMilestoneBillableEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Milestone Billable"];
}

#pragma warning restore SA1402

/// <summary>
/// The display driver of the agreement events, which have no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AgreementEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AgreementEventActivity
{
}

/// <summary>
/// Starts the agreement workflows when agreements are created, changed or deleted.
/// </summary>
public sealed class AgreementWorkflowHandler : CatalogEntryHandlerBase<Agreement>
{
    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementCreatedEvent), context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementUpdatedEvent), context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementDeletedEvent), context.Model);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts the agreement workflows when agreements change state, are renewed, amended, topped up, or pass their
/// thresholds.
/// </summary>
public sealed class AgreementWorkflowObserver : IAgreementObserver
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementWorkflowObserver"/> class.
    /// </summary>
    /// <param name="services">The services.</param>
    public AgreementWorkflowObserver(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementExpiringEvent), agreement);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
    {
        var more = new Dictionary<string, object> { ["EntitlementId"] = null, ["Percent"] = percent };
        AgreementEventActivity.Trigger(percent >= 100 ? nameof(AgreementExhaustedEvent) : nameof(AgreementThresholdReachedEvent), agreement, more);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task OnThresholdReachedAsync(Agreement agreement, AgreementEntitlement entitlement, int percent, CancellationToken cancellationToken = default)
    {
        var more = new Dictionary<string, object> { ["EntitlementId"] = entitlement.Id, ["Percent"] = percent };
        AgreementEventActivity.Trigger(percent >= 100 ? nameof(AgreementExhaustedEvent) : nameof(AgreementThresholdReachedEvent), agreement, more);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, AgreementStatus to, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementStatusChangedEvent), agreement, new Dictionary<string, object> { ["FromStatus"] = from.ToString(), ["Status"] = to.ToString() });

        var specific = to switch
        {
            AgreementStatus.Active => nameof(AgreementActivatedEvent),
            AgreementStatus.Paused => nameof(AgreementSuspendedEvent),
            AgreementStatus.Expired => nameof(AgreementExpiredEvent),
            _ => null,
        };

        if (specific is not null)
        {
            AgreementEventActivity.Trigger(specific, agreement, new Dictionary<string, object> { ["Status"] = to.ToString() });
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementRenewedEvent), agreement, new Dictionary<string, object> { ["RenewalId"] = renewal.ItemId, ["RenewalNumber"] = renewal.Number });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task OnAmendedAsync(Agreement agreement, AgreementAmendment amendment, CancellationToken cancellationToken = default)
    {
        // A workflow may send it to anyone, so prices and costs are left out.
        var changes = await _services.GetRequiredService<IAgreementAmendmentService>().DescribeAsync(amendment, includeMoney: false, cancellationToken);

        AgreementEventActivity.Trigger(nameof(AgreementAmendedEvent), agreement, new Dictionary<string, object>
        {
            ["AmendmentId"] = amendment.ItemId,
            ["Sequence"] = amendment.Sequence,
            ["Reason"] = amendment.Reason,
            ["Changes"] = string.Join("; ", changes),
        });
    }

    /// <inheritdoc/>
    public Task OnToppedUpAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementToppedUpEvent), agreement, new Dictionary<string, object>
        {
            ["EntitlementId"] = entitlement.Id,
            ["PurchaseId"] = purchase.Id,
            ["Amount"] = purchase.Amount,
            ["From"] = purchase.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["To"] = purchase.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task OnMilestoneBillableAsync(Agreement agreement, AgreementMilestone milestone, CancellationToken cancellationToken = default)
    {
        AgreementEventActivity.Trigger(nameof(AgreementMilestoneBillableEvent), agreement, new Dictionary<string, object> { ["MilestoneId"] = milestone.Id, ["MilestoneName"] = milestone.Name, ["Amount"] = milestone.Amount });

        return Task.CompletedTask;
    }
}
