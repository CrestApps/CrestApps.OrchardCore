using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Charges the next late fee due on an overdue invoice, as the Charge late fee button of its page does.
/// </summary>
internal sealed class AssessLateFeeTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "assessLateFee";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The overdue invoice's number, such as INV-1001, or its id from findInvoices." }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Charges the next late fee that is due on an overdue invoice now, by the store's late-fee policies: an issued debit note the customer owes, e-mailed to them when the policy says so. The amount is the policy's, never yours. It says so when no fee is due. To waive a fee, void its debit note.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was charged: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        LateFeeResult result;

        try
        {
            result = await services.GetRequiredService<ILateFeeService>().AssessAsync(invoice.ItemId, await TodayAsync(services), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MarkSessionClosed(services);

            return "Charging the late fee stopped with an error. Check the invoice's page before trying again.";
        }

        if (result.Errors.Count > 0)
        {
            MarkSessionClosed(services);
        }

        // A fee that couldn't be issued is a draft: nobody owes it yet.
        var charged = result.DebitNotes.Where(note => note.Status != InvoiceStatus.Draft).ToList();
        var drafts = result.DebitNotes.Where(note => note.Status == InvoiceStatus.Draft).ToList();

        return Json(new
        {
            id = invoice.ItemId,
            number = invoice.Number,
            charged = charged.Count > 0,
            debitNotes = charged.Select(note => new { id = note.ItemId, number = note.Number, currency = note.Currency, total = note.Totals?.Total ?? 0m }),
            notIssued = drafts.Count > 0 ? drafts.Select(note => new { id = note.ItemId, currency = note.Currency, total = note.Totals?.Total ?? 0m, adminUrl = InvoiceAdminPath(services, note.ItemId) }) : null,
            errors = result.Errors.Count > 0 ? result.Errors : null,
            message = string.Concat(
                charged.Count switch
                {
                    > 0 => $"A late fee was charged on invoice {invoice.Number}: {string.Join(", ", charged.Select(note => $"{note.Number} of {Format(note.Totals?.Total ?? 0m, note.Currency)}"))}.",
                    _ when result.Errors.Count > 0 => "No late fee was charged; read the errors.",
                    _ => $"No late fee is due on invoice {invoice.Number} now, so nothing was charged.",
                },
                drafts.Count > 0 ? " A fee was drafted but not issued, so the customer doesn't owe it yet: a person issues or deletes it on its page." : null),
        });
    }
}
