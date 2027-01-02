using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Removes hours or an amount that was entered for one person in an open pay run.
/// </summary>
internal sealed class DeletePayRunInputTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "deletePayRunInput";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, such as 12." },
            "input": { "type": "string", "description": "The id of the input, from the inputs of getPayRun." }
          },
          "required": ["run", "input"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Removes one input, such as a bonus that was entered by mistake, from an open pay run. Find its id with getPayRun. A run that was already calculated is calculated again for the person, and needs approval again when it had it. To change an input, remove it and add the right one with addPayRunInput.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "Nothing was removed: there is no such pay run. Use listPayRuns to find its number.";
        }

        var inputs = services.GetRequiredService<PayRunInputService>();

        if (Read(arguments, "input") is not { } inputId || await inputs.FindAsync(run, inputId, cancellationToken) is not { } input)
        {
            return $"Nothing was removed: pay run {run.Number} has no such input. getPayRun lists its inputs with their ids.";
        }

        var wasCalculated = run.Status != PayRunStatus.Draft;
        var records = services.GetRequiredService<PayrollAIRecords>();
        var code = (await records.ListCodesAsync(cancellationToken)).GetValueOrDefault(input.PayCodeId ?? string.Empty);
        var person = (await records.GetStaffAsync([input.StaffMemberId], cancellationToken)).GetValueOrDefault(input.StaffMemberId ?? string.Empty)?.DisplayName;
        var result = await inputs.RemoveAsync(run, input, user, cancellationToken);

        if (result.Error is { } refused)
        {
            return $"Nothing was removed: {refused}";
        }

        return JsonSerializer.Serialize(new
        {
            result = result.NeedsCalculation
                ? "Removed, and the run could not be calculated again, for the reasons in warnings. It can't be paid before it is."
                : wasCalculated
                ? "Removed, and calculated again for the person. The run needs approval again if it had it."
                : "Removed. The run is not calculated yet.",
            run = run.Number,
            person,
            payCode = code?.Code,
            name = code?.Name,
            hours = input.Hours,
            amount = input.Amount,
            warnings = result.Warnings,
        }, JsonOptions);
    }
}
