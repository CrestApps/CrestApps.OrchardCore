using System.Globalization;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Agreements.Workflows;

/// <summary>
/// A workflow task that runs a command on an agreement. Its settings are Liquid; it ends Done or Failed, with the errors
/// in the last result. Nobody signed in, it acts for the site, whose administrator made the workflow; otherwise it may do
/// what the user may.
/// </summary>
/// <remarks>
/// A workflow that anyone can start, such as from a public URL, therefore changes agreements for them too, and may have a
/// customer charged: it must check who calls it before this task.
/// </remarks>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class AgreementTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IServiceProvider _services;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    protected AgreementTaskActivity(IServiceProvider services, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _services = services;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Agreements"];

    /// <summary>
    /// Gets or sets the agreement, as Liquid.
    /// </summary>
    public string AgreementId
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
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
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
    /// Runs a command on an agreement, for the user who is signed in or else for the site.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>Its result.</returns>
    protected async Task<AgreementCommandResult> RunAsync(Func<Task<AgreementCommandResult>> command)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var asSite = _services.GetRequiredService<AgreementChanges>().ActAsSiteUnlessSignedIn();

        return await command();
    }

    /// <summary>
    /// Ends the task by a command's result.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The outcome.</returns>
    protected ActivityExecutionResult Finish(AgreementCommandResult result, WorkflowExecutionContext workflowContext)
    {
        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Failed");
        }

        workflowContext.LastResult = result.Created?.ItemId ?? result.Agreement?.ItemId;

        if (result.Created is not null)
        {
            workflowContext.Output["AgreementId"] = result.Created.ItemId;
        }

        if (result.NoLongerRenews is { } renewed)
        {
            workflowContext.Output["NoLongerRenewsId"] = renewed.ItemId;
            workflowContext.Output["Message"] = S["The agreement {0} no longer renews on its own, because its renewal {1} was canceled before it started.", renewed.Number, result.Agreement.Number].Value;
        }

        return Outcome("Done");
    }
}

/// <summary>
/// Activates, sends for signature, signs, suspends, resumes or cancels an agreement. With nobody signed in it acts for the
/// site, so a workflow that anyone can start must check who calls it.
/// </summary>
public sealed class ChangeAgreementStatusTask : AgreementTaskActivity<ChangeAgreementStatusTask>
{
    private readonly IAgreementLifecycleService _lifecycle;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeAgreementStatusTask"/> class.
    /// </summary>
    public ChangeAgreementStatusTask(IAgreementLifecycleService lifecycle, IServiceProvider services, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ChangeAgreementStatusTask> stringLocalizer)
        : base(services, expressionEvaluator, stringLocalizer)
    {
        _lifecycle = lifecycle;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Agreement Status"];

    /// <summary>
    /// Gets or sets the action: Activate, SendForSignature, Sign, Suspend, Resume or Cancel.
    /// </summary>
    public string Action
    {
        get => GetProperty(() => nameof(AgreementAction.Activate));
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (!Enum.TryParse<AgreementAction>(await EvaluateAsync(Action, workflowContext), true, out var action))
        {
            workflowContext.LastResult = S["Unknown agreement action."].Value;

            return Outcome("Failed");
        }

        var agreementId = await EvaluateAsync(AgreementId, workflowContext);

        return Finish(await RunAsync(() => _lifecycle.ApplyAsync(agreementId, action)), workflowContext);
    }
}

/// <summary>
/// Renews an agreement with an uplift. With nobody signed in it acts for the site, so a workflow that anyone can start must
/// check who calls it.
/// </summary>
public sealed class RenewAgreementTask : AgreementTaskActivity<RenewAgreementTask>
{
    private readonly IAgreementRenewalService _renewals;

    /// <summary>
    /// Initializes a new instance of the <see cref="RenewAgreementTask"/> class.
    /// </summary>
    public RenewAgreementTask(IAgreementRenewalService renewals, IServiceProvider services, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RenewAgreementTask> stringLocalizer)
        : base(services, expressionEvaluator, stringLocalizer)
    {
        _renewals = renewals;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Renew Agreement"];

    /// <summary>
    /// Gets or sets the uplift in percent, as Liquid; empty uses the agreement's renewal policy.
    /// </summary>
    public string UpliftPercent
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var uplift = decimal.TryParse(await EvaluateAsync(UpliftPercent, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : (decimal?)null;

        var agreementId = await EvaluateAsync(AgreementId, workflowContext);

        return Finish(await RunAsync(() => _renewals.RenewAsync(agreementId, uplift)), workflowContext);
    }
}

/// <summary>
/// Tops up an agreement's entitlement. With nobody signed in it acts for the site, so a workflow that anyone can start must
/// check who calls it.
/// </summary>
public sealed class TopUpAgreementTask : AgreementTaskActivity<TopUpAgreementTask>
{
    private readonly IAgreementTopUpService _topUps;

    /// <summary>
    /// Initializes a new instance of the <see cref="TopUpAgreementTask"/> class.
    /// </summary>
    public TopUpAgreementTask(IAgreementTopUpService topUps, IServiceProvider services, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<TopUpAgreementTask> stringLocalizer)
        : base(services, expressionEvaluator, stringLocalizer)
    {
        _topUps = topUps;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Top Up Agreement"];

    /// <summary>
    /// Gets or sets the entitlement, as Liquid.
    /// </summary>
    public string EntitlementId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the amount, as Liquid; empty uses the entitlement's automatic top-up.
    /// </summary>
    public string Amount
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets how many months it is valid, as Liquid; empty uses the entitlement's automatic top-up.
    /// </summary>
    public string ValidMonths
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var amount = decimal.TryParse(await EvaluateAsync(Amount, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : (decimal?)null;
        var months = int.TryParse(await EvaluateAsync(ValidMonths, workflowContext), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : (int?)null;

        // Each top-up the workflow buys here has its own id, and one it tries again after a failure keeps it.
        var counter = "AgreementTopUps." + activityContext.ActivityRecord.ActivityId;
        var bought = workflowContext.Properties.TryGetValue(counter, out var value) && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var earlier) ? earlier : 0;
        var requestId = string.Create(CultureInfo.InvariantCulture, $"{workflowContext.WorkflowId}:{activityContext.ActivityRecord.ActivityId}:{bought + 1}");
        var agreementId = await EvaluateAsync(AgreementId, workflowContext);
        var entitlementId = await EvaluateAsync(EntitlementId, workflowContext);
        var result = await RunAsync(() => _topUps.TopUpAsync(agreementId, entitlementId, requestId, amount, months));

        if (result.Succeeded)
        {
            workflowContext.Properties[counter] = bought + 1;
        }

        return Finish(result, workflowContext);
    }
}

/// <summary>
/// The settings of the agreement tasks.
/// </summary>
public class AgreementTaskViewModel
{
    /// <summary>Gets or sets the agreement, as Liquid.</summary>
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the action of the status task.</summary>
    public string Action { get; set; }

    /// <summary>Gets or sets the uplift of the renewal task.</summary>
    public string UpliftPercent { get; set; }

    /// <summary>Gets or sets the entitlement of the top-up task.</summary>
    public string EntitlementId { get; set; }

    /// <summary>Gets or sets the amount of the top-up task.</summary>
    public string Amount { get; set; }

    /// <summary>Gets or sets the validity of the top-up task.</summary>
    public string ValidMonths { get; set; }
}

/// <summary>
/// The display driver of the agreement tasks.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class AgreementTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, AgreementTaskViewModel>
    where TActivity : AgreementTaskActivity<TActivity>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<AgreementTaskDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    public AgreementTaskDisplayDriver(IStringLocalizer<AgreementTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<AgreementTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, AgreementTaskViewModel model)
    {
        model.AgreementId = activity.AgreementId;

        switch (activity)
        {
            case ChangeAgreementStatusTask status:
                model.Action = status.Action;
                break;
            case RenewAgreementTask renew:
                model.UpliftPercent = renew.UpliftPercent;
                break;
            case TopUpAgreementTask topUp:
                model.EntitlementId = topUp.EntitlementId;
                model.Amount = topUp.Amount;
                model.ValidMonths = topUp.ValidMonths;
                break;
        }
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(AgreementTaskViewModel model, TActivity activity)
    {
        activity.AgreementId = model.AgreementId?.Trim();

        switch (activity)
        {
            case ChangeAgreementStatusTask status:
                status.Action = model.Action?.Trim();
                break;
            case RenewAgreementTask renew:
                renew.UpliftPercent = model.UpliftPercent?.Trim();
                break;
            case TopUpAgreementTask topUp:
                topUp.EntitlementId = model.EntitlementId?.Trim();
                topUp.Amount = model.Amount?.Trim();
                topUp.ValidMonths = model.ValidMonths?.Trim();
                break;
        }
    }
}
