using System.Globalization;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Workflows;

/// <summary>
/// A workflow event about the billing of an agreement.
/// </summary>
public abstract class AgreementBillingEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    protected AgreementBillingEventActivity(IStringLocalizer stringLocalizer)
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
}

#pragma warning disable SA1402 // The events are one line each; they read best together.

/// <summary>Starts when an agreement charged automatically has an account with nothing to charge.</summary>
public sealed class AgreementPaymentSetupMissingEvent(IStringLocalizer<AgreementPaymentSetupMissingEvent> stringLocalizer) : AgreementBillingEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementPaymentSetupMissingEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Payment Setup Missing"];
}

/// <summary>Starts when the account of such an agreement can be charged again.</summary>
public sealed class AgreementPaymentSetupCompletedEvent(IStringLocalizer<AgreementPaymentSetupCompletedEvent> stringLocalizer) : AgreementBillingEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementPaymentSetupCompletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Payment Setup Completed"];
}

/// <summary>Starts when an agreement that was paid up has an overdue invoice; input InvoiceId.</summary>
public sealed class AgreementOverdueEvent(IStringLocalizer<AgreementOverdueEvent> stringLocalizer) : AgreementBillingEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementOverdueEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Overdue"];
}

/// <summary>Starts when no invoice of an agreement is overdue any more; input IsPaid tells whether the money came in.</summary>
public sealed class AgreementPaymentsCurrentEvent(IStringLocalizer<AgreementPaymentsCurrentEvent> stringLocalizer) : AgreementBillingEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AgreementPaymentsCurrentEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Agreement Payments Current"];
}

/// <summary>
/// The display driver of the events, which have no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AgreementBillingEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AgreementBillingEventActivity
{
}

/// <summary>
/// Starts the workflows of the billing events.
/// </summary>
internal sealed class AgreementBillingWorkflowObserver : IAgreementBillingObserver
{
    /// <inheritdoc/>
    public Task OnPaymentSetupMissingAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Trigger(nameof(AgreementPaymentSetupMissingEvent), agreement, billing);

    /// <inheritdoc/>
    public Task OnPaymentSetupCompletedAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Trigger(nameof(AgreementPaymentSetupCompletedEvent), agreement, billing);

    /// <inheritdoc/>
    public Task OnOverdueAsync(Agreement agreement, AgreementBillingRecord billing, string invoiceId, CancellationToken cancellationToken = default)
        => Trigger(nameof(AgreementOverdueEvent), agreement, billing, invoiceId);

    /// <inheritdoc/>
    public Task OnPaymentsCurrentAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Trigger(nameof(AgreementPaymentsCurrentEvent), agreement, billing, isPaid: !billing.OverdueEndedUnpaid);

    private static Task Trigger(string name, Agreement agreement, AgreementBillingRecord billing, string invoiceId = null, bool? isPaid = null)
    {
        // The input the events of Agreements have, so one workflow can use either.
        var input = new Dictionary<string, object>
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
            ["CollectionMode"] = billing.CollectionMode.ToString(),
            ["InvoiceId"] = invoiceId,
        };

        if (isPaid is { } paid)
        {
            input["IsPaid"] = paid;
        }

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, agreement.ItemId));

        return Task.CompletedTask;
    }
}

#pragma warning restore SA1402
