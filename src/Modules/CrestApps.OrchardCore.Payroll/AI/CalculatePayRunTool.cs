using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Calculates a pay run for everyone in it and answers with its totals and what blocks it.
/// </summary>
internal sealed class CalculatePayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "calculatePayRun";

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
    public override string Description => "Calculates a pay run for everyone in it, from the time sheets, salaries, deductions and inputs as they are now, and answers with its totals, what blocks it and its warnings with the names of the people. A run that waits for approval or is approved has to be approved again after it. It pays nobody.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "There is no such pay run. Use listPayRuns to find its number.";
        }

        var result = await services.GetRequiredService<IPayRunService>().CalculateAsync(run, user, cancellationToken: cancellationToken);

        if (!result.Succeeded)
        {
            return $"Pay run {run.Number} was not calculated: {string.Join(" ", result.Errors)}";
        }

        // The service reads the run again and changes that one.
        run = await FindRunAsync(arguments, services, cancellationToken);

        var names = services.GetRequiredService<PayrollNames>();
        var currency = (await services.GetRequiredService<EmployerStore>().FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;
        var (blockers, warnings) = await DescribeIssuesAsync(run, services, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            result = blockers.Count == 0
                ? "Calculated. Nothing blocks it, so submitPayRun can send it for approval."
                : "Calculated. It cannot be submitted until the blockers are fixed and it is calculated again.",
            run = Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)),
            totals = DescribeTotals(run, currency),
            blockers,
            warnings,
        }, JsonOptions);
    }
}
