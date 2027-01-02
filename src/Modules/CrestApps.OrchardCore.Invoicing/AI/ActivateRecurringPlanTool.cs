using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Starts a draft recurring invoice plan, as the Start button of its page does.
/// </summary>
internal sealed class ActivateRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "activateRecurringPlan";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "planId": { "type": "string", "description": "The recurring plan's id, from listRecords with kind recurringInvoicePlan." },
            "previewToken": { "type": "string", "description": "The token previewRecurringPlan returned for this action and plan." }
          },
          "required": ["planId", "previewToken"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts a draft recurring invoice plan: from its next run date on, each run makes, issues, e-mails or charges an invoice as the plan says, with nobody asked again. Call previewRecurringPlan with the action activate first, show the user what it bills, and pass its previewToken.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunCommandAsync(
            arguments,
            services,
            "Nothing was started",
            RecurringPlanPreviews.Activate,
            (plans, planId) => plans.ActivateAsync(planId, cancellationToken),
            plan => plan.NextRunDate is { } next
                ? $"Plan '{plan.Name}' was started: on {Date(next)} it {DescribeRun(plan.Mode)} of {Format(plan.Totals?.Total ?? 0m, plan.Currency)}."
                : $"Plan '{plan.Name}' was started.",
            cancellationToken);
}
