using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// The recurring plan tools that run one of the plan's own commands: they find the plan, run the command through
/// <see cref="IRecurringPlanService"/>, as the buttons of the plan's page do, and tell how the plan stands after it.
/// </summary>
internal abstract class RecurringPlanCommandToolBase : InvoiceAIToolBase
{
    /// <summary>
    /// The arguments of a tool that only asks which plan.
    /// </summary>
    protected static readonly JsonElement PlanSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "planId": { "type": "string", "description": "The recurring plan's id, from listRecords with kind recurringInvoicePlan." }
          },
          "required": ["planId"],
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// What to say when a call names no plan that exists.
    /// </summary>
    protected const string PlanNotFound = "no recurring plan has that id. Find it with listRecords, kind recurringInvoicePlan.";

    /// <summary>
    /// What to say when a plan follows another record, which decides what it bills and when.
    /// </summary>
    protected const string ManagedElsewhere = "this plan follows the record it bills, such as an agreement. Change that record instead.";

    /// <summary>
    /// Runs a command on the plan the call names.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="refused">What was not done, such as "Nothing was started".</param>
    /// <param name="command">The command.</param>
    /// <param name="describe">Says what the command did.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How the plan stands, or why nothing was done.</returns>
    protected static async Task<object> RunCommandAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        string refused,
        Func<IRecurringPlanService, string, Task<RecurringPlanResult>> command,
        Func<RecurringPlan, string> describe,
        CancellationToken cancellationToken)
    {
        var planId = Read(arguments, "planId");

        if (planId is null || await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is not { } found)
        {
            return $"{refused}: {PlanNotFound}";
        }

        if (IsManagedElsewhere(services, found))
        {
            return $"{refused}: {ManagedElsewhere}";
        }

        // The plan service discards the session's unsaved work when the plan changed meanwhile, so earlier work is written
        // first.
        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        RecurringPlanResult result;

        try
        {
            result = await command(services.GetRequiredService<IRecurringPlanService>(), planId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MarkSessionClosed(services);

            return "Changing the recurring plan stopped with an error. Check its page before trying again.";
        }

        if (!result.Succeeded || result.Plan is not { } plan)
        {
            MarkSessionClosed(services);

            return $"{refused}: {string.Join(" ", result.Errors)}";
        }

        return Json(new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            nextRunDate = Date(plan.NextRunDate),
            mode = ToCamel(plan.Mode.ToString()),
            currency = plan.Currency,
            totalPerRun = plan.Totals?.Total ?? 0m,
            message = describe(plan),
        });
    }

    /// <summary>
    /// Whether another record decides what a plan bills and when, so the plan itself isn't changed.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="plan">The plan.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    protected static bool IsManagedElsewhere(IServiceProvider services, RecurringPlan plan)
        => services.GetServices<IRecurringPlanSource>().Any(source => string.Equals(source.Name, plan.Source, StringComparison.Ordinal));

    /// <summary>
    /// Says what each run of a plan does.
    /// </summary>
    /// <param name="mode">What the plan is set to do.</param>
    /// <returns>The words, such as "issues an invoice".</returns>
    protected static string DescribeRun(RecurringPlanMode mode)
        => mode switch
        {
            RecurringPlanMode.Issue => "issues an invoice",
            RecurringPlanMode.IssueAndSend => "issues and e-mails an invoice",
            RecurringPlanMode.IssueAndCharge => "issues an invoice and charges the customer's saved payment method",
            _ => "makes a draft invoice",
        };
}
