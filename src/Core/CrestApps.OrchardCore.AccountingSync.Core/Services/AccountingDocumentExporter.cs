using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Sends issued invoices, issued credit notes and releases of prepaid revenue to the accounting package. A document goes
/// out once, as it was issued: the package's copy is never edited afterwards, only voided when the site voids or replaces
/// the invoice, and changes made in the package are never brought back.
/// </summary>
public sealed class AccountingDocumentExporter
{
    private readonly IInvoiceManager _invoices;
    private readonly ICreditNoteStore _creditNotes;
    private readonly AccountingSyncEntryStore _entries;
    private readonly IAccountingMappingManager _mappings;
    private readonly IEnumerable<IPrepaidRevenueSource> _prepaidSources;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingDocumentExporter"/> class.
    /// </summary>
    public AccountingDocumentExporter(
        IInvoiceManager invoices,
        ICreditNoteStore creditNotes,
        AccountingSyncEntryStore entries,
        IAccountingMappingManager mappings,
        IEnumerable<IPrepaidRevenueSource> prepaidSources)
    {
        _invoices = invoices;
        _creditNotes = creditNotes;
        _entries = entries;
        _mappings = mappings;
        _prepaidSources = prepaidSources;
    }

    /// <summary>
    /// Sends an issued invoice.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="settings">The sync settings.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the try came to.</returns>
    public async Task<AccountingSyncStep> ExportInvoiceAsync(IAccountingProvider provider, AccountingSyncSettings settings, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var invoice = await _invoices.FindByIdAsync(entry.LocalId, cancellationToken);

        if (invoice is null)
        {
            return AccountingSyncStep.Fail("The invoice no longer exists.", canRetry: false);
        }

        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval)
        {
            return AccountingSyncStep.Fail("The invoice is not issued, so it is not sent.", canRetry: false);
        }

        if (invoice.Status == InvoiceStatus.Void)
        {
            return AccountingSyncStep.Done("The invoice was voided before it was sent, so nothing was sent.");
        }

        var document = new AccountingDocument
        {
            Kind = AccountingSyncConstants.EntryKinds.Invoice,
            DueDate = invoice.DueDate,
        };

        if (await FillAsync(document, invoice, provider, settings, entry, cancellationToken) is { } waiting)
        {
            return waiting;
        }

        return await CreateAsync(provider, document, cancellationToken);
    }

    /// <summary>
    /// Voids at the package an invoice the site voided or replaced. The void follows the invoice's own export: it waits
    /// while the invoice is being sent, and has nothing to do when the invoice was never sent.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the try came to.</returns>
    public async Task<AccountingSyncStep> ExportInvoiceVoidAsync(IAccountingProvider provider, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var invoiceEntry = await _entries.FindByKeyAsync(AccountingSyncKeys.Export(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, entry.LocalId), cancellationToken);

        if (invoiceEntry is { Status: LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed })
        {
            return AccountingSyncStep.Wait($"The void waits for invoice {entry.LocalNumber} to be sent.");
        }

        if (invoiceEntry is not { Status: LeasedWorkItemStatus.Completed } || string.IsNullOrEmpty(invoiceEntry.ExternalId))
        {
            return AccountingSyncStep.Done($"Invoice {entry.LocalNumber} was not sent to {provider.DisplayName}, so there is nothing to void.");
        }

        var result = await provider.VoidInvoiceAsync(invoiceEntry.ExternalId, entry.ItemId, cancellationToken);

        return result is { Succeeded: true }
            ? AccountingSyncStep.Done($"Voided in {provider.DisplayName}.", invoiceEntry.ExternalId, invoiceEntry.ExternalNumber)
            : AccountingSyncStep.Fail(result);
    }

    /// <summary>
    /// Sends an issued credit note, linked to its invoice when the invoice was sent.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="settings">The sync settings.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the try came to.</returns>
    public async Task<AccountingSyncStep> ExportCreditNoteAsync(IAccountingProvider provider, AccountingSyncSettings settings, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        var creditNote = await _creditNotes.FindByIdAsync(entry.LocalId, cancellationToken);

        if (creditNote is null)
        {
            return AccountingSyncStep.Fail("The credit note no longer exists.", canRetry: false);
        }

        if (creditNote.Status == CreditNoteStatus.Draft)
        {
            return AccountingSyncStep.Fail("The credit note is not issued, so it is not sent.", canRetry: false);
        }

        if (creditNote.Status == CreditNoteStatus.Void)
        {
            return AccountingSyncStep.Done("The credit note was voided before it was sent, so nothing was sent.");
        }

        string relatedExternalId = null;

        if (!string.IsNullOrEmpty(creditNote.InvoiceId))
        {
            var invoiceEntry = await _entries.FindByKeyAsync(AccountingSyncKeys.Export(provider.Name, AccountingSyncConstants.EntryKinds.Invoice, creditNote.InvoiceId), cancellationToken);

            // The credit note follows its invoice. One whose invoice was never sent, or was given up, goes out on its own.
            if (invoiceEntry is { Status: LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed })
            {
                return AccountingSyncStep.Wait($"The credit note waits for its invoice {creditNote.InvoiceNumber} to be sent.");
            }

            if (invoiceEntry is { Status: LeasedWorkItemStatus.Completed })
            {
                relatedExternalId = invoiceEntry.ExternalId;
            }
        }

        var document = new AccountingDocument
        {
            Kind = AccountingSyncConstants.EntryKinds.CreditNote,
            RelatedExternalId = relatedExternalId,
        };

        if (await FillAsync(document, creditNote, provider, settings, entry, cancellationToken) is { } waiting)
        {
            return waiting;
        }

        document.Memo = string.IsNullOrEmpty(creditNote.Reason) ? document.Memo : creditNote.Reason;

        return await CreateAsync(provider, document, cancellationToken);
    }

    /// <summary>
    /// Sends the release of one period of prepaid usage: a journal that moves the amount from deferred revenue to revenue.
    /// </summary>
    /// <param name="provider">The accounting package.</param>
    /// <param name="settings">The sync settings.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the try came to.</returns>
    public async Task<AccountingSyncStep> ExportReleaseAsync(IAccountingProvider provider, AccountingSyncSettings settings, AccountingSyncEntry entry, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(settings.DeferredRevenueAccountId) || string.IsNullOrEmpty(settings.RevenueAccountId))
        {
            return AccountingSyncStep.Wait("Choose the deferred revenue and revenue accounts in the accounting settings.");
        }

        if (entry.Amount is not > 0m || entry.PeriodEnd is not { } periodEnd)
        {
            return AccountingSyncStep.Done("Nothing was used in the period, so nothing was released.");
        }

        var customer = await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.Customer, entry.PartyId, cancellationToken);

        var result = await provider.CreateJournalAsync(new AccountingJournal
        {
            LocalId = entry.Key,
            IdempotencyKey = entry.ItemId,
            Date = periodEnd,
            Currency = entry.Currency,
            Amount = entry.Amount.Value,
            DebitAccountExternalId = settings.DeferredRevenueAccountId,
            CreditAccountExternalId = settings.RevenueAccountId,
            CustomerExternalId = customer?.ExternalId,
            Memo = entry.Message,
        }, cancellationToken);

        return result is { Succeeded: true }
            ? AccountingSyncStep.Done($"The prepaid revenue of {entry.LocalNumber} was released.", result.ExternalId, result.ExternalName)
            : AccountingSyncStep.Fail(result);
    }

    private async Task<AccountingSyncStep> FillAsync(
        AccountingDocument document,
        InvoicingDocument source,
        IAccountingProvider provider,
        AccountingSyncSettings settings,
        AccountingSyncEntry entry,
        CancellationToken cancellationToken)
    {
        var (customerId, customerStep) = await ResolveCustomerAsync(provider, source, cancellationToken);

        if (customerStep is not null)
        {
            return customerStep;
        }

        document.LocalId = source.ItemId;
        document.Number = source.Number;
        document.IdempotencyKey = entry.ItemId;
        document.CustomerExternalId = customerId;
        document.IssueDate = source.IssueDate ?? DateOnly.FromDateTime(source.IssuedUtc ?? source.CreatedUtc);
        document.Currency = source.Currency;
        document.TaxTotal = source.Totals?.TaxTotal ?? 0m;
        document.Total = source.Totals?.Total ?? 0m;
        document.Memo = source.Reference;

        var invoice = source as Invoice;

        foreach (var line in source.Lines)
        {
            if (line.Kind is DocumentLineKind.Text or DocumentLineKind.Section)
            {
                continue;
            }

            var deferred = invoice is not null && await IsPrepaidAsync(invoice, line, cancellationToken);
            string itemId;

            if (deferred)
            {
                if (string.IsNullOrEmpty(settings.DeferredRevenueItemId))
                {
                    return AccountingSyncStep.Wait("Choose the deferred revenue item in the accounting settings: the invoice bills prepaid work.");
                }

                itemId = settings.DeferredRevenueItemId;
            }
            else
            {
                var (resolved, itemStep) = await ResolveItemAsync(provider, settings, line, cancellationToken);

                if (itemStep is not null)
                {
                    return itemStep;
                }

                itemId = resolved;
            }

            var taxCode = await ResolveTaxCodeAsync(provider, line.TaxCategoryCode, cancellationToken);
            var amount = line.Net - line.DocumentDiscount;

            document.Lines.Add(new AccountingDocumentLine
            {
                LocalId = line.Id,
                Description = string.IsNullOrWhiteSpace(line.Description) ? line.Name : $"{line.Name}: {line.Description}",
                Quantity = line.Quantity,
                UnitPrice = line.Quantity == 0m ? amount : Math.Round(amount / line.Quantity, 6),
                Amount = amount,
                TaxAmount = line.TaxAmount,
                ItemExternalId = itemId,
                TaxCodeExternalId = taxCode,
                Deferred = deferred,
                ServiceStart = line.ServiceStart ?? source.ServiceStart,
                ServiceEnd = line.ServiceEnd ?? source.ServiceEnd,
            });
        }

        foreach (var charge in source.Charges.Where(charge => charge.Kind != DocumentChargeKind.Discount && charge.Net != 0m))
        {
            var itemId = (await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.Item, KindKey(charge.Kind.ToString()), cancellationToken))?.ExternalId
                ?? settings.DefaultItemId;

            if (string.IsNullOrEmpty(itemId))
            {
                return AccountingSyncStep.Wait($"Map the '{charge.Kind}' charges to an item, or choose a default item in the accounting settings.");
            }

            document.Lines.Add(new AccountingDocumentLine
            {
                LocalId = charge.Id,
                Description = charge.Name,
                Quantity = 1m,
                UnitPrice = charge.Net,
                Amount = charge.Net,
                TaxAmount = charge.TaxAmount,
                ItemExternalId = itemId,
                TaxCodeExternalId = await ResolveTaxCodeAsync(provider, charge.TaxCategoryCode, cancellationToken),
            });
        }

        if (source.Totals is { RoundingAmount: not 0m } totals)
        {
            if (string.IsNullOrEmpty(settings.DefaultItemId))
            {
                return AccountingSyncStep.Wait("Choose a default item in the accounting settings for the cash rounding of the document.");
            }

            document.Lines.Add(new AccountingDocumentLine
            {
                LocalId = "rounding",
                Description = "Rounding",
                Quantity = 1m,
                UnitPrice = totals.RoundingAmount,
                Amount = totals.RoundingAmount,
                ItemExternalId = settings.DefaultItemId,
            });
        }

        return null;
    }

    private async Task<(string ExternalId, AccountingSyncStep Step)> ResolveCustomerAsync(IAccountingProvider provider, InvoicingDocument source, CancellationToken cancellationToken)
    {
        var billTo = source.BillTo ?? new DocumentParty();
        var localId = !billTo.Party.IsEmpty ? billTo.Party.ToString() : billTo.Contact?.Email ?? billTo.Contact?.Name;

        if (string.IsNullOrWhiteSpace(localId))
        {
            return (null, AccountingSyncStep.Fail("The document has no customer to send it to.", canRetry: false));
        }

        if (await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.Customer, localId, cancellationToken) is { } mapping)
        {
            return (mapping.ExternalId, null);
        }

        var result = await provider.FindOrCreateCustomerAsync(new AccountingCustomer
        {
            LocalId = localId,
            Name = billTo.Contact?.Name ?? localId,
            Email = billTo.Contact?.Email,
            Currency = source.Currency,
        }, cancellationToken);

        if (result is not { Succeeded: true })
        {
            return (null, AccountingSyncStep.Fail(result));
        }

        await SaveMappingAsync(provider.Name, AccountingSyncConstants.MappingKinds.Customer, localId, billTo.Contact?.Name, result, cancellationToken);

        return (result.ExternalId, null);
    }

    private async Task<(string ExternalId, AccountingSyncStep Step)> ResolveItemAsync(IAccountingProvider provider, AccountingSyncSettings settings, DocumentLine line, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(line.ProductId))
        {
            if (await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.Item, line.ProductId, cancellationToken) is { } product)
            {
                return (product.ExternalId, null);
            }

            var result = await provider.FindOrCreateItemAsync(new AccountingItem
            {
                LocalId = line.ProductId,
                Name = line.Name,
                Sku = line.Sku,
            }, cancellationToken);

            if (result is not { Succeeded: true })
            {
                return (null, AccountingSyncStep.Fail(result));
            }

            await SaveMappingAsync(provider.Name, AccountingSyncConstants.MappingKinds.Item, line.ProductId, line.Name, result, cancellationToken);

            return (result.ExternalId, null);
        }

        // A line with no product goes to the item mapped to its kind (time, expenses...), else to the default item.
        var kind = await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.Item, KindKey(line.Kind.ToString()), cancellationToken);

        if (kind is not null)
        {
            return (kind.ExternalId, null);
        }

        return string.IsNullOrEmpty(settings.DefaultItemId)
            ? (null, AccountingSyncStep.Wait($"Map the '{line.Kind}' lines to an item, or choose a default item in the accounting settings."))
            : (settings.DefaultItemId, null);
    }

    private async Task<string> ResolveTaxCodeAsync(IAccountingProvider provider, string taxCategoryCode, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(taxCategoryCode)
            ? null
            : (await _mappings.FindAsync(provider.Name, AccountingSyncConstants.MappingKinds.TaxCode, taxCategoryCode, cancellationToken))?.ExternalId;

    private async Task<bool> IsPrepaidAsync(Invoice invoice, DocumentLine line, CancellationToken cancellationToken)
    {
        foreach (var source in _prepaidSources)
        {
            if (await source.IsPrepaidAsync(invoice, line, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private async Task SaveMappingAsync(string providerName, string kind, string localId, string localName, AccountingCallResult result, CancellationToken cancellationToken)
    {
        var mapping = await _mappings.NewAsync(cancellationToken: cancellationToken);

        mapping.ProviderName = providerName;
        mapping.Kind = kind;
        mapping.LocalId = localId;
        mapping.LocalName = localName;
        mapping.ExternalId = result.ExternalId;
        mapping.ExternalName = result.ExternalName;

        if ((await _mappings.ValidateAsync(mapping, cancellationToken)).Succeeded)
        {
            await _mappings.CreateAsync(mapping, cancellationToken);
        }
    }

    private static async Task<AccountingSyncStep> CreateAsync(IAccountingProvider provider, AccountingDocument document, CancellationToken cancellationToken)
    {
        var result = await provider.CreateDocumentAsync(document, cancellationToken);

        return result is { Succeeded: true }
            ? AccountingSyncStep.Done($"Sent to {provider.DisplayName}.", result.ExternalId, result.ExternalName)
            : AccountingSyncStep.Fail(result);
    }

    /// <summary>
    /// Returns the mapping id that maps every line or charge of a kind to an item.
    /// </summary>
    /// <param name="kind">The kind of line or charge.</param>
    /// <returns>The mapping's record id.</returns>
    public static string KindKey(string kind)
        => $"kind:{kind}";
}
