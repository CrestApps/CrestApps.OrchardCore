using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

/// <summary>
/// Queues an issued invoice or credit note for the accounting package now. A document queued before is not queued again.
/// </summary>
public sealed class ExportToAccountingTask : AccountingSyncTaskActivity<ExportToAccountingTask>
{
    private readonly IAccountingSyncService _syncService;

    public ExportToAccountingTask(IAccountingSyncService syncService, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ExportToAccountingTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _syncService = syncService;
    }

    public override LocalizedString DisplayText => S["Export to Accounting"];

    public string DocumentKind
    {
        get => GetProperty(() => AccountingSyncConstants.EntryKinds.Invoice);
        set => SetProperty(value);
    }

    public string DocumentId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Queued"]), new Outcome(S["Skipped"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(DocumentId, workflowContext);
        var kind = await EvaluateAsync(DocumentKind, workflowContext);

        var entry = string.IsNullOrEmpty(id)
            ? null
            : string.Equals(kind, AccountingSyncConstants.EntryKinds.CreditNote, StringComparison.OrdinalIgnoreCase)
                ? await _syncService.ExportCreditNoteAsync(id)
                : await _syncService.ExportInvoiceAsync(id);

        if (entry is null)
        {
            return Outcome("Skipped");
        }

        workflowContext.LastResult = entry.ItemId;

        return Outcome("Queued");
    }
}
