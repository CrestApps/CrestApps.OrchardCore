using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Shows who is billed what, when and how once a recurring plan is started, resumed or run, and gives the token those
/// actions need.
/// </summary>
internal sealed class PreviewRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "previewRecurringPlan";

    // As many runs of a plan as one call makes.
    private const int MaxRuns = 12;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "action": { "type": "string", "enum": ["activate", "resume", "run"], "description": "What is to be done: activate starts a draft plan (activateRecurringPlan), resume goes on with a paused one (pauseOrResumeRecurringPlan), run makes the invoices that are due now (runRecurringPlanNow)." },
            "planId": { "type": "string", "description": "The recurring plan's id, from listRecords with kind recurringInvoicePlan. Left out with run, every plan with a run due." }
          },
          "required": ["action"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows what starting, resuming or running recurring invoice plans would bill, without changing anything: each plan's customer, e-mail address, total, the runs that are due, the next one, and whether an invoice is drafted, issued, e-mailed or charged to the saved payment method. Call it before activateRecurringPlan, runRecurringPlanNow or resuming a plan, and show the result to the user. It returns the previewToken those need: it works once, only while the plans stay as shown, and expires after 10 minutes.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var action = Read(arguments, "action")?.ToLowerInvariant();
        var planId = Read(arguments, "planId");

        if (action is not (RecurringPlanPreviews.Activate or RecurringPlanPreviews.Resume or RecurringPlanPreviews.Run))
        {
            return "Nothing was previewed: action is activate, resume or run.";
        }

        if (planId is null && action != RecurringPlanPreviews.Run)
        {
            return "Nothing was previewed: give the planId of the plan, from listRecords with kind recurringInvoicePlan.";
        }

        var service = services.GetRequiredService<IRecurringPlanService>();
        var today = await TodayAsync(services);
        var (plans, more, error) = await FindAsync(services, action, planId, today, cancellationToken);

        if (error is not null)
        {
            return $"Nothing was previewed: {error}";
        }

        if (plans.Count == 0)
        {
            return Json(new { through = Date(today), plans, message = "No plan has a run due, so there is nothing to run." });
        }

        var (token, expiresAt) = await RecurringPlanPreviews.IssueAsync(services, action, plans, cancellationToken);

        if (token is null)
        {
            return "Nothing was previewed: the site can't keep preview tokens right now, so this can't be done from a chat. Do it on the plan's page.";
        }

        var tool = action switch
        {
            RecurringPlanPreviews.Activate => ActivateRecurringPlanTool.TheName,
            RecurringPlanPreviews.Resume => PauseOrResumeRecurringPlanTool.TheName,
            _ => RunRecurringPlanNowTool.TheName,
        };

        return Json(new
        {
            previewToken = token,
            expiresAt,
            message = $"Nothing was changed. If the user already agreed to exactly this, call {tool} now with {(planId is null ? "no planId" : "the same planId")} and this previewToken; otherwise show it to the user and ask. In a later message, preview again for a new token.",
            action,
            today = Date(today),
            plans = plans.Select(plan => Describe(service, plan, action, today)),
            morePlansDue = more ? true : (bool?)null,
        });
    }

    private static async Task<(IReadOnlyList<RecurringPlan> Plans, bool More, string Error)> FindAsync(IServiceProvider services, string action, string planId, DateOnly today, CancellationToken cancellationToken)
    {
        if (planId is null)
        {
            return await RunRecurringPlanNowTool.ListDueAsync(services, today, cancellationToken);
        }

        if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is not { } plan)
        {
            return ([], false, PlanNotFound);
        }

        if (action != RecurringPlanPreviews.Run && IsManagedElsewhere(services, plan))
        {
            return ([], false, ManagedElsewhere);
        }

        if (RecurringPlanPreviews.Refuse(plan, action) is { } refused)
        {
            return ([], false, refused);
        }

        return action == RecurringPlanPreviews.Run && !(plan.NextRunDate <= today) ? ([], false, null) : ([plan], false, null);
    }

    private static object Describe(IRecurringPlanService service, RecurringPlan plan, string action, DateOnly today)
    {
        // The runs missed while a plan is paused are skipped; those a draft starts behind with are made.
        IReadOnlyList<DateOnly> upcoming = action == RecurringPlanPreviews.Resume
            ? DefaultRecurringPlanService.NextOnOrAfter(plan, plan.NextRunDate is { } next && next > today ? next : today) is { } resumed ? [resumed] : []
            : service.GetUpcoming(plan, MaxRuns + 1);
        var due = upcoming.Where(date => date <= today).ToList();
        var followsRecord = !string.IsNullOrEmpty(plan.Source);

        return new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            customer = plan.BillTo?.Contact?.Name,
            customerEmail = plan.BillTo?.Contact?.Email,
            eachRun = DescribeRun(plan.Mode),
            currency = plan.Currency,
            totalPerRun = followsRecord ? (decimal?)null : plan.Totals?.Total ?? 0m,
            totalIsOf = followsRecord ? $"what the {plan.Source} it follows has due; previewAgreementBilling shows an agreement's" : null,
            alsoBills = plan switch
            {
                { BillUnbilledCharges: true, UsageCharges.Count: > 0 } => "the customer's unbilled charges, and what they used",
                { BillUnbilledCharges: true } => "the customer's unbilled charges",
                { UsageCharges.Count: > 0 } => "what the customer used",
                _ => null,
            },
            priceIncrease = plan is { PriceIncreasePercent: { } percent, PriceIncreaseEveryRuns: { } every }
                ? string.Create(CultureInfo.InvariantCulture, $"{percent:0.##}% every {every} runs")
                : null,
            runsDueNow = due.Select(date => Date(date)),
            nextRunDate = upcoming.Where(date => date > today).Select(date => Date(date)).FirstOrDefault(),
        };
    }
}
