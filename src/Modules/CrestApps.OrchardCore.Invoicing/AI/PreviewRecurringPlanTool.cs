using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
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

    // As many lines of an invoice as are shown.
    private const int MaxLines = 20;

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
    public override string Description => "Shows what starting, resuming or running recurring invoice plans would bill, without changing anything: each plan's customer and e-mail address, whether an invoice is drafted, issued, e-mailed or charged to the saved payment method, and for every run that is due, and the next one, its lines and total with price rises, usage, unbilled charges and taxes. Call it before activateRecurringPlan, runRecurringPlanNow or resuming a plan, and show the result to the user. It returns the previewToken those need: it works once, only while the plans stay as shown, and expires after 10 minutes.";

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

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var today = await TodayAsync(services);

        // The plans as they are stored, in a unit of work that saves nothing.
        await using var scope = services.CreateAsyncScope();
        var (plans, more, error) = await FindAsync(scope.ServiceProvider, action, planId, today, cancellationToken);

        if (error is not null)
        {
            return $"Nothing was previewed: {error}";
        }

        if (plans.Count == 0)
        {
            return Json(new { through = Date(today), plans, message = "No plan has a run due, so there is nothing to run." });
        }

        var read = await RecurringPlanPreviews.ReadAsync(scope.ServiceProvider, action, plans, today, cancellationToken);
        var previews = read.Where(preview => preview.Problem is null).ToList();
        var problems = read.Where(preview => preview.Problem is not null).Select(RecurringPlanPreviews.DescribeProblem).ToList();

        if (previews.Count == 0)
        {
            return Json(new { message = "Nothing was previewed, so nothing can be billed from here. Tell the user about the plans that have a problem.", problems });
        }

        var (token, expiresAt) = await RecurringPlanPreviews.IssueAsync(services, action, previews, cancellationToken);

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
            plans = previews.Select(Describe),
            totalsDueNow = previews
                .SelectMany(preview => preview.Due)
                .Where(run => run.Invoice is not null)
                .GroupBy(run => run.Invoice.Currency, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new { currency = group.Key, invoices = group.Count(), total = group.Sum(run => run.Invoice.Totals?.Total ?? 0m) }),
            problems = problems.Count > 0 ? problems : null,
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

    private static object Describe(RecurringPlanPreview preview)
    {
        var plan = preview.Plan;

        // The address the invoice goes to: what the plan leaves empty is filled in from the customer's profile.
        var billTo = preview.Due.Append(preview.Next).FirstOrDefault(run => run?.Invoice is not null)?.Invoice.BillTo ?? plan.BillTo;

        return new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            customer = billTo?.Contact?.Name,
            customerEmail = billTo?.Contact?.Email,
            copyTo = billTo?.CopyTo is { Count: > 0 } copies ? copies : null,
            eachRun = DescribeRun(plan.Mode),
            currency = plan.Currency,
            priceIncrease = plan is { PriceIncreasePercent: { } percent, PriceIncreaseEveryRuns: { } every }
                ? string.Create(CultureInfo.InvariantCulture, $"{percent:0.##}% every {every} runs")
                : null,
            runsDueNow = preview.Due.Select(DescribeRun),
            moreRunsDue = preview.HasMoreDue ? true : (bool?)null,
            nextRun = preview.Next is null ? null : DescribeRun(preview.Next),
            nextRunAlsoBills = preview.Next is null ? null : plan switch
            {
                { BillUnbilledCharges: true, UsageCharges.Count: > 0 } => "what the customer uses and is charged until then",
                { BillUnbilledCharges: true } => "what the customer is charged until then",
                { UsageCharges.Count: > 0 } => "what the customer uses until then",
                _ => null,
            },
        };
    }

    private static object DescribeRun(RecurringPlanRunPreview run)
        => new
        {
            date = Date(run.Occurrence),
            total = run.Invoice?.Totals?.Total,
            tax = run.Invoice?.Totals?.TaxTotal,
            needsApproval = run.NeedsApproval ? true : (bool?)null,
            lines = run.Invoice?.Lines.Take(MaxLines).Select(line => new
            {
                description = line.Name,
                quantity = line.Quantity,
                unitPrice = line.UnitPrice,
                total = line.Total,
            }),
            moreLines = run.Invoice?.Lines.Count > MaxLines ? run.Invoice.Lines.Count - MaxLines : (int?)null,
            noInvoice = run.Message,
        };
}
