using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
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
        var problems = new List<object>();
        IReadOnlyList<RecurringPlan> due;
        bool more;

        // The plans as they are stored now, not as this message read them before, in a unit of work that saves nothing.
        await using (var scope = services.CreateAsyncScope())
        {
            (due, more, var error) = planId is null
                ? await ListDueAsync(scope.ServiceProvider, today, cancellationToken)
                : await FindAsync(scope.ServiceProvider, planId, today, cancellationToken);

            if (error is not null)
            {
                return $"Nothing was run: {error}";
            }

            if (due.Count > 0)
            {
                var read = await RecurringPlanPreviews.ReadAsync(scope.ServiceProvider, RecurringPlanPreviews.Run, due, today, cancellationToken);
                var previews = read.Where(preview => preview.Problem is null).ToList();

                // Nobody was shown what these would bill, so they aren't run.
                problems.AddRange(read.Where(preview => preview.Problem is not null).Select(RecurringPlanPreviews.DescribeProblem));
                due = [.. previews.Select(preview => preview.Plan)];

                if (due.Count == 0)
                {
                    return Json(new { message = "Nothing was run. Tell the user about the plans that have a problem.", problems });
                }

                if (await RecurringPlanPreviews.TakeAsync(services, Read(arguments, "previewToken"), RecurringPlanPreviews.Run, previews, "Nothing was run", cancellationToken) is { } refused)
                {
                    return refused;
                }
            }
        }

        var invoices = new List<object>();
        var notes = new List<object>();

        foreach (var plan in due)
        {
            await RunAsync(services, plan, today, invoices, problems, notes, cancellationToken);
        }

        return Json(new
        {
            through = Date(today),
            plansRun = due.Count,
            invoiceCount = invoices.Count,
            invoices,
            problems = problems.Count > 0 ? problems : null,
            notes = notes.Count > 0 ? notes : null,
            morePlansDue = more ? true : (bool?)null,
            message = Describe(due.Count, invoices.Count, problems.Count, more),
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

    // Each plan in a unit of work of its own: one that fails doesn't take the next with it, and what its observers write
    // after the run, such as webhooks to deliver, is saved.
    private static async Task RunAsync(IServiceProvider services, RecurringPlan plan, DateOnly today, List<object> invoices, List<object> problems, List<object> notes, CancellationToken cancellationToken)
    {
        RecurringPlanResult result;

        try
        {
            result = await UnitOfWork.RunAsync(services, scoped => scoped.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, today, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<RunRecurringPlanNowTool>>().LogError(exception, "The runs of recurring plan '{PlanId}' failed.", plan.ItemId);
            problems.Add(new { planId = plan.ItemId, plan = plan.Name, errors = new[] { "The run stopped with an error. Check the plan's page." } });

            return;
        }
        finally
        {
            // The message's own copy, if it read the plan before, is old now.
            if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(plan.ItemId, cancellationToken) is { } read)
            {
                InvoicingToolDocument.Forget(services, read);
            }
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

        // A run that failed, or whose invoice wasn't sent or submitted for its approval, needs someone. One that had nothing
        // to bill, or waits for its approver, is as it should be.
        string[] errors = [.. result.Errors, .. result.RunsToCheck.Select(DescribeMessage)];

        if (errors.Length > 0)
        {
            problems.Add(new { planId = plan.ItemId, plan = plan.Name, errors });
        }

        var known = plan.Runs.Select(run => run.Occurrence).ToHashSet();
        string[] said =
        [
            .. (result.Plan?.Runs ?? [])
                .Where(run => !known.Contains(run.Occurrence) && !string.IsNullOrEmpty(run.Message) && !result.RunsToCheck.Contains(run))
                .Select(DescribeMessage),
        ];

        if (said.Length > 0)
        {
            notes.Add(new { planId = plan.ItemId, plan = plan.Name, messages = said });
        }
    }

    private static string DescribeMessage(RecurringPlanRun run)
        => $"{Date(run.Occurrence)}: {run.Message}";

    private static string Describe(int runs, int invoices, int problems, bool more)
    {
        var made = invoices switch
        {
            0 when runs == 0 => "No run was due, so no invoice was made.",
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
