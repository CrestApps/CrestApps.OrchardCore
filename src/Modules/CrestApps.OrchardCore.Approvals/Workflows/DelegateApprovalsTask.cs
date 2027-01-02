using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Users;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Approvals.Workflows;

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
