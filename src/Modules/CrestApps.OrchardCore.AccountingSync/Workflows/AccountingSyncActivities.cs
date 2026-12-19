using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public abstract class AccountingSyncEventActivity : EventActivity
{
    protected AccountingSyncEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected IStringLocalizer S { get; }

    public override LocalizedString Category => S["Accounting"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

public sealed class AccountingDocumentExportedEvent : AccountingSyncEventActivity
{
    public AccountingDocumentExportedEvent(IStringLocalizer<AccountingDocumentExportedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingDocumentExportedEvent);

    public override LocalizedString DisplayText => S["Accounting Document Exported"];
}

public sealed class AccountingPaymentImportedEvent : AccountingSyncEventActivity
{
    public AccountingPaymentImportedEvent(IStringLocalizer<AccountingPaymentImportedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingPaymentImportedEvent);

    public override LocalizedString DisplayText => S["Accounting Payment Imported"];
}

public sealed class AccountingSyncFailedEvent : AccountingSyncEventActivity
{
    public AccountingSyncFailedEvent(IStringLocalizer<AccountingSyncFailedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingSyncFailedEvent);

    public override LocalizedString DisplayText => S["Accounting Sync Failed"];
}

public sealed class AccountingMappingChangedEvent : AccountingSyncEventActivity
{
    public AccountingMappingChangedEvent(IStringLocalizer<AccountingMappingChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingMappingChangedEvent);

    public override LocalizedString DisplayText => S["Accounting Mapping Changed"];
}

public abstract class AccountingSyncTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    protected AccountingSyncTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    protected IStringLocalizer S { get; }

    public override LocalizedString Category => S["Accounting"];

    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}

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

/// <summary>
/// Sends again a sync log entry that failed or waits.
/// </summary>
public sealed class RetryAccountingSyncTask : AccountingSyncTaskActivity<RetryAccountingSyncTask>
{
    private readonly IAccountingSyncService _syncService;

    public RetryAccountingSyncTask(IAccountingSyncService syncService, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RetryAccountingSyncTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _syncService = syncService;
    }

    public override LocalizedString DisplayText => S["Retry Accounting Sync"];

    public string EntryId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Retried"]), new Outcome(S["NotRetried"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(EntryId, workflowContext);

        return Outcome(!string.IsNullOrEmpty(id) && await _syncService.RetryAsync(id) ? "Retried" : "NotRetried");
    }
}

public sealed class AccountingSyncEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AccountingSyncEventActivity
{
}

public sealed class AccountingSyncTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, AccountingSyncTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<AccountingSyncTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(AccountingSyncTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    public AccountingSyncTaskDisplayDriver(IStringLocalizer<AccountingSyncTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<AccountingSyncTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    protected override void EditActivity(TActivity activity, AccountingSyncTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    protected override void UpdateActivity(AccountingSyncTaskViewModel model, TActivity activity)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { CanWrite: true } target)
            {
                target.SetValue(activity, property.GetValue(model));
            }
        }
    }
}

public class AccountingSyncTaskViewModel
{
    public string DocumentKind { get; set; }

    public string DocumentId { get; set; }

    public string EntryId { get; set; }
}

/// <summary>
/// Starts the accounting workflows when an entry is done or given up, or a payment is recorded.
/// </summary>
internal sealed class AccountingSyncWorkflowObserver : IAccountingSyncObserver
{
    public Task CompletedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry.Kind == AccountingSyncConstants.EntryKinds.Payment)
        {
            return Task.CompletedTask;
        }

        return TriggerAsync(nameof(AccountingDocumentExportedEvent), entry.ItemId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["Kind"] = entry.Kind,
            ["LocalId"] = entry.LocalId,
            ["LocalNumber"] = entry.LocalNumber,
            ["ExternalId"] = entry.ExternalId,
            ["ExternalNumber"] = entry.ExternalNumber,
            ["Amount"] = entry.Amount,
            ["Currency"] = entry.Currency,
        });
    }

    public Task PaymentImportedAsync(AccountingSyncEntry entry, AccountingPayment payment, string invoiceId, decimal amount, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AccountingPaymentImportedEvent), invoiceId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["InvoiceId"] = invoiceId,
            ["PaymentId"] = payment.ExternalId,
            ["Reference"] = payment.Reference,
            ["Amount"] = amount,
            ["Currency"] = payment.Currency,
        });

    public Task FailedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(AccountingSyncFailedEvent), entry.ItemId, new Dictionary<string, object>
        {
            ["EntryId"] = entry.ItemId,
            ["Provider"] = entry.ProviderName,
            ["Kind"] = entry.Kind,
            ["LocalId"] = entry.LocalId,
            ["LocalNumber"] = entry.LocalNumber,
            ["Error"] = entry.LastError,
        });

    private static Task TriggerAsync(string name, string correlationId, IDictionary<string, object> input)
    {
        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, correlationId));
        }

        return Task.CompletedTask;
    }
}

internal sealed class AccountingMappingWorkflowHandler : CatalogEntryHandlerBase<AccountingMapping>
{
    public override Task CreatedAsync(CreatedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Deleted");

    private static Task TriggerAsync(AccountingMapping mapping, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["Provider"] = mapping.ProviderName,
            ["Kind"] = mapping.Kind,
            ["LocalId"] = mapping.LocalId,
            ["ExternalId"] = mapping.ExternalId,
            ["Change"] = change,
        };

        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(AccountingMappingChangedEvent), input, mapping.ItemId));
        }

        return Task.CompletedTask;
    }
}

internal sealed class AccountingDocumentExportedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingDocumentExportedEvent);

    protected override string DisplayText => "Accounting Document Exported";

    protected override string Description => "Starts when an invoice, a credit note or a prepaid release is created in the accounting package. Input: EntryId, Provider, Kind, LocalId, LocalNumber, ExternalId, ExternalNumber, Amount and Currency.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AccountingPaymentImportedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingPaymentImportedEvent);

    protected override string DisplayText => "Accounting Payment Imported";

    protected override string Description => "Starts when a payment recorded in the accounting package is recorded on its invoice. Input: EntryId, Provider, InvoiceId, PaymentId, Reference, Amount and Currency.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AccountingSyncFailedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingSyncFailedEvent);

    protected override string DisplayText => "Accounting Sync Failed";

    protected override string Description => "Starts when a sync log entry is given up after its attempts or refused by the accounting package. Input: EntryId, Provider, Kind, LocalId, LocalNumber and Error.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AccountingMappingChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingMappingChangedEvent);

    protected override string DisplayText => "Accounting Mapping Changed";

    protected override string Description => "Starts when an accounting mapping is added, changed or removed. Input: MappingId, Provider, Kind, LocalId, ExternalId and Change (Created, Updated or Deleted).";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class ExportToAccountingTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ExportToAccountingTask);

    protected override string DisplayText => "Export to Accounting";

    protected override string Description => "Queues an issued invoice or credit note for the accounting package now. A document queued before is not queued again.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Queued", "Skipped"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("DocumentKind", WorkflowActivitySchemaBuilders.String("Invoice or CreditNote. A plain string that supports Liquid."));
        yield return ("DocumentId", WorkflowActivitySchemaBuilders.String("The id of the invoice or credit note. A plain string that supports Liquid."));
    }
}

internal sealed class RetryAccountingSyncTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RetryAccountingSyncTask);

    protected override string DisplayText => "Retry Accounting Sync";

    protected override string Description => "Sends again a sync log entry that failed or waits.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Retried", "NotRetried"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("EntryId", WorkflowActivitySchemaBuilders.String("The id of the sync log entry. A plain string that supports Liquid."));
    }
}
