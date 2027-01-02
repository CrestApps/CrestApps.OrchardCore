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
            "planId": { "type": "string", "description": "Only this recurring plan, by its id from listRecords with kind recurringInvoicePlan. Left out, every plan with a run due today or earlier." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes the invoices of the recurring plans' runs that are due, now, instead of waiting for the site's recurring task: one plan's, or those of every plan that is due. Each run drafts, issues, e-mails or charges as its plan says. A run is never billed twice, so calling it again makes nothing new. Returns each invoice and each run that failed, with why.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var today = await TodayAsync(services);
        var planId = Read(arguments, "planId");
        IReadOnlyList<RecurringPlan> due;

        if (planId is null)
        {
            // One more than is run, to say that there are more.
            due = await services.GetRequiredService<IRecurringPlanStore>().ListDueAsync(today, MaxPlans + 1, cancellationToken);
        }
        else if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is { } plan)
        {
            due = [plan];
        }
        else
        {
            return $"Nothing was run: {PlanNotFound}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var invoices = new List<object>();
        var problems = new List<object>();

        foreach (var plan in due.Take(MaxPlans))
        {
            await RunAsync(services, plan, today, invoices, problems, cancellationToken);
        }

        if (problems.Count > 0)
        {
            MarkSessionClosed(services);
        }

        return Json(new
        {
            through = Date(today),
            plansRun = Math.Min(due.Count, MaxPlans),
            invoiceCount = invoices.Count,
            invoices,
            problems = problems.Count > 0 ? problems : null,
            morePlansDue = due.Count > MaxPlans ? true : (bool?)null,
            message = Describe(invoices.Count, problems.Count, due.Count > MaxPlans),
        });
    }

    private static async Task RunAsync(IServiceProvider services, RecurringPlan plan, DateOnly today, List<object> invoices, List<object> problems, CancellationToken cancellationToken)
    {
        RecurringPlanResult result;

        try
        {
            result = await services.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, today, cancellationToken);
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

        if (result.Errors.Count > 0)
        {
            problems.Add(new { planId = plan.ItemId, plan = plan.Name, errors = result.Errors.ToArray() });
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
