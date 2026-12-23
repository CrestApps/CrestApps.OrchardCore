using CrestApps.OrchardCore.Agreements.Invoicing.Services;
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

namespace CrestApps.OrchardCore.Agreements.Invoicing.Workflows;

/// <summary>
/// What <see cref="CheckAgreementPaymentsTask"/> looks at.
/// </summary>
public enum AgreementPaymentsCheck
{
    /// <summary>Whether an invoice is overdue, or an agreement is suspended.</summary>
    Overdue,

    /// <summary>Whether an agreement charged automatically has an account with nothing to charge.</summary>
    PaymentMethod,
}

/// <summary>
/// Asks how the payments of an agreement, or of every agreement of its account, stand now, so a workflow that waited looks
/// before it acts. It only reads, so it runs the same whoever is signed in.
/// </summary>
public sealed class CheckAgreementPaymentsTask : TaskActivity<CheckAgreementPaymentsTask>
{
    private readonly IServiceProvider _services;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckAgreementPaymentsTask"/> class.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public CheckAgreementPaymentsTask(IServiceProvider services, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CheckAgreementPaymentsTask> stringLocalizer)
    {
        _services = services;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Check Agreement Payments"];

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

    /// <summary>
    /// Gets or sets what is looked at.
    /// </summary>
    public AgreementPaymentsCheck Check
    {
        get => GetProperty(() => AgreementPaymentsCheck.Overdue);
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether every agreement of the agreement's account counts, not only the agreement.
    /// </summary>
    public bool AllOfAccount
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Check == AgreementPaymentsCheck.PaymentMethod
            ? [new Outcome("Missing", S["Payment method missing"]), new Outcome("Clear", S["Clear"]), new Outcome("Failed", S["Failed"])]
            : [new Outcome("Overdue", S["Overdue"]), new Outcome("OnItsWay", S["Payment on its way"]), new Outcome("Suspended", S["Suspended"]), new Outcome("Clear", S["Clear"]), new Outcome("Failed", S["Failed"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        ArgumentNullException.ThrowIfNull(workflowContext);

        var agreementId = string.IsNullOrWhiteSpace(AgreementId)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(AgreementId), workflowContext, null))?.Trim();
        var reader = _services.GetRequiredService<AgreementPaymentStandingReader>();
        var standing = Check == AgreementPaymentsCheck.PaymentMethod
            ? await reader.ReadPaymentMethodAsync(agreementId, AllOfAccount)
            : await reader.ReadOverdueAsync(agreementId, AllOfAccount);

        if (standing == AgreementPaymentStanding.Unknown)
        {
            workflowContext.LastResult = S["The agreement doesn't exist."].Value;

            return Outcome("Failed");
        }

        return Outcome(standing switch
        {
            AgreementPaymentStanding.PaymentMethodMissing => "Missing",
            AgreementPaymentStanding.Overdue => "Overdue",
            AgreementPaymentStanding.PaymentOnItsWay => "OnItsWay",
            AgreementPaymentStanding.Suspended => "Suspended",
            _ => "Clear",
        });
    }
}

/// <summary>
/// The settings of <see cref="CheckAgreementPaymentsTask"/>.
/// </summary>
public class CheckAgreementPaymentsTaskViewModel
{
    /// <summary>
    /// Gets or sets the agreement, as Liquid.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets what is looked at.
    /// </summary>
    public AgreementPaymentsCheck Check { get; set; }

    /// <summary>
    /// Gets or sets whether every agreement of the agreement's account counts.
    /// </summary>
    public bool AllOfAccount { get; set; }
}

/// <summary>
/// The display driver of <see cref="CheckAgreementPaymentsTask"/>.
/// </summary>
public sealed class CheckAgreementPaymentsTaskDisplayDriver : ActivityDisplayDriver<CheckAgreementPaymentsTask, CheckAgreementPaymentsTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<CheckAgreementPaymentsTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckAgreementPaymentsTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public CheckAgreementPaymentsTaskDisplayDriver(IStringLocalizer<CheckAgreementPaymentsTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(CheckAgreementPaymentsTask activity, BuildEditorContext context)
        => Initialize<CheckAgreementPaymentsTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(CheckAgreementPaymentsTask activity, CheckAgreementPaymentsTaskViewModel model)
    {
        model.AgreementId = activity.AgreementId;
        model.Check = activity.Check;
        model.AllOfAccount = activity.AllOfAccount;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(CheckAgreementPaymentsTaskViewModel model, CheckAgreementPaymentsTask activity)
    {
        activity.AgreementId = model.AgreementId?.Trim();
        activity.Check = model.Check;
        activity.AllOfAccount = model.AllOfAccount;
    }
}
