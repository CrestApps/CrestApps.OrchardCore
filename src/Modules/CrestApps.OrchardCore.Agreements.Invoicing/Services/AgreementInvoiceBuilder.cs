using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Writes what an agreement has to bill on an invoice, and the invoice in the agreement's record.
/// </summary>
internal static class AgreementInvoiceBuilder
{
    /// <summary>
    /// Gives what an invoice or plan of an agreement is called.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Its number and name.</returns>
    public static string NameOf(Agreement agreement)
        => $"{agreement.Number} {agreement.Name}".Trim();

    /// <summary>
    /// Gives who an agreement bills: its account.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The account.</returns>
    public static PartyRef PayerOf(Agreement agreement)
        => new(PartyKinds.Account, agreement.AccountId);

    /// <summary>
    /// Tells whether an invoice bills someone else than the account the agreement has now, such as the one it had before.
    /// Nothing charges those.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Whether it does.</returns>
    public static bool BillsSomeoneElse(Invoice invoice, Agreement agreement)
        => invoice.BillTo?.Party is { IsEmpty: false } payer && payer != PayerOf(agreement);

    /// <summary>
    /// Adds a line for each item. An invoice can't ask for nothing or less, so items that come to that are left for a
    /// later one.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="agreement">The agreement.</param>
    /// <param name="items">The items.</param>
    /// <returns>Whether the invoice has something to ask for.</returns>
    public static bool AddLines(Invoice invoice, Agreement agreement, IReadOnlyCollection<AgreementBillingItem> items)
    {
        if (items.Sum(item => item.Charge.Amount) <= 0)
        {
            return false;
        }

        WriteLines(invoice, agreement, items);

        return true;
    }

    /// <summary>
    /// Adds a line for each item, whatever they come to.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="agreement">The agreement.</param>
    /// <param name="items">The items.</param>
    public static void WriteLines(Invoice invoice, Agreement agreement, IReadOnlyCollection<AgreementBillingItem> items)
    {
        foreach (var item in items)
        {
            var charge = item.Charge;
            charge.InvoiceId = invoice.ItemId;
            charge.LineId = IdGenerator.GenerateId();

            invoice.Lines.Add(AgreementProductTax.WriteAgreed(item.Terms, new DocumentLine
            {
                Id = charge.LineId,
                Kind = charge.Kind switch
                {
                    AgreementBillingChargeKind.Overage => DocumentLineKind.Time,
                    _ => DocumentLineKind.Service,
                },
                ProductId = item.ProductId,
                Name = charge.Description,
                Description = item.Note,

                // A part of a period is one line of its amount: a rounded price times the quantity could miss it by a cent.
                Quantity = item.UnitPrice == charge.Amount ? 1 : charge.Quantity,
                Unit = item.Unit,
                UnitPrice = item.UnitPrice,
                ServiceStart = charge.ServiceStart,
                ServiceEnd = charge.ServiceEnd,
                SourceType = AgreementsConstants.RecordKind,
                SourceId = agreement.ItemId + "|" + charge.Key,
            }));
        }
    }

    /// <summary>
    /// Writes down that items are on an invoice.
    /// </summary>
    /// <param name="record">What was billed of the agreement.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="charges">The items' charges.</param>
    /// <param name="utcNow">The time.</param>
    public static void Record(AgreementBillingRecord record, Invoice invoice, IEnumerable<AgreementBillingCharge> charges, DateTime utcNow)
    {
        foreach (var charge in charges)
        {
            if (!record.Charges.Contains(charge))
            {
                charge.CreatedUtc = utcNow;
                record.Charges.Add(charge);
            }
        }

        record.Invoices.Add(new AgreementBillingInvoice { InvoiceId = invoice.ItemId, CreatedUtc = utcNow });
        record.IsSettled = false;
    }
}
