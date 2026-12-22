using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Follows how the invoices of an agreement are paid: whether its account can be charged, what is charged or no longer is, and what is overdue.
/// </summary>
internal sealed class AgreementBillingPayments
{
    private readonly AgreementBillingWork _work;
    private readonly ILogger _logger;

    public AgreementBillingPayments(
        AgreementBillingWork work,
        ILogger<AgreementBillingPayments> logger)
    {
        _work = work;
        _logger = logger;
    }

    // Keeps whether the account can be charged. When it can again, what it left unpaid meanwhile is charged, as agreed.
    public async Task CheckPaymentSetupAsync(string agreementId, CancellationToken cancellationToken)
    {
        var (isNeeded, isMissing, isChanged) = (false, false, false);
        List<string> open = [];

        await _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
            isNeeded = record.CollectionMode == AgreementCollectionMode.AutoPay
                && (agreement.Status is AgreementStatus.Active or AgreementStatus.Paused || record.Invoices.Exists(invoice => !invoice.IsClosed));
            isMissing = isNeeded && !await services.GetRequiredService<AgreementPaymentSetup>().CanChargeAsync(agreement, cancellationToken);

            isChanged = isMissing != record.PaymentSetupMissingSinceUtc.HasValue;
            open = [.. record.Invoices.Where(invoice => !invoice.IsClosed).Select(invoice => invoice.InvoiceId)];
        });

        if (!isChanged)
        {
            return;
        }

        if (isNeeded && !isMissing)
        {
            await ChargeOpenAsync(open, cancellationToken);
        }

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

            if (isMissing)
            {
                record.PaymentSetupMissingSinceUtc = services.GetRequiredService<IClock>().UtcNow;
                AddNotice(record, AgreementBillingNoticeKind.PaymentSetupMissing, AgreementBillingNoticeKind.PaymentSetupCompleted, null);
            }
            else
            {
                record.PaymentSetupMissingSinceUtc = null;
                AddNotice(record, AgreementBillingNoticeKind.PaymentSetupCompleted, AgreementBillingNoticeKind.PaymentSetupMissing, null);
            }

            await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
        });
    }

    private async Task ChargeOpenAsync(IReadOnlyList<string> invoiceIds, CancellationToken cancellationToken)
    {
        foreach (var invoiceId in invoiceIds)
        {
            // The charge has its own lock and unit of work, and asks only for what is still owed, so charging again after
            // a crash takes nothing twice.
            await _work.RunAsync(async scope =>
            {
                var invoice = await scope.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken);

                if (scope.GetService<ISavedPaymentMethodChargeService>() is not { } charges
                    || invoice is not { Status: InvoiceStatus.Open, AutoCharge: true, AmountDue: > 0, TransactionId: { Length: > 0 } transactionId }
                    || invoice.Schedule is { Count: > 0 })
                {
                    return;
                }

                var isDue = invoice.DueDate is not { } dueDate || dueDate <= await AgreementBillingWork.TodayAsync(scope);
                var chargeOn = isDue ? scope.GetRequiredService<IClock>().UtcNow : await scope.GetRequiredService<ILocalClock>().ToUtcLenientAsync(invoice.DueDate.Value.ToDateTime(TimeOnly.MinValue));
                var scheduled = await charges.ScheduleAsync(transactionId, savedPaymentMethodId: null, chargeOn, cancellationToken);

                if (!scheduled.Succeeded)
                {
                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("The invoice {InvoiceId} couldn't be charged to the payment method that was added: {Errors}", invoice.ItemId, string.Join(" ", scheduled.Errors));
                    }
                }
                else if (isDue)
                {
                    await charges.ChargeAsync(transactionId, cancellationToken);
                }
            });
        }
    }

    // From the moment an agreement is collected by hand, or gone, nothing of it is charged: not even what was scheduled
    // before. Returns whether the agreement exists.
    public async Task<bool> StopAutomaticChargesAsync(string agreementId, CancellationToken cancellationToken)
    {
        var exists = false;
        List<string> invoices = [];
        List<string> plans = [];

        await _work.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            exists = agreement is not null;

            if (record is null)
            {
                return;
            }

            if (agreement is null)
            {
                plans = [.. record.Plans.Values];
            }

            if (record.CollectionMode == AgreementCollectionMode.AutoPay
                && (agreement is null || AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.Manual))
            {
                invoices = [.. record.Invoices.Where(invoice => !invoice.IsClosed).Select(invoice => invoice.InvoiceId)];
            }
        });

        foreach (var invoiceId in invoices)
        {
            await _work.RunAsync(async services =>
            {
                if (services.GetService<ISavedPaymentMethodChargeService>() is { } charges
                    && await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken) is { Status: InvoiceStatus.Open, AutoCharge: true, TransactionId: { Length: > 0 } transactionId })
                {
                    await charges.CancelAsync(transactionId, cancellationToken);
                }
            });
        }

        if (exists)
        {
            return true;
        }

        foreach (var planId in plans)
        {
            await _work.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().CancelAsync(planId, cancellationToken));
        }

        // Its invoices stay, to be followed where they are; its billing is over.
        await _work.RunAsync(async services =>
        {
            if (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is { IsSettled: false } record)
            {
                record.IsSettled = true;
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

        return false;
    }

    // Follows the invoices until nothing more happens to them, and keeps whether one is overdue.
    public Task FollowInvoicesAsync(string agreementId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var today = await AgreementBillingWork.TodayAsync(services);
            var changed = false;

            foreach (var entry in record.Invoices.Where(entry => !entry.IsClosed).ToList())
            {
                var invoice = await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken);
                var isClosed = invoice is null
                    || invoice.Status is InvoiceStatus.Void or InvoiceStatus.Uncollectible
                    || invoice.Status == InvoiceStatus.Open && invoice.AmountDue <= 0;
                var isOverdue = !isClosed && invoice.Status == InvoiceStatus.Open && invoice.DueDate < today;

                if (invoice?.ReplacedById is { Length: > 0 } replacement && !record.Invoices.Exists(other => other.InvoiceId == replacement))
                {
                    // The people who revised it issue it.
                    record.Invoices.Add(new AgreementBillingInvoice { InvoiceId = replacement, IsHandled = true, CreatedUtc = services.GetRequiredService<IClock>().UtcNow });
                    changed = true;
                }

                if (entry.IsClosed != isClosed || entry.IsOverdue != isOverdue || entry.Number != (invoice?.Number ?? entry.Number))
                {
                    entry.IsClosed = isClosed;
                    entry.IsOverdue = isOverdue;
                    entry.Number = invoice?.Number ?? entry.Number;
                    changed = true;
                }
            }

            var overdue = record.Invoices.Find(entry => entry.IsOverdue);

            if (overdue is not null && record.OverdueSinceUtc is null)
            {
                record.OverdueSinceUtc = services.GetRequiredService<IClock>().UtcNow;
                AddNotice(record, AgreementBillingNoticeKind.Overdue, AgreementBillingNoticeKind.PaymentsCurrent, overdue.InvoiceId);
                changed = true;
            }
            else if (overdue is null && record.OverdueSinceUtc is not null)
            {
                record.OverdueSinceUtc = null;
                AddNotice(record, AgreementBillingNoticeKind.PaymentsCurrent, AgreementBillingNoticeKind.Overdue, null);
                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

    // A notice nobody was told yet is taken back by its opposite.
    private static void AddNotice(AgreementBillingRecord record, AgreementBillingNoticeKind kind, AgreementBillingNoticeKind opposite, string invoiceId)
    {
        if (record.Notices.RemoveAll(notice => notice.Kind == opposite) == 0)
        {
            record.Notices.Add(new AgreementBillingNotice { Id = IdGenerator.GenerateId(), Kind = kind, InvoiceId = invoiceId });
        }
    }
}
