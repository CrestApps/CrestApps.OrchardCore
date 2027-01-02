using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Cancels a pay run that was not processed, as the button on its page does.
/// </summary>
internal sealed class CancelPayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "cancelPayRun";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, such as 12." },
            "reason": { "type": "string", "description": "Why, in a few words." }
          },
          "required": ["run"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Cancels a pay run that was not processed yet, with its draft pay statements. Nobody is paid by it, and it can't be opened again; createPayRun opens a new one for the period. A processed run is refused: voidPayStatement voids its statements one by one.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "Nothing was cancelled: there is no such pay run. Use listPayRuns to find its number.";
        }

        var number = run.Number;
        var reason = Read(arguments, "reason") ?? services.GetRequiredService<IStringLocalizer<CancelPayRunTool>>()["Cancelled through the AI assistant"];
        var result = await services.GetRequiredService<IPayRunService>().CancelAsync(run, reason, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Pay run {number} was not cancelled: {string.Join(" ", result.Errors)}";
        }

        run = await FindRunAsync(arguments, services, cancellationToken);

        var names = services.GetRequiredService<PayrollNames>();

        return JsonSerializer.Serialize(new
        {
            result = "Cancelled. Nobody is paid by it.",
            run = Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)),
        }, JsonOptions);
    }
}
