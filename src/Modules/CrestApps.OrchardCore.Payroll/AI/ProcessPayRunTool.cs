using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Pays an approved pay run, or what is left of one that was partly paid, as the button on its page does.
/// </summary>
internal sealed class ProcessPayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "processPayRun";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, such as 12." }
          },
          "required": ["run"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Processes an approved pay run: its pay statements become final and everyone's net pay is paid by deposit or check. For a run that was partly paid, it pays what is left. Use it only when the user asked to process or pay the run. A run that is not approved is refused, and the answer says who must approve it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "Nobody was paid: there is no such pay run. Use listPayRuns to find its number.";
        }

        var number = run.Number;
        var service = services.GetRequiredService<IPayRunService>();
        var result = await service.ProcessAsync(run, user, cancellationToken);

        // The service reads the run again and changes that one.
        run = await FindRunAsync(arguments, services, cancellationToken);

        if (!result.Processed)
        {
            return $"Pay run {number} was not processed: {string.Join(" ", result.Errors)}{await DescribeWaitAsync(run, services, cancellationToken)}";
        }

        var names = services.GetRequiredService<PayrollNames>();
        var currency = (await services.GetRequiredService<EmployerStore>().FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;
        var statements = await service.ListStatementsAsync(run, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            result = run.Status switch
            {
                PayRunStatus.Paid => "Processed. Everyone's pay was sent; a deposit arrives once its bank file is sent, and a check once it is printed.",
                PayRunStatus.Failed => "Processed, and nobody could be paid, for the reasons in problems. Fix them, then process the run again to pay what is left.",
                _ => "Processed, and not everyone could be paid, for the reasons in problems. Fix them, then process the run again to pay what is left.",
            },
            run = Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)),
            totals = DescribeTotals(run, currency),
            paidStatements = statements.Count(statement => statement.Status == PayStatementStatus.Paid && statement.VoidOf is null),
            problems = result.Errors,
        }, JsonOptions);
    }

    private static async Task<string> DescribeWaitAsync(PayRun run, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (run.Status is PayRunStatus.Draft or PayRunStatus.Calculated)
        {
            return run.Status == PayRunStatus.Draft
                ? " It has to be calculated, submitted and approved first."
                : " It has to be submitted for approval with submitPayRun, and approved, first.";
        }

        if (run.Status != PayRunStatus.PendingApproval)
        {
            return null;
        }

        var approvers = await PayRunApprovers.ListAsync(services, run, cancellationToken);

        return approvers.Count == 0
            ? " It waits for approval on its page, by someone who may approve pay runs."
            : $" It waits for approval on its page, by one of: {string.Join(", ", approvers)}.";
    }
}
