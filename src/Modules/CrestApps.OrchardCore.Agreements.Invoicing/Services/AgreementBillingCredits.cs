using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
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
        // One invoice at a time: a credit note is written with the record.
        for (var round = 0; round < 50; round++)
        {
            var again = false;

            await _work.RunAsync(async services =>
            {
                var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
                var settings = await AgreementBillingWork.SettingsAsync(services);
                var now = services.GetRequiredService<IClock>().UtcNow;
                var due = await services.GetRequiredService<AgreementBillingReader>().ReadAsync(agreement, record, await AgreementBillingWork.TodayAsync(services), cancellationToken);
                var invoices = services.GetRequiredService<IInvoiceManager>();
                var wait = new HashSet<string>(StringComparer.Ordinal);
                var parts = new Dictionary<string, List<(AgreementBillingCredit Credit, string ChargeLineId, string LineId)>>(StringComparer.Ordinal);
                var waived = false;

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

                            if (part <= 0 || await CreditableAsync(invoices, charge.InvoiceId, cancellationToken) is not { } invoice)
                            {
                                continue;
                            }

                            if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval)
                            {
                                // Credited once it is issued.
                                wait.Add(credit.Key);
                                left -= part;

                                continue;
                            }

                            var line = invoice.Lines.FirstOrDefault(line => line.Id == charge.LineId)
                                ?? invoice.Lines.FirstOrDefault(line => line.SourceId == agreementId + "|" + charge.Key);

                            if (line is null)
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

                    if (left > 0 && !wait.Contains(credit.Key))
                    {
                        record.Charges.Add(Credited(credit with { Amount = left }, null, null, now));
                        waived = true;
                    }
                }

                if (waived)
                {
                    await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                    again = parts.Count > 0;

                    return;
                }

                foreach (var (invoiceId, list) in parts)
                {
                    // Written before the draft is: the credit note's command saves both, or neither.
                    foreach (var (credit, chargeLineId, _) in list)
                    {
                        record.Charges.Add(Credited(credit, invoiceId, chargeLineId, now));
                    }

                    record.IsSettled = false;
                    await services.GetRequiredService<AgreementBillingStore>().UpdateAsync(record, cancellationToken);

                    var drafted = await services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(
                        invoiceId,
                        list.GroupBy(item => item.LineId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Sum(item => item.Credit.Amount), StringComparer.Ordinal),
                        S["Days that no longer run"],
                        cancellationToken);

                    if (drafted.Succeeded && !drafted.AlreadyDone)
                    {
                        again = parts.Count > 1;

                        return;
                    }

                    // Another credit note of the invoice is still a draft, or it can't be credited now: it is tried again
                    // on the next run.
                    await services.GetRequiredService<ISession>().CancelAsync();

                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("Days of the agreement {AgreementId} couldn't be credited on the invoice {InvoiceId} and wait for the next run: {Errors}", agreementId, invoiceId, drafted.AlreadyDone ? "it has a draft credit note" : string.Join(" ", drafted.Errors));
                    }

                    return;
                }
            });

            if (!again)
            {
                return;
            }
        }
    }

    private static AgreementBillingCharge Credited(AgreementBillingCredit credit, string invoiceId, string lineId, DateTime now)
        => new()
        {
            Key = credit.Key,
            Kind = AgreementBillingChargeKind.RecurringLine,
            Description = credit.Description,
            Amount = -credit.Amount,
            DueDate = credit.DueDate,
            InvoiceId = invoiceId,
            LineId = lineId,
            IsWaived = invoiceId is null,
            CreatedUtc = now,
        };

    // The invoice that stands for a charge: the one that replaced it when it was revised. One that is void, written off
    // or gone asks for nothing that could be given back.
    private static async Task<Invoice> CreditableAsync(IInvoiceManager invoices, string invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await invoices.FindByIdAsync(invoiceId, cancellationToken);

        for (var i = 0; i < 20 && !string.IsNullOrEmpty(invoice?.ReplacedById); i++)
        {
            invoice = await invoices.FindByIdAsync(invoice.ReplacedById, cancellationToken);
        }

        return invoice is { Status: InvoiceStatus.Void or InvoiceStatus.Uncollectible } ? null : invoice;
    }
}
