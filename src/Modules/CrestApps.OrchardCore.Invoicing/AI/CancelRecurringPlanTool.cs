using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Cancels a recurring invoice plan for good, as the Cancel button of its page does.
/// </summary>
internal sealed class CancelRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cancelRecurringPlan";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Ends a recurring invoice plan for good: it makes no more invoices and can't be started again. The invoices it made are kept and still owed. To stop it for a while, use pauseOrResumeRecurringPlan.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanSchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunCommandAsync(
            arguments,
            services,
            "Nothing was canceled",
            previewed: null,
            (plans, planId) => plans.CancelAsync(planId, cancellationToken),
            plan => $"Plan '{plan.Name}' was canceled: it makes no more invoices. The invoices it made are kept.",
            cancellationToken);
}
