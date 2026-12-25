using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Users;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// A workflow event about approval delegations. Input: DelegationId, DelegatorUserId, DelegatorName, DelegateUserId,
/// DelegateName, StartsOn and EndsOn (yyyy-MM-dd), Types (comma separated) and Note.
/// </summary>
public abstract class ApprovalDelegationEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ApprovalDelegationEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Approvals"];

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc />
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    /// <summary>
    /// Gets the input a delegation event starts with.
    /// </summary>
    /// <param name="delegation">The delegation.</param>
    /// <returns>The input.</returns>
    public static Dictionary<string, object> Input(ApprovalDelegation delegation)
        => new()
        {
            ["DelegationId"] = delegation.ItemId,
            ["DelegatorUserId"] = delegation.DelegatorUserId,
            ["DelegatorName"] = delegation.DelegatorName,
            ["DelegateUserId"] = delegation.DelegateUserId,
            ["DelegateName"] = delegation.DelegateName,
            ["StartsOn"] = delegation.StartsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["EndsOn"] = delegation.EndsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Types"] = string.Join(",", delegation.Types ?? []),
            ["Note"] = delegation.Note,
        };
}

/// <summary>
/// Starts when an approver's approvals are handed to a delegate.
/// </summary>
public sealed class ApprovalDelegationCreatedEvent : ApprovalDelegationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationCreatedEvent(IStringLocalizer<ApprovalDelegationCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(ApprovalDelegationCreatedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Approval Delegation Created"];
}

/// <summary>
/// Starts when a delegation is removed.
/// </summary>
public sealed class ApprovalDelegationRemovedEvent : ApprovalDelegationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationRemovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationRemovedEvent(IStringLocalizer<ApprovalDelegationRemovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(ApprovalDelegationRemovedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Approval Delegation Removed"];
}

/// <summary>
/// Shows a delegation event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ApprovalDelegationEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ApprovalDelegationEventActivity
{
}

/// <summary>
/// Hands an approver's approvals to a delegate for some days, such as from a leave request workflow. Its fields are
/// Liquid; a person is a user name or a user id, a day is yyyy-MM-dd. Writes the delegation's id to the output
/// <c>ApprovalDelegationId</c>.
/// </summary>
public sealed class DelegateApprovalsTask : TaskActivity<DelegateApprovalsTask>
{
    private readonly ICatalogManager<ApprovalDelegation> _delegations;
    private readonly UserManager<IUser> _userManager;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DelegateApprovalsTask"/> class.
    /// </summary>
    public DelegateApprovalsTask(
        ICatalogManager<ApprovalDelegation> delegations,
        UserManager<IUser> userManager,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<DelegateApprovalsTask> stringLocalizer)
    {
        _delegations = delegations;
        _userManager = userManager;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Delegate Approvals"];

    /// <inheritdoc />
    public override LocalizedString Category => S["Approvals"];

    /// <summary>
    /// Gets or sets whose approvals are handed over (Liquid).
    /// </summary>
    public string Approver
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets who decides in their place (Liquid).
    /// </summary>
    public string Delegate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the first day, yyyy-MM-dd (Liquid).
    /// </summary>
    public string StartsOn
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the last day, yyyy-MM-dd (Liquid).
    /// </summary>
    public string EndsOn
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the approval types, separated by commas; empty for every type (Liquid).
    /// </summary>
    public string Types
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the note (Liquid).
    /// </summary>
    public string Note
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var approver = await FindUserAsync(await EvaluateAsync(Approver, workflowContext));
        var delegateUser = await FindUserAsync(await EvaluateAsync(Delegate, workflowContext));

        if (approver is null || delegateUser is null)
        {
            workflowContext.LastResult = S["The approver or the delegate doesn't exist."].Value;

            return Outcome("Failed");
        }

        var delegation = await _delegations.NewAsync();

        delegation.DelegatorUserId = await _userManager.GetUserIdAsync(approver);
        delegation.DelegatorName = approver.UserName;
        delegation.DelegateUserId = await _userManager.GetUserIdAsync(delegateUser);
        delegation.DelegateName = delegateUser.UserName;
        delegation.StartsOn = Day(await EvaluateAsync(StartsOn, workflowContext));
        delegation.EndsOn = Day(await EvaluateAsync(EndsOn, workflowContext));
        delegation.Types = [.. (await EvaluateAsync(Types, workflowContext) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
        delegation.Note = await EvaluateAsync(Note, workflowContext);

        var validation = await _delegations.ValidateAsync(delegation);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Failed");
        }

        await _delegations.CreateAsync(delegation);

        workflowContext.Output["ApprovalDelegationId"] = delegation.ItemId;
        workflowContext.LastResult = delegation.ItemId;

        return Outcome("Done");
    }

    private async Task<IUser> FindUserAsync(string value)
        => string.IsNullOrEmpty(value) ? null : await _userManager.FindByNameAsync(value) ?? await _userManager.FindByIdAsync(value);

    private static DateOnly Day(string value)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : default;

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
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
/// The editor of <see cref="DelegateApprovalsTask"/>.
/// </summary>
public sealed class DelegateApprovalsTaskDisplayDriver : ActivityDisplayDriver<DelegateApprovalsTask, DelegateApprovalsTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<DelegateApprovalsTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DelegateApprovalsTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DelegateApprovalsTaskDisplayDriver(IStringLocalizer<DelegateApprovalsTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(DelegateApprovalsTask activity, BuildEditorContext context)
        => Initialize<DelegateApprovalsTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(DelegateApprovalsTask activity, DelegateApprovalsTaskViewModel model)
    {
        model.Approver = activity.Approver;
        model.Delegate = activity.Delegate;
        model.StartsOn = activity.StartsOn;
        model.EndsOn = activity.EndsOn;
        model.Types = activity.Types;
        model.Note = activity.Note;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(DelegateApprovalsTaskViewModel model, DelegateApprovalsTask activity)
    {
        activity.Approver = model.Approver?.Trim();
        activity.Delegate = model.Delegate?.Trim();
        activity.StartsOn = model.StartsOn?.Trim();
        activity.EndsOn = model.EndsOn?.Trim();
        activity.Types = model.Types?.Trim();
        activity.Note = model.Note?.Trim();
    }
}

/// <summary>
/// The Liquid fields of <see cref="DelegateApprovalsTask"/>.
/// </summary>
public class DelegateApprovalsTaskViewModel
{
    /// <summary>
    /// Gets or sets whose approvals are handed over.
    /// </summary>
    public string Approver { get; set; }

    /// <summary>
    /// Gets or sets who decides in their place.
    /// </summary>
    public string Delegate { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public string StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public string EndsOn { get; set; }

    /// <summary>
    /// Gets or sets the approval types.
    /// </summary>
    public string Types { get; set; }

    /// <summary>
    /// Gets or sets the note.
    /// </summary>
    public string Note { get; set; }
}

/// <summary>
/// Starts the delegation workflow events when a delegation is added or removed, after the work commits.
/// </summary>
public sealed class ApprovalDelegationWorkflowHandler : CatalogEntryHandlerBase<ApprovalDelegation>
{
    /// <inheritdoc />
    public override Task CreatedAsync(CreatedContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(ApprovalDelegationCreatedEvent), context.Model);

    /// <inheritdoc />
    public override Task DeletedAsync(DeletedContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(ApprovalDelegationRemovedEvent), context.Model);

    private static Task TriggerAsync(string name, ApprovalDelegation delegation)
    {
        var input = ApprovalDelegationEventActivity.Input(delegation);

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, delegation.ItemId));

        return Task.CompletedTask;
    }
}
