using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Deletes a draft invoice, as the Delete button of its page does; what it billed can be billed again. An issued invoice
/// is never deleted.
/// </summary>
internal sealed class DeleteDraftInvoiceTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteDraftInvoice";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft's id, from draftInvoice or findInvoices." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a draft invoice for good. The charges and the time it billed can be billed again. An issued invoice is never deleted: void it with voidInvoice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was deleted: {error}";
        }

        if (!InvoiceLifecycle.CanDelete(invoice))
        {
            return $"Nothing was deleted: {(string.IsNullOrEmpty(invoice.Number) ? "the invoice" : $"invoice {invoice.Number}")} is {ToCamel(invoice.Status.ToString())}, and only a draft is deleted. An issued invoice is voided instead: preview it with previewInvoiceAction.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        if (!await services.GetRequiredService<IInvoiceManager>().DeleteAsync(invoice, cancellationToken) || !await SaveAsync(services, cancellationToken))
        {
            return "Nothing was deleted: the invoice changed at the same moment. Read it again in your next message.";
        }

        return Json(new
        {
            id = invoice.ItemId,
            deleted = true,
            customer = invoice.BillTo?.Contact?.Name,
            currency = invoice.Currency,
            total = invoice.Totals?.Total ?? 0m,
            message = "The draft invoice was deleted. What it billed can be billed again.",
        });
    }
}
