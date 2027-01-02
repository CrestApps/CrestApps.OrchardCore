using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Pauses or resumes a recurring invoice plan as the plan's <b>Pause</b> and <b>Resume</b> buttons do, through
/// <see cref="IRecurringPlanService"/>, which takes the plan's lock: a paused plan skips the runs due while it is paused,
/// and a resumed one continues from its next date on or after today (in the user's or the site's time zone). Either can
/// be undone with the other. It asks for approval: once a plan is resumed, the recurring task makes its next invoice as soon
/// as it is due (today, when an occurrence falls today) and, as the plan's mode says, issues it, e-mails it or charges the
/// customer's saved payment method, with nobody asked again.
/// </summary>
internal sealed class PauseOrResumeRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "pauseOrResumeRecurringPlan";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "planId": {
          "type": "string",
          "description": "The recurring plan's id, from listRecords with kind recurringInvoicePlan."
        },
        "action": {
          "type": "string",
          "enum": ["pause", "resume"],
          "description": "pause an active plan, or resume a paused one."
        },
        "previewToken": {
          "type": "string",
          "description": "For resume: the token previewRecurringPlan returned for this plan and the action resume."
        }
      },
      "required": ["planId", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Pauses a recurring invoice plan (the invoices due while it is paused are skipped, not made later) or resumes a paused one from its next date on or after today. Returns its status, its next run date and what each run does (draft, issue, issue and e-mail, or issue and charge the saved payment method). Before you resume one, call previewRecurringPlan, show the user what it bills, and pass its previewToken. Once resumed, the next invoice is made, and issued, e-mailed or charged as the plan says, as soon as it is due, today included.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var today = await TodayAsync(services);

        return Read(arguments, "action")?.ToLowerInvariant() switch
        {
            "pause" => await RunCommandAsync(
                arguments,
                services,
                "Nothing was changed",
                previewed: null,
                (plans, planId) => plans.PauseAsync(planId, cancellationToken),
                plan => $"Plan '{plan.Name}' is paused: it makes no invoice until it is resumed, and the runs due meanwhile are skipped.",
                cancellationToken),
            "resume" => await RunCommandAsync(
                arguments,
                services,
                "Nothing was changed",
                RecurringPlanPreviews.Resume,
                (plans, planId) => plans.ResumeAsync(planId, today, cancellationToken),
                plan => plan.NextRunDate is { } next
                    ? $"Plan '{plan.Name}' was resumed: on {Date(next)} it {DescribeRun(plan.Mode)} of {Format(plan.Totals?.Total ?? 0m, plan.Currency)}."
                    : $"Plan '{plan.Name}' was resumed, but its schedule has no run left.",
                cancellationToken),
            _ => "Nothing was changed: action is pause or resume.",
        };
    }
}
