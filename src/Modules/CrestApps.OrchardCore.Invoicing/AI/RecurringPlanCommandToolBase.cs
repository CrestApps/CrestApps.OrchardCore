using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
    /// Runs one command of the plan service and describes the plan as it is then.
    /// </summary>
    /// <param name="arguments">The arguments, with the plan's id.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="refused">How a refusal starts, such as <c>Nothing was started</c>.</param>
    /// <param name="previewed">The action that the user must have been shown, or <see langword="null"/> for one that bills nothing.</param>
    /// <param name="command">The command.</param>
    /// <param name="describe">Says what the command did.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer of the tool.</returns>
    protected static async Task<object> RunCommandAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        string refused,
        string previewed,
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

        // The command reads and saves the plan in a unit of work of its own: what this message changed is written first,
        // and a refusal leaves the message's own work as it is.
        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        await using var scope = services.CreateAsyncScope();

        if (previewed is not null)
        {
            var current = await scope.ServiceProvider.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken);

            if (RecurringPlanPreviews.Refuse(current, previewed) is { } reason)
            {
                return $"{refused}: {reason}";
            }

            var previews = await RecurringPlanPreviews.ReadAsync(scope.ServiceProvider, previewed, [current], await TodayAsync(services), cancellationToken);

            if (previews[0].Problem is { } problem)
            {
                return $"Nothing was changed: {problem}";
            }

            if (await RecurringPlanPreviews.TakeAsync(services, Read(arguments, "previewToken"), previewed, previews, refused, cancellationToken) is { } refusal)
            {
                return refusal;
            }
        }

        RecurringPlanResult result;

        try
        {
            result = await command(scope.ServiceProvider.GetRequiredService<IRecurringPlanService>(), planId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<RecurringPlanCommandToolBase>>().LogError(exception, "A change to recurring plan '{PlanId}' failed.", planId);

            return "Changing the recurring plan stopped with an error. Check its page before trying again.";
        }
        finally
        {
            // This message's copy is old now.
            InvoicingToolDocument.Forget(services, found);
        }

        if (!result.Succeeded || result.Plan is not { } plan)
        {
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
    protected internal static bool IsManagedElsewhere(IServiceProvider services, RecurringPlan plan)
        => services.GetServices<IRecurringPlanSource>().Any(source => string.Equals(source.Name, plan.Source, StringComparison.Ordinal));

    /// <summary>
    /// Says what each run of a plan does.
    /// </summary>
    /// <param name="mode">What the plan is set to do.</param>
    /// <returns>The words, such as "issues an invoice".</returns>
    internal static string DescribeRun(RecurringPlanMode mode)
        => mode switch
        {
            RecurringPlanMode.Issue => "issues an invoice",
            RecurringPlanMode.IssueAndSend => "issues and e-mails an invoice",
            RecurringPlanMode.IssueAndCharge => "issues an invoice and charges the customer's saved payment method",
            _ => "makes a draft invoice",
        };
}
