using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Makes the invoices of the runs due today, as the Run now button of a plan's page does, for one plan or for every plan
/// that is due. A run that has its invoice is never made again.
/// </summary>
internal sealed class RunRecurringPlanNowTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "runRecurringPlanNow";

    private const int MaxPlans = 50;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "planId": { "type": "string", "description": "Only this recurring plan, by its id from listRecords with kind recurringInvoicePlan. Left out, every plan with a run due today or earlier." },
            "previewToken": { "type": "string", "description": "The token previewRecurringPlan returned for the action run and the same planId." }
          },
          "required": ["previewToken"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes the invoices of the recurring plans' runs that are due, now, instead of waiting for the site's recurring task: one plan's, or those of every plan that is due. Each run drafts, issues, e-mails or charges as its plan says. Call previewRecurringPlan with the action run first, show the user what it bills, and pass its previewToken. A run is never billed twice. Returns each invoice and each run that failed, with why.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var planId = Read(arguments, "planId");

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var today = await TodayAsync(services);
        IReadOnlyList<RecurringPlan> due;
        bool more;

        // The plans as they are stored now, not as this message read them before.
        await using (var scope = services.CreateAsyncScope())
        {
            (due, more, var error) = planId is null
                ? await ListDueAsync(scope.ServiceProvider, today, cancellationToken)
                : await FindAsync(scope.ServiceProvider, planId, today, cancellationToken);

            if (error is not null)
            {
                return $"Nothing was run: {error}";
            }
        }

        if (due.Count > 0 && await RecurringPlanPreviews.TakeAsync(services, Read(arguments, "previewToken"), RecurringPlanPreviews.Run, due, "Nothing was run", cancellationToken) is { } refused)
        {
            return refused;
        }

        var invoices = new List<object>();
        var problems = new List<object>();

        foreach (var plan in due)
        {
            await RunAsync(services, plan, today, invoices, problems, cancellationToken);
        }

        return Json(new
        {
            through = Date(today),
            plansRun = due.Count,
            invoiceCount = invoices.Count,
            invoices,
            problems = problems.Count > 0 ? problems : null,
            morePlansDue = more ? true : (bool?)null,
            message = Describe(invoices.Count, problems.Count, more),
        });
    }

    /// <summary>
    /// Lists the plans one call runs when none is named.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="today">Today's date in the site's time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The plans, and whether more are due.</returns>
    public static async Task<(IReadOnlyList<RecurringPlan> Plans, bool More, string Error)> ListDueAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        var due = await services.GetRequiredService<IRecurringPlanService>().ListDueAsync(today, MaxPlans + 1, cancellationToken);

        return ([.. due.Take(MaxPlans)], due.Count > MaxPlans, null);
    }

    private static async Task<(IReadOnlyList<RecurringPlan> Plans, bool More, string Error)> FindAsync(IServiceProvider services, string planId, DateOnly today, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is not { } plan)
        {
            return ([], false, PlanNotFound);
        }

        return RecurringPlanPreviews.Refuse(plan, RecurringPlanPreviews.Run) is { } refused
            ? ([], false, refused)
            : (plan.NextRunDate <= today ? [plan] : [], false, null);
    }

    // Each plan in a unit of work of its own: one that fails doesn't take the next with it.
    private static async Task RunAsync(IServiceProvider services, RecurringPlan plan, DateOnly today, List<object> invoices, List<object> problems, CancellationToken cancellationToken)
    {
        RecurringPlanResult result;
        await using var scope = services.CreateAsyncScope();

        try
        {
            result = await scope.ServiceProvider.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, today, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<RunRecurringPlanNowTool>>().LogError(exception, "The runs of recurring plan '{PlanId}' failed.", plan.ItemId);
            problems.Add(new { planId = plan.ItemId, plan = plan.Name, errors = new[] { "The run stopped with an error. Check the plan's page." } });

            return;
        }

        foreach (var invoice in result.Invoices)
        {
            invoices.Add(new
            {
                planId = plan.ItemId,
                plan = plan.Name,
                id = invoice.ItemId,
                number = invoice.Number,
                status = ToCamel(invoice.Status.ToString()),
                customer = invoice.BillTo?.Contact?.Name,
                issueDate = Date(invoice.IssueDate),
                currency = invoice.Currency,
                total = invoice.Totals?.Total ?? 0m,
            });
        }

        // A run that failed, or made an invoice that wasn't sent, says so on the plan.
        var known = plan.Runs.Select(run => run.Occurrence).ToHashSet();
        string[] errors =
        [
            .. result.Errors,
            .. (result.Plan?.Runs ?? []).Where(run => !known.Contains(run.Occurrence) && !string.IsNullOrEmpty(run.Message)).Select(run => $"{Date(run.Occurrence)}: {run.Message}"),
        ];

        if (errors.Length > 0)
        {
            problems.Add(new { planId = plan.ItemId, plan = plan.Name, errors });
        }
    }

    private static string Describe(int invoices, int problems, bool more)
    {
        var made = invoices switch
        {
            0 when problems == 0 => "No run was due, so no invoice was made.",
            0 => "No invoice was made.",
            1 => "1 invoice was made.",
            _ => $"{invoices} invoices were made.",
        };

        return string.Concat(
            made,
            problems > 0 ? " Tell the user about the plans that had a problem." : null,
            more ? " More plans are due: call again to run them." : null);
    }
}
