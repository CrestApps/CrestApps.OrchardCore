using System.Globalization;
using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Recipes.Workflows;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Parties.Models;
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

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Starts when billing review changed billable items. Input: Action, ItemIds, Count.</summary>
public sealed class BillableItemsReviewedEvent(IStringLocalizer<BillableItemsReviewedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillableItemsReviewedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billable Items Reviewed"];
}

/// <summary>Starts when billing review posted items to draft invoices. Input: InvoiceIds, ItemIds, Count.</summary>
public sealed class BillingPostedEvent(IStringLocalizer<BillingPostedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillingPostedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billing Posted"];
}

/// <summary>Starts when a billing posting rule is created, changed or deleted. Input: RuleId, Name, SourceType, Enabled, Change.</summary>
public sealed class BillingPostingRuleChangedEvent(IStringLocalizer<BillingPostingRuleChangedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillingPostingRuleChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billing Posting Rule Changed"];
}

/// <summary>
/// A billing review task whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class BillingReviewTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewTaskActivity{TActivity}"/> class.
    /// </summary>
    protected BillingReviewTaskActivity(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        Review = review;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>Gets the billing review service.</summary>
    protected IBillingReviewService Review { get; }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Invoicing"];

    /// <summary>Gets or sets the billable items, by id, separated by commas (Liquid).</summary>
    public string Items
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets why (Liquid).</summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Evaluates the items setting into ids.
    /// </summary>
    protected async Task<List<string>> ItemIdsAsync(WorkflowExecutionContext workflowContext)
        => [.. (await EvaluateAsync(Items, workflowContext) ?? string.Empty).Split([',', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>
    /// Gives the outcome of a review result.
    /// </summary>
    protected ActivityExecutionResult OutcomeOf(BillingReviewResult result, WorkflowExecutionContext workflowContext)
    {
        workflowContext.LastResult = result.Changed;

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }
}

/// <summary>Approves billable items for the next posting.</summary>
public sealed class ApproveBillableItemsTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ApproveBillableItemsTask> stringLocalizer)
    : BillingReviewTaskActivity<ApproveBillableItemsTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Approve Billable Items"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => OutcomeOf(await Review.ApproveAsync(await ItemIdsAsync(workflowContext), null), workflowContext);
}

/// <summary>Takes billable items off the bill.</summary>
public sealed class MarkBillableItemsNonBillableTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MarkBillableItemsNonBillableTask> stringLocalizer)
    : BillingReviewTaskActivity<MarkBillableItemsNonBillableTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mark Billable Items Non-Billable"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => OutcomeOf(await Review.MarkNonBillableAsync(await ItemIdsAsync(workflowContext), await EvaluateAsync(Reason, workflowContext), null), workflowContext);
}

/// <summary>Leaves billable items for a later bill.</summary>
public sealed class DeferBillableItemsTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DeferBillableItemsTask> stringLocalizer)
    : BillingReviewTaskActivity<DeferBillableItemsTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Defer Billable Items"];

    /// <summary>Gets or sets the day they come back, yyyy-MM-dd (Liquid).</summary>
    public string Until
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var until = DateOnly.TryParseExact(await EvaluateAsync(Until, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : (DateOnly?)null;

        return OutcomeOf(await Review.DeferAsync(await ItemIdsAsync(workflowContext), until, await EvaluateAsync(Reason, workflowContext), null), workflowContext);
    }
}

/// <summary>Posts the approved billable items up to a cut-off day onto draft invoices.</summary>
public sealed class PostBillingTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<PostBillingTask> stringLocalizer)
    : BillingReviewTaskActivity<PostBillingTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Post Billing"];

    /// <summary>Gets or sets the cut-off day, yyyy-MM-dd (Liquid).</summary>
    public string CutOffDate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the only customer to post, as Kind:Id, such as Account:4x7... (Liquid).</summary>
    public string Party
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Busy"]), new Outcome(S["Failed"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (!DateOnly.TryParseExact(await EvaluateAsync(CutOffDate, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cutOff))
        {
            return Outcome("Failed");
        }

        var result = await Review.PostAsync(new BillingPostRequest
        {
            CutOffDate = cutOff,
            Party = PartyRef.TryParse(await EvaluateAsync(Party, workflowContext), out var party) ? party : default,
        });

        workflowContext.LastResult = result.Invoices.Select(invoice => invoice.InvoiceId).ToList();

        return Outcome(result.Code == BillingPostResult.Busy ? "Busy" : result.Succeeded ? "Done" : "Failed");
    }
}

/// <summary>
/// Shows and edits a billing review task: the settings the task and <see cref="BillingReviewTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class BillingReviewTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, BillingReviewTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<BillingReviewTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(BillingReviewTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    public BillingReviewTaskDisplayDriver(IStringLocalizer<BillingReviewTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<BillingReviewTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, BillingReviewTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(BillingReviewTaskViewModel model, TActivity activity)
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

/// <summary>
/// The settings of the billing review tasks; each task uses the ones it has.
/// </summary>
public class BillingReviewTaskViewModel
{
    /// <summary>Gets or sets the billable items, by id, separated by commas.</summary>
    public string Items { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a day, yyyy-MM-dd.</summary>
    public string Until { get; set; }

    /// <summary>Gets or sets the cut-off day, yyyy-MM-dd.</summary>
    public string CutOffDate { get; set; }

    /// <summary>Gets or sets the customer, as Kind:Id.</summary>
    public string Party { get; set; }
}

/// <summary>
/// Starts the billing review events after billing review's work is saved.
/// </summary>
internal sealed class BillingReviewWorkflowObserver : IBillingReviewObserver
{
    public Task OnReviewedAsync(string action, IReadOnlyList<BillableItem> items, CancellationToken cancellationToken = default)
    {
        var ids = items.Select(item => item.ItemId).ToList();

        Trigger(nameof(BillableItemsReviewedEvent), new Dictionary<string, object>
        {
            ["Action"] = action,
            ["ItemIds"] = ids,
            ["Count"] = ids.Count,
        }, ids.FirstOrDefault());

        return Task.CompletedTask;
    }

    public Task OnPostedAsync(BillingPostResult result, CancellationToken cancellationToken = default)
    {
        var invoices = result.Invoices.Select(invoice => invoice.InvoiceId).ToList();

        Trigger(nameof(BillingPostedEvent), new Dictionary<string, object>
        {
            ["InvoiceIds"] = invoices,
            ["ItemIds"] = result.PostedItemIds.ToList(),
            ["Count"] = result.PostedItemIds.Count,
        }, invoices.FirstOrDefault());

        return Task.CompletedTask;
    }

    internal static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));
}

/// <summary>
/// Starts <see cref="BillingPostingRuleChangedEvent"/> after a posting rule is saved or deleted.
/// </summary>
internal sealed class BillingPostingRuleWorkflowHandler : CatalogEntryHandlerBase<BillingPostingRule>
{
    public override Task CreatedAsync(CreatedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(BillingPostingRule rule, string change)
    {
        BillingReviewWorkflowObserver.Trigger(nameof(BillingPostingRuleChangedEvent), new Dictionary<string, object>
        {
            ["RuleId"] = rule.ItemId,
            ["Name"] = rule.Name,
            ["SourceType"] = rule.SourceType,
            ["Enabled"] = rule.Enabled,
            ["Change"] = change,
        }, rule.ItemId);

        return Task.CompletedTask;
    }
}

internal sealed class BillableItemsReviewedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillableItemsReviewedEvent);

    protected override string DisplayText => "Billable Items Reviewed";

    protected override string Description => "Starts when billing review approves, adjusts, defers, reopens, reverses or takes billable items off the bill. Input: Action, ItemIds and Count.";
}

internal sealed class BillingPostedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillingPostedEvent);

    protected override string DisplayText => "Billing Posted";

    protected override string Description => "Starts when billing review posts approved items onto draft invoices. Input: InvoiceIds, ItemIds and Count.";
}

internal sealed class BillingPostingRuleChangedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillingPostingRuleChangedEvent);

    protected override string DisplayText => "Billing Posting Rule Changed";

    protected override string Description => "Starts when a billing posting rule is created, changed or deleted. Input: RuleId, Name, SourceType, Enabled and Change.";
}

/// <summary>
/// Describes a billing review task to CrestApps Recipes.
/// </summary>
internal abstract class BillingReviewTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Invoicing";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}

internal sealed class ApproveBillableItemsTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(ApproveBillableItemsTask);

    protected override string DisplayText => "Approve Billable Items";

    protected override string Description => "Approves billable items for the next posting.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas."))];
}

internal sealed class MarkBillableItemsNonBillableTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(MarkBillableItemsNonBillableTask);

    protected override string DisplayText => "Mark Billable Items Non-Billable";

    protected override string Description => "Takes billable items off the bill, with the reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas.")), ("Reason", Text("Why."))];
}

internal sealed class DeferBillableItemsTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(DeferBillableItemsTask);

    protected override string DisplayText => "Defer Billable Items";

    protected override string Description => "Leaves billable items for a later bill, until a day or until they are reopened.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas.")), ("Until", Text("The day they come back, yyyy-MM-dd.")), ("Reason", Text("Why."))];
}

internal sealed class PostBillingTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(PostBillingTask);

    protected override string DisplayText => "Post Billing";

    protected override string Description => "Posts the approved billable items up to a cut-off day onto draft invoices.";

    protected override IEnumerable<string> Outcomes => ["Done", "Busy", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("CutOffDate", Text("The cut-off day, yyyy-MM-dd.")), ("Party", Text("The only customer to post, as Kind:Id; empty for every customer."))];
}
