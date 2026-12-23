using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Invoices what no plan run billed, issues the invoices of an agreement, and marks its milestones.
/// </summary>
internal sealed class AgreementBillingInvoices
{
    private readonly AgreementBillingWork _work;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public AgreementBillingInvoices(
        AgreementBillingWork work,
        ILogger<AgreementBillingInvoices> logger,
        IStringLocalizer<AgreementBillingInvoices> stringLocalizer)
    {
        _work = work;
        _logger = logger;
        S = stringLocalizer;
    }

    public async Task MarkMilestonesDueAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<string> due = [];

        await _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
            var today = await AgreementBillingWork.TodayAsync(services);
            var lastDay = AgreementPeriods.LastDayOf(agreement);

            if (agreement.Status == AgreementStatus.Active || AgreementBillingReader.HasEnded(agreement))
            {
                due = [.. (agreement.Milestones ?? [])
                    .Where(milestone => milestone.Status == MilestoneStatus.Pending && AgreementBillingReader.IsDue(milestone, lastDay, today) && !(AgreementBillingReader.IsLimited(agreement, record) && milestone.DueDate < record.BillFrom))
                    .Select(milestone => milestone.Id)];
            }
        });

        foreach (var milestoneId in due)
        {
            await MarkAsync(agreementId, milestoneId, MilestoneStatus.Billable, null, cancellationToken);
        }
    }

    public async Task MarkMilestonesBilledAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<(string Id, string InvoiceId)> billed = [];

        await _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);

            billed = [.. (agreement.Milestones ?? [])
                .Where(milestone => milestone.Status != MilestoneStatus.Billed)
                .Select(milestone => (milestone.Id, record.Charges.Find(charge => charge.Key == AgreementBillingReader.KeyOfMilestone(milestone.Id))?.InvoiceId))
                .Where(pair => pair.InvoiceId is not null)];
        });

        foreach (var (id, invoiceId) in billed)
        {
            await MarkAsync(agreementId, id, MilestoneStatus.Billed, invoiceId, cancellationToken);
        }
    }

    private Task MarkAsync(string agreementId, string milestoneId, MilestoneStatus status, string invoiceId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var marked = await services.GetRequiredService<IAgreementMilestoneService>().MarkAsync(agreementId, milestoneId, status, invoiceId, cancellationToken);

            if (!marked.Succeeded && _logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The milestone {MilestoneId} of the agreement {AgreementId} couldn't be marked {Status}; it is tried again on the next run: {Errors}", milestoneId.SanitizeLogValue(), agreementId.SanitizeLogValue(), status, string.Join(" ", marked.Errors).SanitizeLogValue());
            }
        });

    // Bills what no plan run billed, on one invoice.
    public Task InvoiceDueAsync(string agreementId, AgreementBillingResult result, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
            var today = await AgreementBillingWork.TodayAsync(services);
            var now = services.GetRequiredService<IClock>().UtcNow;
            var due = await services.GetRequiredService<AgreementBillingReader>().ReadAsync(agreement, record, today, cancellationToken);
            var problem = due.Problems.Count == 0 ? null : string.Join(" ", due.Problems);

            // While it is suspended nothing is worked out, so what was shown stays.
            var skipped = agreement.Status == AgreementStatus.Paused ? record.Skipped : due.Skipped;
            var changed = record.Problem != problem || due.Nothing.Count > 0 || !SameSkipped(record.Skipped, skipped);

            record.Problem = problem;
            record.Skipped = skipped;

            foreach (var charge in due.Nothing)
            {
                charge.CreatedUtc = now;
                charge.IsWaived = true;
                record.Charges.Add(charge);
            }

            var invoices = services.GetRequiredService<IInvoiceManager>();
            var invoice = await invoices.NewAsync(cancellationToken: cancellationToken);

            if (AgreementInvoiceBuilder.AddLines(invoice, agreement, due.Items))
            {
                await services.GetRequiredService<AgreementProductTax>().ApplyAsync(invoice.Lines, cancellationToken);

                var settings = await AgreementBillingWork.SettingsAsync(services);
                var invoicing = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();

                invoice.BillTo = new DocumentParty { Party = AgreementInvoiceBuilder.PayerOf(agreement) };
                invoice.Currency = record.Currency;
                invoice.PricesIncludeTax = invoicing.PricesIncludeTax;
                invoice.PaymentTermId = settings.PaymentTermId ?? invoicing.DefaultPaymentTermId;
                invoice.AllowPartialPayment = invoicing.AllowPartialPayment;
                invoice.AutoCharge = record.CollectionMode == AgreementCollectionMode.AutoPay;
                invoice.Reference = AgreementInvoiceBuilder.NameOf(agreement);
                invoice.SourceType = AgreementInvoicingConstants.InvoiceSourceType;
                invoice.SourceId = agreement.ItemId;
                invoice.ServiceStart = due.Items.Min(item => item.Charge.ServiceStart);
                invoice.ServiceEnd = due.Items.Max(item => item.Charge.ServiceEnd);

                await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), invoice, invoicing, issueDate: null, cancellationToken);

                var validation = await invoices.ValidateAsync(invoice, cancellationToken);

                if (validation.Succeeded)
                {
                    AgreementInvoiceBuilder.Record(record, invoice, due.Items.Select(item => item.Charge), now);
                    await invoices.CreateAsync(invoice, cancellationToken);
                    result.InvoiceIds.Add(invoice.ItemId);
                }
                else
                {
                    // A top-up waits on the record itself, so it is let go again.
                    foreach (var item in due.Items)
                    {
                        item.Charge.InvoiceId = null;
                        item.Charge.LineId = null;
                    }

                    record.Problem = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
                }

                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

    private static bool SameSkipped(List<AgreementBillingSkipped> before, List<AgreementBillingSkipped> after)
        => before.Select(Of).SequenceEqual(after.Select(Of));

    private static (string Description, AgreementBillingSkipReason Reason, decimal? Hours, int Count, DateOnly LastDueDate) Of(AgreementBillingSkipped item)
        => (item.Description, item.Reason, item.Hours, item.Count, item.LastDueDate);

    // Issues the invoices that are still drafts, such as those just made and those a crash left behind.
    public async Task HandleInvoicesAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<string> open = [];
        var isAutomatic = false;
        string accountId = null;
        var held = new HashSet<string>(StringComparer.Ordinal);
        var toSend = new HashSet<string>(StringComparer.Ordinal);

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

            // One with days to credit is issued without its charge, which is put back once they are credited.
            open = [.. record.Invoices.Where(invoice => !invoice.IsHandled).Select(invoice => invoice.InvoiceId)];
            held = record.Invoices.Where(invoice => invoice.AwaitsCredit).Select(invoice => invoice.InvoiceId).ToHashSet(StringComparer.Ordinal);
            isAutomatic = record.CollectionMode == AgreementCollectionMode.AutoPay;
            accountId = record.AccountId;

            // Why one is issued without its charge is written down before it is, so the charge is made once that is over: the
            // agreement is collected automatically after all, or its days are credited.
            var changed = false;

            foreach (var entry in record.Invoices.Where(invoice => !invoice.IsHandled))
            {
                // One that was drafted for the account before is collected from it by hand.
                var invoice = await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(entry.InvoiceId, cancellationToken);
                var isByHand = !isAutomatic || invoice?.BillTo?.Party.Id is { } payer && payer != accountId;
                var state = isByHand ? AgreementInvoiceChargeState.Stopped
                    : entry.AwaitsCredit ? AgreementInvoiceChargeState.Held
                    : AgreementInvoiceChargeState.None;

                // Collected by hand, the customer gets it to pay it. One for the account before that is issued already isn't
                // sent now: whoever issued it decided about that.
                if (isByHand && (!isAutomatic || invoice?.Status == InvoiceStatus.Draft))
                {
                    toSend.Add(entry.InvoiceId);

                    // Once issued, one for the account before no longer tells who issued it. So that it is sent is written
                    // down first, for a stop in between. What is not issued after all is not sent (SendDueAsync).
                    if (isAutomatic && entry.SendOnUtc is null && (await AgreementBillingWork.SettingsAsync(services)).SendInvoices)
                    {
                        AgreementBillingPayments.AskToSend(entry, services);
                        changed = true;
                    }
                }

                changed |= entry.ChargeState != state;
                entry.ChargeState = state;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

        foreach (var invoiceId in open)
        {
            string problem = null;

            await _work.RunAsync(async services => problem = await IssueAsync(services, invoiceId, isAutomatic && !held.Contains(invoiceId) ? accountId : null, cancellationToken));
            await _work.RunAsync(async services =>
            {
                var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

                if (record.Invoices.Find(invoice => invoice.InvoiceId == invoiceId) is not { } entry)
                {
                    return;
                }

                entry.IsHandled = problem is null;

                if (entry.IsHandled && toSend.Contains(invoiceId)
                    && await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(invoiceId, cancellationToken) is { Status: InvoiceStatus.Open, SentUtc: null }
                    && (await AgreementBillingWork.SettingsAsync(services)).SendInvoices)
                {
                    AgreementBillingPayments.AskToSend(entry, services);
                }

                record.Problem = problem is null ? record.Problem : string.Join(" ", new[] { record.Problem, problem }.Where(text => !string.IsNullOrEmpty(text)));
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            });
        }
    }

    private async Task<string> IssueAsync(IServiceProvider services, string invoiceId, string chargedAccountId, CancellationToken cancellationToken)
    {
        var invoices = services.GetRequiredService<IInvoiceManager>();
        var invoice = await invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is null or { Status: not InvoiceStatus.Draft and not InvoiceStatus.Open })
        {
            return null;
        }

        if (invoice.Status == InvoiceStatus.Draft)
        {
            var today = await AgreementBillingWork.TodayAsync(services);

            // A draft left behind is issued today, and collected as the agreement says now. That goes for the account it now
            // has, not for the one before.
            var isCharged = chargedAccountId is not null && invoice.BillTo?.Party.Id == chargedAccountId;

            if (invoice.IssueDate < today || invoice.AutoCharge != isCharged)
            {
                invoice.IssueDate = invoice.IssueDate < today ? null : invoice.IssueDate;
                invoice.AutoCharge = isCharged;
                await invoices.UpdateAsync(invoice, null, cancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
            }

            var commands = services.GetRequiredService<IInvoiceCommandService>();
            var issued = await commands.IssueAsync(invoiceId, cancellationToken);

            if (issued.NeedsApproval)
            {
                // A refused issue undoes its unit of work, so the submission has its own.
                InvoiceCommandResult submitted = null;
                await _work.RunAsync(async scope => submitted = await scope.GetRequiredService<IInvoiceCommandService>().SubmitForApprovalAsync(invoiceId, S["Agreement billing"], cancellationToken));

                return submitted.Succeeded ? null : S["The invoice needs approval but couldn't be submitted: {0}", string.Join(" ", submitted.Errors)];
            }

            if (!issued.Succeeded)
            {
                return S["An invoice was made but not issued: {0}", string.Join(" ", issued.Errors)];
            }
        }

        return null;
    }
}
