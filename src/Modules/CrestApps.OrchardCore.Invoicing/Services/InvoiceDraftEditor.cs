using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Moves a draft invoice to and from the editor's plain form: each row keeps its id, a row marked to remove goes, and
/// the blank row the editor offers is kept only when something was typed in it.
/// </summary>
internal static class InvoiceDraftEditor
{
    /// <summary>
    /// Fills the editor from a draft, with one blank row to fill in.
    /// </summary>
    public static void Build(Invoice invoice, InvoiceEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(model);

        model.ItemId = invoice.ItemId;
        model.BillTo = invoice.BillTo?.Party.IsEmpty == false ? invoice.BillTo.Party.ToString() : null;
        model.ContactName = invoice.BillTo?.Contact?.Name;
        model.ContactEmail = invoice.BillTo?.Contact?.Email;
        model.Currency = invoice.Currency;
        model.IssueDate = invoice.IssueDate;
        model.PaymentTermId = invoice.PaymentTermId;
        model.PurchaseOrderNumber = invoice.PurchaseOrderNumber;
        model.Reference = invoice.Reference;
        model.PricesIncludeTax = invoice.PricesIncludeTax;
        model.AllowPartialPayment = invoice.AllowPartialPayment;
        model.AutoCharge = invoice.AutoCharge;
        model.LateFeesExempt = invoice.LateFeesExempt;
        model.Schedule = [.. (invoice.Schedule ?? []).Select(part => new InvoiceScheduleRowViewModel { DueDate = part.DueDate, Amount = part.Amount, Percent = part.Percent })];
        model.Notes = invoice.Notes;
        model.Terms = invoice.Terms;
        model.Footer = invoice.Footer;
        model.InternalNote = invoice.InternalNote;
        model.Totals = invoice.Totals;
        model.Taxes = invoice.Taxes ?? [];

        model.Lines = BuildLines(invoice.Lines);
        AddBlankRowWhenEmpty(model.Lines);
    }

    /// <summary>
    /// Gets whether a draft now bills someone else for what belongs to the customer it billed before: their unbilled time
    /// and charges, or a deposit they paid.
    /// </summary>
    /// <param name="invoice">The draft as it was changed.</param>
    /// <param name="before">Who it billed before the change.</param>
    /// <returns><see langword="true"/> when such a line is still on it.</returns>
    public static bool BillsWorkOfAnother(Invoice invoice, PartyRef before)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        return !before.IsEmpty &&
            invoice.BillTo?.Party != before &&
            invoice.Lines.Any(line => string.Equals(line.SourceType, InvoicePrepayments.SourceType, StringComparison.Ordinal) ||
                invoice.BilledItems.Any(item => string.Equals(item.LineId, line.Id, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Lines are added in the browser; a document with none starts with one row to fill in.
    /// </summary>
    public static void AddBlankRowWhenEmpty(List<InvoiceLineEditViewModel> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0)
        {
            lines.Add(new InvoiceLineEditViewModel { Quantity = 1m });
        }
    }

    /// <summary>
    /// Fills the editor of a draft credit note. It credits the invoice's lines only, so it offers no blank row.
    /// </summary>
    public static void Build(CreditNote creditNote, CreditNoteEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(creditNote);
        ArgumentNullException.ThrowIfNull(model);

        model.ItemId = creditNote.ItemId;
        model.InvoiceId = creditNote.InvoiceId;
        model.InvoiceNumber = creditNote.InvoiceNumber;
        model.Reason = creditNote.Reason;
        model.Disposition = creditNote.Disposition;
        model.Notes = creditNote.Notes;
        model.Currency = creditNote.Currency;
        model.Totals = creditNote.Totals;
        model.Taxes = creditNote.Taxes ?? [];
        model.Lines = BuildLines(creditNote.Lines);
    }

    /// <summary>
    /// Writes what was posted onto a draft credit note. Totals are worked out after, by the calculator.
    /// </summary>
    public static void Apply(CreditNoteEditViewModel model, CreditNote creditNote)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(creditNote);

        creditNote.Reason = Clean(model.Reason);
        creditNote.Disposition = model.Disposition;
        creditNote.Notes = Clean(model.Notes);

        // Only the lines it already credits: a row the editor did not start from is not added.
        ApplyLines(model.Lines?.Where(row => !string.IsNullOrEmpty(row?.Id)), creditNote, keepText: true);
    }

    /// <summary>
    /// The editor's rows for the lines of an invoice or a credit note.
    /// </summary>
    public static List<InvoiceLineEditViewModel> BuildLines(IEnumerable<DocumentLine> lines)
        => [.. (lines ?? []).Select(line => new InvoiceLineEditViewModel
        {
            Id = line.Id,
            Kind = line.Kind,
            Name = line.Name,
            Description = line.Description,
            Quantity = line.HasAmount ? line.Quantity : null,
            Unit = line.Unit,
            UnitPrice = line.HasAmount ? line.UnitPrice : null,
            DiscountPercent = line.DiscountPercent,
            TaxCategoryCode = line.TaxCategoryCode,
            ProductId = line.ProductId,
            Sku = line.Sku,
            Total = line.HasAmount ? line.Total : null,
            TaxAmount = line.HasAmount ? line.TaxAmount : null,
            TaxRate = line.HasAmount ? GetRate(line) : null,
        })];

    /// <summary>
    /// Writes what was posted onto the draft. Totals are not touched: they are worked out after, by the calculator.
    /// </summary>
    public static void Apply(InvoiceEditViewModel model, Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(invoice);

        invoice.BillTo ??= new DocumentParty();
        invoice.BillTo.Party = PartyRef.TryParse(model.BillTo?.Trim(), out var party) ? party : default;
        if (!string.Equals(invoice.BillTo.Contact?.Email, Clean(model.ContactEmail), StringComparison.OrdinalIgnoreCase))
        {
            // Someone else, whom the store chose to bill.
            invoice.BillTo.ContactOnlyReceives = false;
        }

        invoice.BillTo.Contact = (invoice.BillTo.Contact ?? new ContactInfo()) with
        {
            Name = Clean(model.ContactName),
            Email = Clean(model.ContactEmail),
        };

        invoice.Currency = Clean(model.Currency)?.ToUpperInvariant();
        invoice.IssueDate = model.IssueDate;
        invoice.PaymentTermId = Clean(model.PaymentTermId);
        invoice.PurchaseOrderNumber = Clean(model.PurchaseOrderNumber);
        invoice.Reference = Clean(model.Reference);
        invoice.PricesIncludeTax = model.PricesIncludeTax;
        invoice.AllowPartialPayment = model.AllowPartialPayment;
        invoice.AutoCharge = model.AutoCharge;
        invoice.LateFeesExempt = model.LateFeesExempt;

        // Rows without a date and an amount or percent are the empty ones left to add more.
        if (model.CanSchedule || model.Schedule.Count > 0)
        {
            invoice.Schedule = [.. (model.Schedule ?? [])
                .Where(row => row.DueDate.HasValue && (row.Amount.HasValue || row.Percent.HasValue))
                .OrderBy(row => row.DueDate)
                .Select(row => new InvoiceInstallment { DueDate = row.DueDate.Value, Amount = row.Amount, Percent = row.Percent })];
        }

        invoice.Notes = Clean(model.Notes);
        invoice.Terms = Clean(model.Terms);
        invoice.Footer = Clean(model.Footer);
        invoice.InternalNote = Clean(model.InternalNote);

        ApplyLines(model.Lines, invoice, keepText: false);
    }

    /// <summary>
    /// Writes the editor's rows onto the lines of an invoice or a credit note: each row keeps its saved line (with what the
    /// editor doesn't show, such as the line it credits or its manual taxes), a row ticked Remove goes, and a blank row is
    /// ignored.
    /// </summary>
    public static void ApplyLines(IEnumerable<InvoiceLineEditViewModel> rows, InvoicingDocument document, bool keepText, Action<InvoiceLineEditViewModel, DocumentLine> applyRow = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var existing = document.Lines.Where(line => !string.IsNullOrEmpty(line.Id)).ToDictionary(line => line.Id, StringComparer.Ordinal);
        var lines = new List<DocumentLine>();

        foreach (var row in rows ?? [])
        {
            if (row is null || row.Remove || IsBlank(row))
            {
                continue;
            }

            // A row keeps what the editor does not show (its source, service period, manual taxes) from the saved line.
            var line = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var saved)
                ? saved
                : new DocumentLine { Id = IdGenerator.GenerateId() };

            // A credit note's line keeps what the line it credits says; only its amounts change.
            if (!keepText || string.IsNullOrEmpty(line.Name))
            {
                // Why a line isn't taxed was said of the product and category it had.
                if (!string.Equals(line.ProductId ?? string.Empty, Clean(row.ProductId) ?? string.Empty, StringComparison.Ordinal) ||
                    !string.Equals(line.TaxCategoryCode ?? string.Empty, Clean(row.TaxCategoryCode) ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    line.TaxTreatment = null;
                    line.TaxTreatmentReason = null;
                }

                line.Kind = row.Kind;
                line.Name = Clean(row.Name);
                line.Description = Clean(row.Description);
                line.Unit = Clean(row.Unit);
                line.TaxCategoryCode = Clean(row.TaxCategoryCode);
                line.ProductId = Clean(row.ProductId);
                line.Sku = Clean(row.Sku);
            }

            if (line.HasAmount)
            {
                line.Quantity = row.Quantity ?? 1m;
                line.UnitPrice = row.UnitPrice ?? 0m;
                line.DiscountPercent = row.DiscountPercent is > 0m ? row.DiscountPercent : null;
            }
            else
            {
                line.Quantity = 0m;
                line.UnitPrice = 0m;
                line.DiscountPercent = null;
                line.DiscountAmount = null;
            }

            applyRow?.Invoke(row, line);

            lines.Add(line);
        }

        document.Lines = lines;
    }

    // The blank row offered at the end, left as it was: nothing typed but its default quantity.
    private static bool IsBlank(InvoiceLineEditViewModel row)
        => string.IsNullOrEmpty(row.Id) &&
            string.IsNullOrWhiteSpace(row.Name) &&
            string.IsNullOrWhiteSpace(row.Description) &&
            row.UnitPrice is null or 0m;

    // The rate the line's own taxes add up to (a compound tax on the net plus the others), or null for a line not worked
    // out yet, so the editor estimates its tax only once the server has given it its taxes.
    private static decimal? GetRate(DocumentLine line)
    {
        var taxes = (line.Taxes ?? []).Where(tax => tax is not null && tax.Treatment == CrestApps.OrchardCore.Taxation.Models.TaxTreatment.Taxable).ToList();

        if (taxes.Count == 0)
        {
            return line.Net != 0m || line.Total != 0m ? 0m : null;
        }

        var simple = taxes.Where(tax => !tax.IsCompound).Sum(tax => tax.Rate);
        var factor = (1m + simple / 100m) * taxes.Where(tax => tax.IsCompound).Aggregate(1m, (product, tax) => product * (1m + tax.Rate / 100m));

        return Math.Round((factor - 1m) * 100m, 3);
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
