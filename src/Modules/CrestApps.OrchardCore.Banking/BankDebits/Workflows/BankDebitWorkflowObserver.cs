using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Starts the workflow events of bank debits.
/// </summary>
internal sealed class BankDebitWorkflowObserver : IBankDebitObserver
{
    private readonly IWorkflowManager _workflowManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitWorkflowObserver"/> class.
    /// </summary>
    /// <param name="workflowManager">The workflow manager.</param>
    public BankDebitWorkflowObserver(IWorkflowManager workflowManager)
    {
        _workflowManager = workflowManager;
    }

    /// <inheritdoc />
    public Task OnChangedAsync(BankDebitChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var name = change.Kind switch
        {
            BankDebitChangeKind.Created => nameof(BankDebitCreatedEvent),
            BankDebitChangeKind.Transmitted => nameof(BankDebitTransmittedEvent),
            BankDebitChangeKind.Cleared => nameof(BankDebitClearedEvent),
            BankDebitChangeKind.Returned => nameof(BankDebitReturnedEvent),
            _ => null,
        };

        return name is null ? Task.CompletedTask : _workflowManager.TriggerEventAsync(name, Input(change), change.Debit.ItemId);
    }

    internal static Dictionary<string, object> Input(BankDebitChange change)
    {
        var debit = change.Debit;

        return new Dictionary<string, object>
        {
            ["DebitId"] = debit.ItemId,
            ["Status"] = debit.Status.ToString(),
            ["PayerKind"] = debit.Payer.Kind,
            ["PayerId"] = debit.Payer.Id,
            ["PayerName"] = debit.PayerName,
            ["Amount"] = debit.Amount,
            ["Currency"] = debit.Currency,
            ["Description"] = debit.Description,
            ["SourceKind"] = debit.Source.Kind,
            ["SourceId"] = debit.Source.Id,
            ["AuthorizationId"] = debit.AuthorizationId,
            ["AccountLastFour"] = debit.AccountLastFour,
            ["TraceNumber"] = debit.Current?.TraceNumber,
            ["FileId"] = debit.Current?.FileId,
            ["ReturnCode"] = debit.ReturnCode,
            ["Failure"] = debit.Failure.ToString(),
            ["NeedsReview"] = debit.NeedsReview,
            ["Actor"] = change.Actor,
        };
    }
}
