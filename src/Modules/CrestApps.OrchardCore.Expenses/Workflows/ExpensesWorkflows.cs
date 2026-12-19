using System.Globalization;
using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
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

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// An event of Expenses: it has no settings and one outcome.
/// </summary>
public abstract class ExpensesEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ExpensesEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Expenses"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>Starts when an expense report is submitted.</summary>
public sealed class ExpenseReportSubmittedEvent(IStringLocalizer<ExpenseReportSubmittedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportSubmittedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Submitted"];
}

/// <summary>Starts when an expense report is approved.</summary>
public sealed class ExpenseReportApprovedEvent(IStringLocalizer<ExpenseReportApprovedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportApprovedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Approved"];
}

/// <summary>Starts when an expense report is rejected.</summary>
public sealed class ExpenseReportRejectedEvent(IStringLocalizer<ExpenseReportRejectedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportRejectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Rejected"];
}

/// <summary>Starts when an expense report is marked reimbursed.</summary>
public sealed class ExpenseReportReimbursedEvent(IStringLocalizer<ExpenseReportReimbursedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportReimbursedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Reimbursed"];
}

/// <summary>Starts when an expense category is added, changed or removed.</summary>
public sealed class ExpenseCategoryChangedEvent(IStringLocalizer<ExpenseCategoryChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseCategoryChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Category Changed"];
}

/// <summary>Starts when an expense policy is added, changed or removed.</summary>
public sealed class ExpensePolicyChangedEvent(IStringLocalizer<ExpensePolicyChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpensePolicyChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Policy Changed"];
}

/// <summary>Starts when a mileage rate is added, changed or removed.</summary>
public sealed class MileageRateChangedEvent(IStringLocalizer<MileageRateChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(MileageRateChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mileage Rate Changed"];
}

/// <summary>
/// A task of Expenses whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ExpensesTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ExpensesTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Expenses"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when empty.</returns>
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
    /// Ends the task with what a report command did.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>Done, or Refused with the reasons as the last result.</returns>
    protected ActivityExecutionResult Done(ExpenseResult result, WorkflowExecutionContext workflowContext)
    {
        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Refused");
        }

        workflowContext.LastResult = result.Report.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Approves a submitted expense report, optionally rejecting some of its items.
/// </summary>
public sealed class ApproveExpenseReportTask : ExpensesTaskActivity<ApproveExpenseReportTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApproveExpenseReportTask"/> class.
    /// </summary>
    public ApproveExpenseReportTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ApproveExpenseReportTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Approve Expense Report"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the ids of the items to reject, separated by commas (Liquid).</summary>
    public string RejectedItems
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var reportId = await EvaluateAsync(Report, workflowContext);

        if (await _reports.FindAsync(reportId) is null)
        {
            return Outcome("NotFound");
        }

        var rejected = (await EvaluateAsync(RejectedItems, workflowContext))?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

        return Done(await _reports.ApproveAsync(reportId, S["Workflow"], rejected), workflowContext);
    }
}

/// <summary>
/// Rejects a submitted expense report.
/// </summary>
public sealed class RejectExpenseReportTask : ExpensesTaskActivity<RejectExpenseReportTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectExpenseReportTask"/> class.
    /// </summary>
    public RejectExpenseReportTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RejectExpenseReportTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Reject Expense Report"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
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
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var reportId = await EvaluateAsync(Report, workflowContext);

        if (await _reports.FindAsync(reportId) is null)
        {
            return Outcome("NotFound");
        }

        return Done(await _reports.RejectAsync(reportId, S["Workflow"], await EvaluateAsync(Reason, workflowContext)), workflowContext);
    }
}

/// <summary>
/// Marks an approved expense report reimbursed.
/// </summary>
public sealed class MarkExpenseReportReimbursedTask : ExpensesTaskActivity<MarkExpenseReportReimbursedTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkExpenseReportReimbursedTask"/> class.
    /// </summary>
    public MarkExpenseReportReimbursedTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MarkExpenseReportReimbursedTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mark Expense Report Reimbursed"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the payment that paid it back (Liquid).</summary>
    public string Reference
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var reportId = await EvaluateAsync(Report, workflowContext);

        if (await _reports.FindAsync(reportId) is null)
        {
            return Outcome("NotFound");
        }

        var marked = await _reports.MarkReimbursedAsync([reportId], await EvaluateAsync(Reference, workflowContext));

        if (marked.Count == 0)
        {
            return Outcome("Refused");
        }

        workflowContext.LastResult = reportId;

        return Outcome("Done");
    }
}

/// <summary>
/// Turns an expense category or policy on or off.
/// </summary>
public sealed class SetExpenseCategoryEnabledTask : ExpensesTaskActivity<SetExpenseCategoryEnabledTask>
{
    private readonly ExpenseCategoryStore _categories;
    private readonly ICatalogManager<ExpenseCategory> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetExpenseCategoryEnabledTask"/> class.
    /// </summary>
    public SetExpenseCategoryEnabledTask(ExpenseCategoryStore categories, ICatalogManager<ExpenseCategory> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetExpenseCategoryEnabledTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _categories = categories;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Expense Category Enabled"];

    /// <summary>Gets or sets the category, by id or name (Liquid).</summary>
    public string ExpenseCategory
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether it can be chosen: true or false (Liquid).</summary>
    public string Enabled
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ExpenseCategory, workflowContext);
        var category = string.IsNullOrEmpty(key) ? null : await _categories.FindByIdAsync(key) ?? await _categories.FindByNameAsync(key);

        if (category is null)
        {
            return Outcome("NotFound");
        }

        category.Enabled = !bool.TryParse(await EvaluateAsync(Enabled, workflowContext), out var enabled) || enabled;
        await _manager.UpdateAsync(category);
        workflowContext.LastResult = category.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Adds a mileage rate that takes effect on a day.
/// </summary>
public sealed class AddMileageRateTask : ExpensesTaskActivity<AddMileageRateTask>
{
    private readonly ICatalogManager<MileageRate> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="AddMileageRateTask"/> class.
    /// </summary>
    public AddMileageRateTask(ICatalogManager<MileageRate> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AddMileageRateTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Add Mileage Rate"];

    /// <summary>Gets or sets the rate's name (Liquid).</summary>
    public string RateName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the rate per unit (Liquid).</summary>
    public string Rate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the currency (Liquid).</summary>
    public string Currency
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the first day, yyyy-MM-dd (Liquid).</summary>
    public string EffectiveFrom
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (!decimal.TryParse(await EvaluateAsync(Rate, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)
            || !DateOnly.TryParseExact(await EvaluateAsync(EffectiveFrom, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            return Outcome("Refused");
        }

        var mileageRate = await _manager.NewAsync();
        mileageRate.Name = await EvaluateAsync(RateName, workflowContext);
        mileageRate.RatePerUnit = rate;
        mileageRate.Currency = await EvaluateAsync(Currency, workflowContext);
        mileageRate.EffectiveFrom = from;

        var validation = await _manager.ValidateAsync(mileageRate);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Refused");
        }

        await _manager.CreateAsync(mileageRate);
        workflowContext.LastResult = mileageRate.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Shows an Expenses event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ExpensesEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ExpensesEventActivity
{
}

/// <summary>
/// Shows and edits an Expenses task: the settings the task and <see cref="ExpensesTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class ExpensesTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, ExpensesTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<ExpensesTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(ExpensesTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ExpensesTaskDisplayDriver(IStringLocalizer<ExpensesTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<ExpensesTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, ExpensesTaskViewModel model)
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
    protected override void UpdateActivity(ExpensesTaskViewModel model, TActivity activity)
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
/// The settings of the Expenses tasks; each task uses the ones it has.
/// </summary>
public class ExpensesTaskViewModel
{
    /// <summary>Gets or sets the report's id.</summary>
    public string Report { get; set; }

    /// <summary>Gets or sets the ids of items to reject.</summary>
    public string RejectedItems { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a payment reference.</summary>
    public string Reference { get; set; }

    /// <summary>Gets or sets an expense category, by id or name.</summary>
    public string ExpenseCategory { get; set; }

    /// <summary>Gets or sets whether something is on: true or false.</summary>
    public string Enabled { get; set; }

    /// <summary>Gets or sets a mileage rate's name.</summary>
    public string RateName { get; set; }

    /// <summary>Gets or sets a rate.</summary>
    public string Rate { get; set; }

    /// <summary>Gets or sets a currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets a first day, yyyy-MM-dd.</summary>
    public string EffectiveFrom { get; set; }
}

/// <summary>
/// Starts an Expenses event after the current unit of work.
/// </summary>
internal static class ExpensesWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));

    // Ids and what describes the report, and its totals: approvers' workflows route on the amount.
    public static Dictionary<string, object> Of(ExpenseReport report)
        => new()
        {
            ["ReportId"] = report.ItemId,
            ["Number"] = report.Number,
            ["Title"] = report.Title,
            ["UserId"] = report.UserId,
            ["UserName"] = report.UserName,
            ["Status"] = report.Status.ToString(),
            ["Currency"] = report.Currency,
            ["Total"] = report.Total,
            ["Reimbursable"] = report.Reimbursable,
            ["HasPolicyExceptions"] = report.HasPolicyExceptions,
        };
}

/// <summary>
/// Starts the expense report events once each change is saved.
/// </summary>
internal sealed class ExpenseReportWorkflowObserver : IExpenseObserver
{
    public Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Trigger(nameof(ExpenseReportSubmittedEvent), report);

    public Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Trigger(nameof(ExpenseReportApprovedEvent), report);

    public Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var input = ExpensesWorkflowTrigger.Of(report);
        input["Reason"] = report.RejectionReason;
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseReportRejectedEvent), input, report.ItemId);

        return Task.CompletedTask;
    }

    public Task OnReimbursedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var input = ExpensesWorkflowTrigger.Of(report);
        input["Reference"] = report.ReimbursementReference;
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseReportReimbursedEvent), input, report.ItemId);

        return Task.CompletedTask;
    }

    private static Task Trigger(string eventName, ExpenseReport report)
    {
        ExpensesWorkflowTrigger.Trigger(eventName, ExpensesWorkflowTrigger.Of(report), report.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="ExpenseCategoryChangedEvent"/> when a category is added, changed or removed.
/// </summary>
internal sealed class ExpenseCategoryWorkflowHandler : CatalogEntryHandlerBase<ExpenseCategory>
{
    public override Task CreatedAsync(CreatedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ExpenseCategory category, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseCategoryChangedEvent), new Dictionary<string, object>
        {
            ["CategoryId"] = category.ItemId,
            ["Name"] = category.Name,
            ["Kind"] = category.Kind.ToString(),
            ["Enabled"] = category.Enabled,
            ["Change"] = change,
        }, category.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="ExpensePolicyChangedEvent"/> when a policy is added, changed or removed.
/// </summary>
internal sealed class ExpensePolicyWorkflowHandler : CatalogEntryHandlerBase<ExpensePolicy>
{
    public override Task CreatedAsync(CreatedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ExpensePolicy policy, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(ExpensePolicyChangedEvent), new Dictionary<string, object>
        {
            ["PolicyId"] = policy.ItemId,
            ["Name"] = policy.Name,
            ["CategoryId"] = policy.CategoryId,
            ["Enabled"] = policy.Enabled,
            ["Change"] = change,
        }, policy.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="MileageRateChangedEvent"/> when a mileage rate is added, changed or removed.
/// </summary>
internal sealed class MileageRateWorkflowHandler : CatalogEntryHandlerBase<MileageRate>
{
    public override Task CreatedAsync(CreatedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(MileageRate rate, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(MileageRateChangedEvent), new Dictionary<string, object>
        {
            ["MileageRateId"] = rate.ItemId,
            ["Name"] = rate.Name,
            ["EffectiveFrom"] = rate.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["RatePerUnit"] = rate.RatePerUnit,
            ["Unit"] = rate.Unit,
            ["Currency"] = rate.Currency,
            ["Change"] = change,
        }, rate.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes an Expenses event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class ExpensesEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Expenses";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes an Expenses task to CrestApps Recipes.
/// </summary>
internal abstract class ExpensesTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Expenses";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}

internal sealed class ExpenseReportSubmittedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportSubmittedEvent);

    protected override string DisplayText => "Expense Report Submitted";

    protected override string Description => "Starts when an expense report is submitted. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total, Reimbursable and HasPolicyExceptions.";
}

internal sealed class ExpenseReportApprovedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportApprovedEvent);

    protected override string DisplayText => "Expense Report Approved";

    protected override string Description => "Starts when an expense report is approved. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total, Reimbursable and HasPolicyExceptions.";
}

internal sealed class ExpenseReportRejectedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportRejectedEvent);

    protected override string DisplayText => "Expense Report Rejected";

    protected override string Description => "Starts when an expense report is rejected. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total and Reason.";
}

internal sealed class ExpenseReportReimbursedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportReimbursedEvent);

    protected override string DisplayText => "Expense Report Reimbursed";

    protected override string Description => "Starts when an expense report is marked reimbursed. Input: ReportId, Number, Title, UserId, UserName, Currency, Reimbursable and Reference.";
}

internal sealed class ExpenseCategoryChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseCategoryChangedEvent);

    protected override string DisplayText => "Expense Category Changed";

    protected override string Description => "Starts when an expense category is added, changed or removed. Input: CategoryId, Name, Kind, Enabled and Change (Created, Updated or Deleted).";
}

internal sealed class ExpensePolicyChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpensePolicyChangedEvent);

    protected override string DisplayText => "Expense Policy Changed";

    protected override string Description => "Starts when an expense policy is added, changed or removed. Input: PolicyId, Name, CategoryId, Enabled and Change (Created, Updated or Deleted).";
}

internal sealed class MileageRateChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(MileageRateChangedEvent);

    protected override string DisplayText => "Mileage Rate Changed";

    protected override string Description => "Starts when a mileage rate is added, changed or removed. Input: MileageRateId, Name, EffectiveFrom, RatePerUnit, Unit, Currency and Change (Created, Updated or Deleted).";
}

internal sealed class ApproveExpenseReportTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(ApproveExpenseReportTask);

    protected override string DisplayText => "Approve Expense Report";

    protected override string Description => "Approves a submitted expense report, rejecting the items named.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("RejectedItems", Text("The ids of the items to reject, separated by commas.")),
        ];
}

internal sealed class RejectExpenseReportTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(RejectExpenseReportTask);

    protected override string DisplayText => "Reject Expense Report";

    protected override string Description => "Rejects a submitted expense report; its person can change and submit it again.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("Reason", Text("Why it is rejected.")),
        ];
}

internal sealed class MarkExpenseReportReimbursedTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(MarkExpenseReportReimbursedTask);

    protected override string DisplayText => "Mark Expense Report Reimbursed";

    protected override string Description => "Records that an approved expense report was paid back.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("Reference", Text("The payment, export or pay run that paid it back.")),
        ];
}

internal sealed class SetExpenseCategoryEnabledTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(SetExpenseCategoryEnabledTask);

    protected override string DisplayText => "Set Expense Category Enabled";

    protected override string Description => "Turns an expense category on or off.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("ExpenseCategory", Text("The category, by id or name.")),
            ("Enabled", Text("true or false.")),
        ];
}

internal sealed class AddMileageRateTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(AddMileageRateTask);

    protected override string DisplayText => "Add Mileage Rate";

    protected override string Description => "Adds a mileage rate that takes effect on a day.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("RateName", Text("The rate's name.")),
            ("Rate", Text("The amount per unit of distance.")),
            ("Currency", Text("The currency, such as USD.")),
            ("EffectiveFrom", Text("The first day, yyyy-MM-dd.")),
        ];
}
