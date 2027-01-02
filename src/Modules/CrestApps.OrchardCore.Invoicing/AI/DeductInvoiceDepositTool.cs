using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Takes a paid deposit off a draft invoice, as the Deduct button of its page does. When it isn't clear which deposit is
/// meant, it changes nothing and lists them.
/// </summary>
internal sealed class DeductInvoiceDepositTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deductInvoiceDeposit";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft invoice to take the deposit off, by its id from draftInvoice or findInvoices." },
            "depositInvoice": { "type": "string", "description": "The paid deposit invoice's number or id. Left out, the only one the customer has is taken; when they have several, they are listed and nothing changes." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Takes what a customer paid on a deposit invoice off a draft invoice for the same customer. It needs no deposit when the customer has just one; when they have several, it lists them for you to choose.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was taken off: {error}";
        }

        var prepayments = services.GetRequiredService<IInvoicePrepaymentService>();
        var given = Read(arguments, "depositInvoice");
        var deposits = await prepayments.ListDeductibleAsync(invoice.ItemId, cancellationToken);
        var matches = given is null
            ? deposits
            : [.. deposits.Where(candidate => string.Equals(candidate.ItemId, given, StringComparison.Ordinal) || string.Equals(candidate.Number, given, StringComparison.OrdinalIgnoreCase))];

        if (matches.Count != 1)
        {
            return Json(new
            {
                deducted = false,
                deposits = deposits.Select(candidate => new { id = candidate.ItemId, number = candidate.Number, currency = candidate.Currency, total = candidate.Totals?.Total ?? 0m }),
                message = deposits.Count == 0
                    ? "Nothing was taken off: this draft has no paid deposit of its customer left to take off."
                    : "Nothing was taken off: call again with the id of one of these deposits.",
            });
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var deposit = matches[0];
        var result = await prepayments.DeductAsync(invoice.ItemId, deposit.ItemId, cancellationToken);

        NoteCommand(services, result);

        if (!result.Succeeded)
        {
            return $"Nothing was taken off: {string.Join(" ", result.Errors)}";
        }

        var changed = result.Invoice ?? invoice;

        return Json(new
        {
            id = changed.ItemId,
            deducted = true,
            depositInvoice = deposit.Number,
            currency = changed.Currency,
            total = changed.Totals?.Total ?? 0m,
            message = $"Deposit {deposit.Number} was taken off the draft, which now totals {Format(changed.Totals?.Total ?? 0m, changed.Currency)}.",
        });
    }
}
