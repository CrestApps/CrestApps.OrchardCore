using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Lets go of what an agreement has written down once the invoice or credit note it is on is gone, so it is billed or
/// credited again.
/// </summary>
internal sealed class AgreementBillingReleases
{
    private readonly AgreementBillingWork _work;

    internal readonly IStringLocalizer S;

    public AgreementBillingReleases(AgreementBillingWork work, IStringLocalizer<AgreementBillingReleases> stringLocalizer)
    {
        _work = work;
        S = stringLocalizer;
    }

    // Lets go of what was on invoices deleted before they were issued, on credit notes deleted or voided and on drafts whose
    // invoice is void, and notes the credit notes that were issued.
    public async Task FollowAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<KeyValuePair<string, string>> released = [];

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var creditNotes = services.GetRequiredService<ICreditNoteStore>();
            var changed = false;

            // Only an invoice that was never issued can be deleted.
            foreach (var entry in record.Invoices.Where(entry => !entry.IsClosed && string.IsNullOrEmpty(entry.Number)).ToList())
            {
                if (await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken) is null)
                {
                    Release(record, new HashSet<string>(StringComparer.Ordinal) { entry.InvoiceId });
                    record.Invoices.Remove(entry);
                    changed = true;
                }
            }

            foreach (var credits in record.Charges.Where(charge => charge.CreditNoteId is not null).GroupBy(charge => charge.CreditNoteId, StringComparer.Ordinal).ToList())
            {
                var creditNote = await creditNotes.FindByIdAsync(credits.Key, cancellationToken);

                if (creditNote is null or { Status: CreditNoteStatus.Void })
                {
                    record.Charges.RemoveAll(charge => charge.CreditNoteId == credits.Key);
                    changed = true;
                }
                else if (creditNote.Status == CreditNoteStatus.Draft && await invoices.FindByIdAsync(creditNote.InvoiceId, cancellationToken) is null or { Status: InvoiceStatus.Void })
                {
                    // It can never be issued: the days are credited on the invoice that took its place, if one did.
                    record.Charges.RemoveAll(charge => charge.CreditNoteId == credits.Key);
                    await creditNotes.DeleteAsync(creditNote, cancellationToken);
                    changed = true;
                }
                else if (creditNote.Status == CreditNoteStatus.Issued && credits.Any(charge => charge.IsDrafted))
                {
                    Settle(record, creditNote, [.. credits]);
                    changed = true;
                }
            }

            if (changed)
            {
                record.IsSettled = false;
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }

            released = [.. record.MilestonesToRelease];
        });

        if (released.Count == 0)
        {
            return;
        }

        var waiting = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (milestoneId, invoiceId) in released)
        {
            await _work.RunAsync(async services =>
            {
                // One that failed only because someone changed the agreement at the same time is tried again on the next run.
                if (await services.GetRequiredService<IAgreementMilestoneService>().ReleaseAsync(agreementId, milestoneId, invoiceId, cancellationToken) is { CanRetry: true })
                {
                    waiting.Add(milestoneId);
                }
            });
        }

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

            foreach (var (milestoneId, _) in released.Where(pair => !waiting.Contains(pair.Key)))
            {
                record.MilestonesToRelease.Remove(milestoneId);
            }

            await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
        });
    }

    // Lets go of what a void invoice billed, because someone asked to bill it again.
    public Task ReleaseVoidAsync(string agreementId, string invoiceId, AgreementBillingResult result, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

            if (record?.Invoices.Find(invoice => invoice.InvoiceId == invoiceId) is not { } entry)
            {
                result.Fail(S["The invoice isn't one of this agreement."]);

                return;
            }

            if (entry.IsReleased)
            {
                result.Fail(S["This invoice was billed again already."]);

                return;
            }

            if (await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken) is not { Status: InvoiceStatus.Void, ReplacedById: null or "" })
            {
                result.Fail(S["Only a void invoice that no revision replaced can be billed again."]);

                return;
            }

            // What it billed names the invoice it was a revision of, when it was one.
            var ids = new HashSet<string>(StringComparer.Ordinal) { invoiceId };

            foreach (var billed in record.Charges.Select(charge => charge.InvoiceId).Where(id => id is not null).Distinct(StringComparer.Ordinal).ToList())
            {
                if ((await AgreementBillingWork.StandingInvoiceAsync(services, billed, cancellationToken))?.ItemId == invoiceId)
                {
                    ids.Add(billed);
                }
            }

            Release(record, ids);
            entry.IsReleased = true;
            entry.IsVoid = true;
            entry.IsClosed = true;
            record.IsSettled = false;
            await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
        });

    private static void Release(AgreementBillingRecord record, HashSet<string> invoiceIds)
    {
        foreach (var charges in record.Charges.Where(charge => charge.InvoiceId is not null && invoiceIds.Contains(charge.InvoiceId)).GroupBy(charge => charge.Key, StringComparer.Ordinal).ToList())
        {
            var first = charges.First();

            if (first.Kind == AgreementBillingChargeKind.TopUp)
            {
                // It waits on the record itself: the hours were added.
                first.InvoiceId = null;
                first.LineId = null;

                continue;
            }

            record.Charges.RemoveAll(charge => charges.Contains(charge));

            if (first.Kind == AgreementBillingChargeKind.Milestone)
            {
                record.MilestonesToRelease[AgreementBillingReader.MilestoneOf(first.Key)] = first.InvoiceId;
            }

            if (first.Kind == AgreementBillingChargeKind.RecurringLine && !record.Charges.Exists(charge => charge.Key == first.Key && charge.InvoiceId is not null))
            {
                // What was let go was part of what is no longer billed; the quantity stays that of the period.
                record.Charges.RemoveAll(charge => charge.Key == first.Key);
                record.Charges.Add(new AgreementBillingCharge
                {
                    Key = first.Key,
                    Kind = first.Kind,
                    Description = first.Description,
                    Quantity = first.Quantity,
                    DueDate = first.DueDate,
                    IsWaived = true,
                    CreatedUtc = first.CreatedUtc,
                });
            }
        }
    }

    // The credit note was issued. When someone lowered it first, the rest was let go.
    private static void Settle(AgreementBillingRecord record, CreditNote creditNote, List<AgreementBillingCharge> credits)
    {
        var given = creditNote.Lines.Sum(line => creditNote.PricesIncludeTax ? line.Total : line.Net);
        var left = -credits.Sum(charge => charge.Amount) - given;

        foreach (var credit in credits)
        {
            credit.IsDrafted = false;

            if (Math.Min(left, -credit.Amount) is not (> 0 and var letGo))
            {
                continue;
            }

            credit.Amount += letGo;
            left -= letGo;
            record.Charges.Add(new AgreementBillingCharge
            {
                Key = credit.Key,
                Kind = credit.Kind,
                Description = credit.Description,
                Amount = -letGo,
                DueDate = credit.DueDate,
                IsWaived = true,
                CreatedUtc = credit.CreatedUtc,
            });
        }

        record.Charges.RemoveAll(charge => charge.CreditNoteId == creditNote.ItemId && charge.Amount == 0);
    }
}
