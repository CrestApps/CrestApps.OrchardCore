using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Drafts a revision of an open invoice nothing was paid on, as the Revise button of its page does: issuing the revision
/// voids the invoice it revises.
/// </summary>
internal sealed class ReviseInvoiceTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "reviseInvoice";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The issued invoice's number, such as INV-1001, or its id from findInvoices." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Drafts a revision of an issued invoice nothing was paid on: a copy to correct with updateDraftInvoice. The issued invoice stays owed until someone issues the revision on its page, which voids it: issueInvoice refuses a revision. To only take an amount off, use a credit note.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was drafted: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var result = await services.GetRequiredService<IInvoiceCommandService>().ReviseAsync(invoice.ItemId, cancellationToken);

        NoteCommand(services, result);

        if (!result.Succeeded || result.Invoice is not { } revision)
        {
            return $"Nothing was drafted: {string.Join(" ", result.Errors)}";
        }

        return Json(new
        {
            id = revision.ItemId,
            revises = invoice.Number,
            status = ToCamel(revision.Status.ToString()),
            currency = revision.Currency,
            total = revision.Totals?.Total ?? 0m,
            adminUrl = InvoiceAdminPath(services, revision.ItemId),
            message = $"A revision of invoice {invoice.Number} was drafted. Correct it with updateDraftInvoice. A person issues it on its page, which voids invoice {invoice.Number}; until then that one is owed.",
        });
    }
}
