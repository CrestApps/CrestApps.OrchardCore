using System.Globalization;
using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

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
