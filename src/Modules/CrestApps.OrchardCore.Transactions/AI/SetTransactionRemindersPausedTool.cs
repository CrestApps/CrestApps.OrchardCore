using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.AI;

/// <summary>
/// Pauses or resumes the scheduled payment reminders of one transaction, as the button of its page does
/// (<see cref="ITransactionCommandService.SetRemindersPausedAsync"/>).
/// </summary>
internal sealed class SetTransactionRemindersPausedTool : TransactionAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setTransactionRemindersPaused";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "transactionId": {
          "type": "string",
          "description": "The transaction's id, from listTransactions. An invoice's transaction has the invoice's number."
        },
        "paused": {
          "type": "boolean",
          "description": "true pauses its scheduled payment reminders; false resumes them."
        }
      },
      "required": ["transactionId", "paused"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Pauses or resumes the scheduled payment reminders of one transaction, such as an invoice in dispute. A reminder sent by hand still goes, and the balance stays owed. To stop reminders for everything a customer owes, use setPartyCollectionSettings.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadBool(arguments, "paused", out var given) || given is not { } paused)
        {
            return "Nothing was changed: give paused as true or false.";
        }

        var (transaction, error) = await FindTransactionAsync(services, ReadString(arguments, "transactionId"), cancellationToken);

        if (transaction is null)
        {
            return error;
        }

        if (transaction.RemindersPaused == paused)
        {
            return Json(new
            {
                id = transaction.ItemId,
                invoiceNumber = transaction.InvoiceNumber,
                remindersPaused = paused,
                changed = false,
                message = $"Nothing changed: its scheduled reminders were {(paused ? "paused" : "on")} already.",
            });
        }

        var result = await services.GetRequiredService<ITransactionCommandService>().SetRemindersPausedAsync(transaction.ItemId, paused, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was changed: {string.Join(" ", result.Errors)}";
        }

        return Json(new
        {
            id = transaction.ItemId,
            invoiceNumber = transaction.InvoiceNumber,
            remindersPaused = paused,
            changed = true,
            message = paused
                ? "Its scheduled reminders are paused. A reminder sent by hand still goes, and the balance stays owed."
                : "Its scheduled reminders are on again.",
        });
    }
}
