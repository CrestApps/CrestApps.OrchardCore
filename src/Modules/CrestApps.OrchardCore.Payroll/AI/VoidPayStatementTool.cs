using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Voids a final pay statement, as its page does.
/// </summary>
internal sealed class VoidPayStatementTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "voidPayStatement";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "statement": { "type": "string", "description": "The pay statement's number, as getPayRun shows it once the run is processed." },
            "reason": { "type": "string", "description": "Why, in a few words. It is kept on the reversing statement." }
          },
          "required": ["statement", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Voids one person's final pay statement: a statement that reverses it is written, the year's totals and the hours are given back, and its payments are stopped when they did not go out yet. Use it when the pay itself was wrong. When only the payment failed or was lost, use reissuePayStatementPayment. It can't be undone; the right pay is paid in a new pay run.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindStatementAsync(arguments, services, cancellationToken) is not { } statement)
        {
            return "Nothing was voided: there is no such pay statement. getPayRun shows the number of each person's statement.";
        }

        if (Read(arguments, "reason") is not { } reason)
        {
            return "Nothing was voided: say why the statement is voided, in the reason argument.";
        }

        var number = statement.Number;
        var result = await services.GetRequiredService<IPayRunService>().VoidStatementAsync(statement, user, reason, cancellationToken);

        // The reversing statement tells a void with payments that could not be stopped from one that was refused.
        if (result.Statement is not { } reversal)
        {
            return $"Pay statement {number} was not voided: {string.Join(" ", result.Errors)}";
        }

        return JsonSerializer.Serialize(new
        {
            result = result.Errors.Count == 0
                ? "Voided, and its payments were stopped."
                : "Voided, but some of its money went out already, for the reasons in problems.",
            statement = number,
            reversedBy = reversal.Number,
            person = reversal.Snapshot?.EmployeeName,
            currency = reversal.Currency,
            gross = reversal.Gross,
            net = reversal.Net,
            problems = result.Errors,
        }, JsonOptions);
    }
}
