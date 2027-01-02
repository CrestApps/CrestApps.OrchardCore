using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Changes a draft invoice through the form of its page (<see cref="InvoiceDraftEditor"/>): only what the call gives
/// changes, and what a line keeps without showing it, such as the charge or the time it bills, stays with the line. An
/// issued invoice is refused with the way to correct it.
/// </summary>
internal sealed class UpdateDraftInvoiceTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateDraftInvoice";

    private const int MaxLines = 100;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "invoice": { "type": "string", "description": "The draft's id, from draftInvoice or findInvoices." },
            "customer": { "type": "string", "description": "Who it bills, as a party such as Account:7 or User:42, from findParty." },
            "customerName": { "type": "string", "description": "The name printed on it, when it isn't the customer's own." },
            "customerEmail": { "type": "string", "description": "The address it is sent to, when it isn't the customer's own." },
            "currency": { "type": "string", "description": "A three-letter currency code, such as USD. The prices are not converted." },
            "issueDate": { "type": ["string", "null"], "description": "The day it is dated, as yyyy-MM-dd; null to date it the day it is issued." },
            "paymentTermId": { "type": ["string", "null"], "description": "Its payment term, which sets the due date, by its name, such as Net 30, or its id." },
            "reference": { "type": ["string", "null"], "description": "A reference printed on it." },
            "purchaseOrderNumber": { "type": ["string", "null"], "description": "The customer's purchase order number." },
            "notes": { "type": ["string", "null"], "description": "Notes printed on it." },
            "lines": {
              "type": "array",
              "description": "Every line the invoice is to have, replacing its lines; a line with a saved line's id starts from that line. Left out, the lines stay.",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string", "description": "The id of a saved line to keep, from getInvoice." },
                  "description": { "type": "string", "description": "What is billed." },
                  "quantity": { "type": "number", "description": "How many; 1 for a new line when left out." },
                  "unitPrice": { "type": "number", "description": "The price of one." }
                },
                "additionalProperties": false
              }
            }
          },
          "required": ["invoice"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a draft invoice: who it bills, its lines, currency, issue date, payment term, reference, purchase order number or notes. Only what you give changes, and lines replace all of them: read them with getInvoice first and give back the ids of those to keep. It stays a draft. An issued invoice can't be changed: revise it with reviseInvoice, or correct it with a credit note.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (invoice, error) = await FindInvoiceAsync(services, Read(arguments, "invoice"), cancellationToken);

        if (invoice is null)
        {
            return $"Nothing was changed: {error}";
        }

        if (!InvoiceLifecycle.CanEdit(invoice))
        {
            return $"Nothing was changed: {InvoiceToolCorrections.Describe(invoice)}";
        }

        var model = new InvoiceEditViewModel();

        InvoiceDraftEditor.Build(invoice, model);

        var (billTo, refused) = await InvoicingToolDocument.ReadCustomerAsync(arguments, services, invoice.BillTo, cancellationToken);

        if (billTo is not null)
        {
            model.BillTo = billTo.Party.ToString();
            model.ContactName = billTo.Contact.Name;
            model.ContactEmail = billTo.Contact.Email;

            // The order number and the saved payment method were the customer's before.
            model.PurchaseOrderNumber = null;
            model.AutoCharge = false;
        }

        refused ??= Apply(arguments, model, invoice);

        if (refused is null)
        {
            (model.PaymentTermId, refused) = await InvoicingToolDocument.ReadPaymentTermAsync(arguments, services, model.PaymentTermId, cancellationToken);
        }

        if (refused is not null)
        {
            return $"Nothing was changed: {refused}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var before = invoice.BillTo?.Party ?? default;
        var charged = invoice.AutoCharge;

        invoice.BillTo = billTo ?? invoice.BillTo;
        InvoiceDraftEditor.Apply(model, invoice);

        if (InvoiceDraftEditor.BillsWorkOfAnother(invoice, before))
        {
            InvoicingToolDocument.Forget(services, invoice);

            return "Nothing was changed: the draft bills time or charges of the customer it was for, or takes off a deposit they paid. Draft a new invoice for the other customer, or leave those lines out in the same call.";
        }

        var invoices = services.GetRequiredService<IInvoiceManager>();
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();

        await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), invoice, settings, issueDate: null, cancellationToken);

        var validation = await invoices.ValidateAsync(invoice, cancellationToken);

        if (!validation.Succeeded)
        {
            InvoicingToolDocument.Forget(services, invoice);

            return $"Nothing was changed: {string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage))}";
        }

        await invoices.UpdateAsync(invoice, cancellationToken: cancellationToken);

        if (!await SaveAsync(services, cancellationToken))
        {
            return "Nothing was changed: the invoice changed at the same moment. Read it again in your next message.";
        }

        return Json(new
        {
            id = invoice.ItemId,
            status = ToCamel(invoice.Status.ToString()),
            customer = invoice.BillTo?.Contact?.Name,
            customerEmail = invoice.BillTo?.Contact?.Email,
            currency = invoice.Currency,
            total = invoice.Totals?.Total ?? 0m,
            lineCount = invoice.Lines.Count,
            issueDate = Date(invoice.IssueDate),
            adminUrl = InvoiceAdminPath(services, invoice.ItemId),
            message = string.Concat(
                $"The draft was changed and totals {Format(invoice.Totals?.Total ?? 0m, invoice.Currency)}. It is still a draft: nothing was issued or sent.",
                billTo is null ? null : " It bills another customer now: its reference, notes and payment term were kept unless you gave others, so tell the user to check them.",
                charged && !invoice.AutoCharge ? " It no longer charges a saved payment method by itself." : null),
        });
    }

    private static string Apply(AIFunctionArguments arguments, InvoiceEditViewModel model, Invoice invoice)
    {
        var error = InvoicingToolDocument.ApplyTexts(
            arguments,
            ("customerName", value => model.ContactName = value),
            ("customerEmail", value => model.ContactEmail = value),
            ("currency", value => model.Currency = value),
            ("reference", value => model.Reference = value),
            ("purchaseOrderNumber", value => model.PurchaseOrderNumber = value),
            ("notes", value => model.Notes = value));

        if (error is not null)
        {
            return error;
        }

        if (model.Currency?.Trim().Length != 3)
        {
            return "the currency must be a three-letter code, such as USD.";
        }

        if (!TryReadDate(arguments, "issueDate", out var issueDate))
        {
            return "write issueDate as yyyy-MM-dd.";
        }

        (var lines, error) = InvoicingToolDocument.ReadLines(arguments, invoice.Lines, MaxLines);

        model.IssueDate = arguments.ContainsKey("issueDate") ? issueDate : model.IssueDate;
        model.Lines = lines ?? model.Lines;

        return error;
    }
}
