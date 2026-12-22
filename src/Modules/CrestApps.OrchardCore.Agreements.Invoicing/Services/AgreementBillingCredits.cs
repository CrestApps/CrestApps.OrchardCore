using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Credits the days of an agreement that were billed and no longer run.
/// </summary>
internal sealed class AgreementBillingCredits
{
    private readonly AgreementBillingWork _work;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public AgreementBillingCredits(
        AgreementBillingWork work,
        ILogger<AgreementBillingCredits> logger,
        IStringLocalizer<AgreementBillingCredits> stringLocalizer)
    {
        _work = work;
        _logger = logger;
        S = stringLocalizer;
    }

    // Credits the days that were billed and no longer run, on a draft credit note of the invoice that billed them, or
    // writes down that they aren't, so they are looked at once.
    public async Task CreditAsync(string agreementId, CancellationToken cancellationToken)
    {
        // The invoices whose days can't be credited yet: one that isn't issued, or that has another draft credit note. They
        // hold up neither the other invoices nor the days let go.
        var waiting = new HashSet<string>(StringComparer.Ordinal);

        // One invoice at a time: a credit note is written with the record.
        for (var round = 0; round < 1000; round++)
        {
            var again = false;

            await _work.RunAsync(async services =>
            {
                var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
                var settings = await AgreementBillingWork.SettingsAsync(services);
                var now = services.GetRequiredService<IClock>().UtcNow;
                var due = await services.GetRequiredService<AgreementBillingReader>().ReadAsync(agreement, record, await AgreementBillingWork.TodayAsync(services), cancellationToken);
                var parts = new Dictionary<string, List<(AgreementBillingCredit Credit, string ChargeLineId, string LineId)>>(StringComparer.Ordinal);
                var changed = false;

                foreach (var credit in due.Credits)
                {
                    var left = credit.Amount;

                    if (settings.CreditUnusedDays)
                    {
                        // The latest charge first: it is what the change took back.
                        foreach (var charge in record.Charges.Where(charge => charge.Key == credit.Key && charge.Amount > 0 && charge.InvoiceId is not null).Reverse())
                        {
                            var credited = -record.Charges.Where(other => other.Amount < 0 && other.LineId == charge.LineId).Sum(other => other.Amount);
                            var part = Math.Min(left, charge.Amount - credited);

                            if (part <= 0 || await CreditableAsync(services, charge.InvoiceId, cancellationToken) is not { } invoice)
                            {
                                continue;
                            }

                            if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval)
                            {
                                // Credited once it is issued.
                                waiting.Add(invoice.ItemId);
                            }

                            if (waiting.Contains(invoice.ItemId))
                            {
                                left -= part;

                                continue;
                            }

                            var line = invoice.Lines.FirstOrDefault(line => line.Id == charge.LineId)
                                ?? invoice.Lines.FirstOrDefault(line => line.SourceId == agreementId + "|" + charge.Key);

                            if (line is null)
                            {
                                continue;
                            }

                            var notes = await services.GetRequiredService<ICreditNoteStore>().ListByInvoiceAsync(invoice.ItemId, cancellationToken);

                            // What people credited of the line on their own counts first.
                            foreach (var note in notes.Where(note => note.Status == CreditNoteStatus.Issued))
                            {
                                var given = note.Lines.Where(item => item.CreditedLineId == line.Id).Sum(item => note.PricesIncludeTax ? item.Total : item.Net)
                                    + record.Charges.Where(other => other.CreditNoteId == note.ItemId && other.LineId == charge.LineId).Sum(other => other.Amount);

                                if (Math.Min(part, given) is > 0 and var known)
                                {
                                    record.Charges.Add(Credited(credit with { Amount = known }, invoice.ItemId, charge.LineId, note.ItemId, now, isDrafted: false));
                                    changed = true;
                                    left -= known;
                                    part -= known;
                                }
                            }

                            // Nothing is left of the line, or of the invoice: what remains is let go.
                            var creditable = CreditNoteRules.GetCreditable(invoice, notes);

                            if (part <= 0 || creditable.Total <= 0 || !(creditable.Lines.GetValueOrDefault(line.Id) > 0))
                            {
                                continue;
                            }

                            if (!parts.TryGetValue(invoice.ItemId, out var list))
                            {
                                parts[invoice.ItemId] = list = [];
                            }

                            list.Add((credit with { Amount = part }, charge.LineId, line.Id));
                            left -= part;
                        }
                    }

                    if (left > 0)
                    {
                        record.Charges.Add(Credited(credit with { Amount = left }, null, null, null, now, isDrafted: false));
                        changed = true;
                    }
                }

                if (changed)
                {
                    await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                    again = parts.Count > 0;

                    return;
                }

                foreach (var (invoiceId, list) in parts)
                {
                    var creditNoteId = IdGenerator.GenerateId();

                    // Written before the draft is: the credit note's command saves both, or neither.
                    foreach (var (credit, chargeLineId, _) in list)
                    {
                        record.Charges.Add(Credited(credit, invoiceId, chargeLineId, creditNoteId, now, isDrafted: true));
                    }

                    record.IsSettled = false;
                    await services.GetRequiredService<AgreementBillingStore>().UpdateAsync(record, cancellationToken);

                    var drafted = await services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(
                        invoiceId,
                        list.GroupBy(item => item.LineId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Sum(item => item.Credit.Amount), StringComparer.Ordinal),
                        S["Days that no longer run"],
                        creditNoteId,
                        cancellationToken);

                    if (drafted.Succeeded && !drafted.AlreadyDone)
                    {
                        again = parts.Count > 1;

                        return;
                    }

                    // Another credit note of the invoice is still a draft, or it can't be credited now: it is tried again
                    // on the next run, and the other invoices are credited meanwhile.
                    waiting.Add(invoiceId);
                    again = parts.Count > 1;
                    await services.GetRequiredService<ISession>().CancelAsync();

                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("Days of the agreement {AgreementId} couldn't be credited on the invoice {InvoiceId} and wait for the next run: {Errors}", agreementId.SanitizeLogValue(), invoiceId.SanitizeLogValue(), drafted.AlreadyDone ? "it has a draft credit note" : string.Join(" ", drafted.Errors).SanitizeLogValue());
                    }

                    return;
                }
            });

            if (!again)
            {
                break;
            }
        }

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var changed = record.Invoices.Where(invoice => invoice.AwaitsCredit != waiting.Contains(invoice.InvoiceId)).ToList();

            foreach (var invoice in changed)
            {
                invoice.AwaitsCredit = !invoice.AwaitsCredit;
            }

            if (changed.Count > 0)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });
    }

    private static AgreementBillingCharge Credited(AgreementBillingCredit credit, string invoiceId, string lineId, string creditNoteId, DateTime now, bool isDrafted)
        => new()
        {
            Key = credit.Key,
            Kind = AgreementBillingChargeKind.RecurringLine,
            Description = credit.Description,
            Amount = -credit.Amount,
            DueDate = credit.DueDate,
            InvoiceId = invoiceId,
            LineId = lineId,
            CreditNoteId = creditNoteId,
            IsDrafted = isDrafted,
            IsWaived = invoiceId is null,
            CreatedUtc = now,
        };

    // The invoice that stands for a charge. One that is void, written off or gone asks for nothing that could be given
    // back.
    private static async Task<Invoice> CreditableAsync(IServiceProvider services, string invoiceId, CancellationToken cancellationToken)
        => await AgreementBillingWork.StandingInvoiceAsync(services, invoiceId, cancellationToken) is { Status: not InvoiceStatus.Void and not InvoiceStatus.Uncollectible } invoice ? invoice : null;
}
