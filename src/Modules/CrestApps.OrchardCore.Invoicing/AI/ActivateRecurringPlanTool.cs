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

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts a draft recurring invoice plan: from its next run date on, each run makes, issues, e-mails or charges an invoice as the plan says, with nobody asked again. Read the plan first and tell the user what each run bills and does.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanSchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunCommandAsync(
            arguments,
            services,
            "Nothing was started",
            (plans, planId) => plans.ActivateAsync(planId, cancellationToken),
            plan => plan.NextRunDate is { } next
                ? $"Plan '{plan.Name}' was started: on {Date(next)} it {DescribeRun(plan.Mode)} of {Format(plan.Totals?.Total ?? 0m, plan.Currency)}."
                : $"Plan '{plan.Name}' was started.",
            cancellationToken);
}
