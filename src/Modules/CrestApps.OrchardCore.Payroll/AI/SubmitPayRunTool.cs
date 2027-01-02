using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Sends a calculated pay run to the people who approve it. Nobody approves or pays a run through a tool.
/// </summary>
internal sealed class SubmitPayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "submitPayRun";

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
    public override string Description => "Sends a calculated pay run with no blocker for approval. Someone else approves it on the pay run's page, and it pays nobody until it is processed after that.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "There is no such pay run. Use listPayRuns to find its number.";
        }

        var result = await services.GetRequiredService<IPayRunService>().SubmitAsync(run, user, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Pay run {run.Number} was not submitted: {string.Join(" ", result.Errors)}";
        }

        // The service reads the run again and changes that one.
        run = await FindRunAsync(arguments, services, cancellationToken);

        var names = services.GetRequiredService<PayrollNames>();

        return JsonSerializer.Serialize(new
        {
            result = run.Status == PayRunStatus.Approved
                ? "Submitted, and approved without waiting for anyone. Someone who may process pay runs pays it on its page."
                : "Submitted. It waits for someone else to approve it on its page.",
            run = Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)),
        }, JsonOptions);
    }
}
