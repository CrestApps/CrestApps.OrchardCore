using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts the estimate workflow events after the request's work is saved.
/// </summary>
internal sealed class EstimateWorkflowObserver : IEstimateObserver
{
    private readonly IWorkflowManager _workflowManager;

    public EstimateWorkflowObserver(IWorkflowManager workflowManager)
    {
        _workflowManager = workflowManager;
    }

    public Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateSentEvent), estimate);

    public Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateAcceptedEvent), estimate);

    public Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateDeclinedEvent), estimate);

    public Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateExpiredEvent), estimate);

    public Task ApprovalRequestedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateApprovalRequestedEvent), estimate);

    public Task ApprovalDecidedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateApprovalDecidedEvent), estimate);

    public Task SectionConvertedAsync(Estimate estimate, EstimateConversionRecord conversion, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EstimateSectionConvertedEvent), estimate, conversion);

    private Task TriggerAsync(string eventName, Estimate estimate, EstimateConversionRecord conversion = null)
    {
        var input = EstimateWorkflowInput.ToDictionary(estimate);

        if (conversion is not null)
        {
            input["SectionId"] = conversion.SectionId;
            input["Target"] = conversion.Target;
            input["TargetRef"] = conversion.TargetRef;
        }

        var correlationId = estimate.ItemId;

        if (ShellScope.Current is null)
        {
            return _workflowManager.TriggerEventAsync(eventName, input, correlationId);
        }

        DeferredWork.Add(InvoiceWorkflowObserver.WorkName, scope => scope.ServiceProvider
            .GetRequiredService<IWorkflowManager>()
            .TriggerEventAsync(eventName, input, correlationId));

        return Task.CompletedTask;
    }
}
