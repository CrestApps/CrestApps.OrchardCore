using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Drafts a deposit invoice for a part of a draft invoice, as the Ask for a deposit button of its page does.
/// </summary>
internal sealed class RequestInvoiceDepositTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "requestInvoiceDeposit";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft invoice the deposit is for, by its id from draftInvoice or findInvoices." },
            "percent": { "type": "number", "description": "The percent of the invoice's total to ask for." },
            "amount": { "type": "number", "description": "The amount to ask for, instead of a percent." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Drafts a deposit invoice for a percent or an amount of a draft invoice. Issue and send the deposit invoice with issueInvoice; once it is paid, take it off the invoice with deductInvoiceDeposit.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadDecimal(arguments, "percent", out var percent) || !TryReadDecimal(arguments, "amount", out var amount) || percent is null == amount is null)
        {
            return "Nothing was drafted: give either percent or amount, as a number.";
        }

        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was drafted: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var result = await services.GetRequiredService<IInvoicePrepaymentService>().RequestDepositAsync(invoice.ItemId, percent, amount, cancellationToken);

        NoteCommand(services, result);

        if (!result.Succeeded || result.Invoice is not { } deposit)
        {
            return $"Nothing was drafted: {string.Join(" ", result.Errors)}";
        }

        return Json(new
        {
            id = deposit.ItemId,
            forInvoiceId = invoice.ItemId,
            status = ToCamel(deposit.Status.ToString()),
            currency = deposit.Currency,
            total = deposit.Totals?.Total ?? 0m,
            adminUrl = InvoiceAdminPath(services, deposit.ItemId),
            message = $"A deposit invoice of {Format(deposit.Totals?.Total ?? 0m, deposit.Currency)} was drafted. Issue and send it; once it is paid, take it off the invoice with deductInvoiceDeposit.",
        });
    }
}
