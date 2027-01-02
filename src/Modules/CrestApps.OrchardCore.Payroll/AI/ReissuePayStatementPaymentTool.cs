using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Stops a payment of a final pay statement and pays it again, as its page does.
/// </summary>
internal sealed class ReissuePayStatementPaymentTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "reissuePayStatementPayment";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "statement": { "type": "string", "description": "The pay statement's number, as getPayRun shows it once the run is processed." },
            "payment": { "type": "integer", "minimum": 1, "description": "Which payment of the statement, by its number in getPayStatement. Needed when the statement has more than one." },
            "byCheck": { "type": "boolean", "description": "True to pay a deposit again by check." },
            "reason": { "type": "string", "description": "Why, in a few words, such as a lost check or a closed account." }
          },
          "required": ["statement", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Stops one payment of a final pay statement, such as a lost check or a deposit that came back, and pays the same amount again, by the same method or by check. The pay itself stays as it is. A payment that is in a bank file or was cashed can't be stopped, so it is not paid again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <summary>
    /// Finds the payment a call is about.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="statement">The pay statement.</param>
    /// <returns>The position of the payment, or why there is none to pay again.</returns>
    internal static (int Index, string Error) FindPayment(AIFunctionArguments arguments, PayStatement statement)
    {
        if (!TryReadNumber(arguments, "payment", out var number))
        {
            return (-1, "the payment is a number, as getPayStatement shows it.");
        }

        if (number is null && statement.Payments.Count != 1)
        {
            return (-1, $"the statement has {statement.Payments.Count} payments. Say which one, by its number in getPayStatement.");
        }

        var position = number ?? 1;

        if (position != decimal.Truncate(position) || position < 1 || position > statement.Payments.Count)
        {
            return (-1, $"the statement has no payment {position:0.##}. getPayStatement numbers them.");
        }

        var index = (int)position - 1;

        var payment = statement.Payments[index];

        // A payment that was tried and refused can be tried again. One that was never heard of is paid by processing the run,
        // which can't pay it twice: a new attempt could, had the first one gone out just before the site stopped.
        return string.IsNullOrEmpty(payment.ReferenceId) && string.IsNullOrEmpty(payment.Problem)
            ? (-1, "that payment was not made yet, so there is nothing to stop. processPayRun pays what is left of the run.")
            : (index, null);
    }

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindStatementAsync(arguments, services, cancellationToken) is not { } statement)
        {
            return "Nothing was paid again: there is no such pay statement. getPayRun shows the number of each person's statement.";
        }

        if (!TryReadFlag(arguments, "byCheck", out var byCheck))
        {
            return "Nothing was paid again: byCheck is true or false.";
        }

        if (Read(arguments, "reason") is not { } reason)
        {
            return "Nothing was paid again: say why the payment is paid again, in the reason argument.";
        }

        var (index, error) = FindPayment(arguments, statement);

        if (error is not null)
        {
            return $"Nothing was paid again: {error}";
        }

        var number = statement.Number;
        var attempt = statement.Payments[index].Attempt;
        var wentOut = !string.IsNullOrEmpty(statement.Payments[index].ReferenceId);
        var service = services.GetRequiredService<IPayRunService>();
        var result = byCheck == true
            ? await service.ReissuePaymentAsync(statement, index, user, reason, NetPayMethod.Check, cancellationToken)
            : await service.ReissuePaymentAsync(statement, index, user, reason, cancellationToken);

        // The service reads the statement again and changes that one.
        statement = await FindStatementAsync(arguments, services, cancellationToken);

        var payment = statement.Payments[index];

        if (payment.Attempt == attempt)
        {
            return $"Nothing was paid again: {string.Join(" ", result.Errors)}";
        }

        return JsonSerializer.Serialize(new
        {
            result = (result.Succeeded, wentOut) switch
            {
                (true, true) => "The payment was stopped and paid again.",
                (true, false) => "The payment that had not gone out is paid now.",
                (false, true) => "The payment was stopped, and could not be paid again, for the reasons in problems. Fix them, then call this tool again.",
                _ => "The payment still could not be made, for the reasons in problems. Fix them, then call this tool again.",
            },
            statement = number,
            person = statement.Snapshot?.EmployeeName,
            currency = statement.Currency,
            amount = payment.Amount,
            method = PayStatementAnswers.Method(payment.Method),
            reference = payment.Reference,
            problems = result.Errors,
        }, JsonOptions);
    }
}
