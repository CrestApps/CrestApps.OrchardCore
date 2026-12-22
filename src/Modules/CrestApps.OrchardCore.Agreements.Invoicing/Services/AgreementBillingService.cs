using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Brings the billing of agreements up to date. Each step is a unit of work of its own that starts from what is stored,
/// so whatever stops in between is picked up by the next call; what makes a charge happen once is the agreement's record
/// (<see cref="AgreementBillingRecord"/>), written with each invoice.
/// </summary>
internal sealed class AgreementBillingService : IAgreementBillingService
{
    private const string LockPrefix = "Agreements.Billing.";

    // An agreement this old when it is first seen was here before billing was, and isn't billed for the past.
    private const int DaysBilledBack = 31;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _settledAfter = TimeSpan.FromHours(1);
    private static readonly AsyncLocal<Flow> _flow = new();

    private readonly IServiceProvider _services;
    private readonly IDistributedLock _locks;
    private readonly AgreementBillingWork _work;
    private readonly AgreementBillingReleases _releases;
    private readonly AgreementBillingPlans _plans;
    private readonly AgreementBillingInvoices _invoices;
    private readonly AgreementBillingCredits _credits;
    private readonly AgreementBillingPayments _payments;
    private readonly ILogger _logger;
    private readonly IStringLocalizer S;

    public AgreementBillingService(
        IServiceProvider services,
        IDistributedLock locks,
        AgreementBillingWork work,
        AgreementBillingReleases releases,
        AgreementBillingPlans plans,
        AgreementBillingInvoices invoices,
        AgreementBillingCredits credits,
        AgreementBillingPayments payments,
        ILogger<AgreementBillingService> logger,
        IStringLocalizer<AgreementBillingService> stringLocalizer)
    {
        _services = services;
        _locks = locks;
        _work = work;
        _releases = releases;
        _plans = plans;
        _invoices = invoices;
        _credits = credits;
        _payments = payments;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<AgreementBillingResult> StartAsync(string agreementId, AgreementBillingStart start = null, CancellationToken cancellationToken = default)
        => BringUpToDateAsync(agreementId, start ?? new AgreementBillingStart(), null, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementBillingResult> SyncAsync(string agreementId, CancellationToken cancellationToken = default)
        => BringUpToDateAsync(agreementId, null, null, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementBillingResult> BillAgainAsync(string agreementId, string invoiceId, CancellationToken cancellationToken = default)
        => BringUpToDateAsync(agreementId, null, invoiceId, cancellationToken);

    /// <inheritdoc/>
    public async Task<int> SyncDueAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> open = [];
        await _work.RunAsync(async services =>
        {
            var records = services.GetRequiredService<AgreementBillingStore>();

            open = [.. (await records.ListOpenAsync(cancellationToken)).Concat(await records.ListWithoutBillingAsync(cancellationToken)).Distinct(StringComparer.Ordinal)];
        });

        foreach (var agreementId in open)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await SyncAsync(agreementId, cancellationToken);

                if (!result.Succeeded && _logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("The billing of the agreement {AgreementId} isn't up to date: {Errors}", agreementId, string.Join(" ", result.Errors));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One agreement that fails doesn't keep the others from being billed.
                _logger.LogError(exception, "The billing of the agreement {AgreementId} failed and is tried again on the next run.", agreementId);
            }
        }

        return open.Count;
    }

    /// <inheritdoc/>
    public async Task<AgreementBillingRecord> FindAsync(string agreementId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(agreementId) ? null : await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

    /// <summary>
    /// Tells whether this flow of work is billing an agreement, so what it does to its invoices is seen to already.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsBilling(string agreementId)
    {
        for (var flow = _flow.Value; flow is not null; flow = flow.Outer)
        {
            if (flow.AgreementId == agreementId)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<AgreementBillingResult> BringUpToDateAsync(string agreementId, AgreementBillingStart start, string voidInvoiceId, CancellationToken cancellationToken)
    {
        var result = new AgreementBillingResult();

        if (string.IsNullOrEmpty(agreementId))
        {
            return result.Fail(S["The agreement doesn't exist."]);
        }

        // What this call changes is told to the same observers that call it: they only ask it to look again.
        for (var outer = _flow.Value; outer is not null; outer = outer.Outer)
        {
            if (outer.AgreementId == agreementId)
            {
                outer.LookAgain = true;

                return result;
            }
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockPrefix + agreementId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["The agreement is being billed by someone else. Try again in a moment."]);
        }

        await using var _ = locker;

        var before = _flow.Value;
        var flow = new Flow(agreementId, before);
        _flow.Value = flow;

        try
        {
            if (voidInvoiceId is not null)
            {
                await _releases.ReleaseVoidAsync(agreementId, voidInvoiceId, result, cancellationToken);
            }

            for (var pass = 0; pass < 2 && result.Succeeded; pass++)
            {
                flow.LookAgain = false;
                await PassAsync(agreementId, start, result, cancellationToken);

                if (!flow.LookAgain)
                {
                    break;
                }
            }
        }
        catch (ConcurrencyException)
        {
            result.Fail(S["The agreement or its billing was changed at the same time. What was left is billed on the next run."]);
        }
        finally
        {
            _flow.Value = before;
        }

        await _work.RunAsync(async services => result.Billing = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken));

        return result;
    }

    private async Task PassAsync(string agreementId, AgreementBillingStart start, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        if (!await EnsureAsync(agreementId, start, result, cancellationToken))
        {
            return;
        }

        await _payments.StopAutomaticChargesAsync(agreementId, result, cancellationToken);
        await _releases.FollowAsync(agreementId, cancellationToken);

        var plans = await _plans.PreparePlansAsync(agreementId, cancellationToken);

        await _plans.RunPlansAsync(plans, result, cancellationToken);
        await _invoices.MarkMilestonesDueAsync(agreementId, cancellationToken);
        await _invoices.InvoiceDueAsync(agreementId, result, cancellationToken);
        await _credits.CreditAsync(agreementId, cancellationToken);
        await _invoices.HandleInvoicesAsync(agreementId, cancellationToken);
        await _invoices.MarkMilestonesBilledAsync(agreementId, cancellationToken);
        await _payments.FollowInvoicesAsync(agreementId, cancellationToken);
        await _payments.FollowChargesAsync(agreementId, result, cancellationToken);
        await _payments.FollowInvoicesAsync(agreementId, cancellationToken);
        await TellAsync(agreementId, cancellationToken);
        await SettleAsync(agreementId, cancellationToken);
    }

    // Makes the agreement's record, or brings what it copies from the agreement up to date.
    private async Task<bool> EnsureAsync(string agreementId, AgreementBillingStart start, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        var (bills, isGone) = (false, false);

        await _work.RunAsync(async services =>
        {
            var records = services.GetRequiredService<AgreementBillingStore>();

            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.FindByIdAsync(agreementId, cancellationToken);

            if (agreement is null)
            {
                isGone = true;

                return;
            }

            var record = await records.FindByIdAsync(agreementId, cancellationToken);
            var terms = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();
            var isChosen = start?.CollectionMode is { } chosen && terms.CollectionMode is not null && terms.CollectionMode != chosen;

            if (record is null)
            {
                if (agreement.Status != AgreementStatus.Active)
                {
                    if (start is not null)
                    {
                        result.Fail(S["Only an active agreement is billed. Activate it first."]);
                    }

                    return;
                }

                if (string.IsNullOrEmpty(agreement.AccountId))
                {
                    result.Fail(S["The agreement has no account to bill."]);

                    return;
                }

                record = await StartRecordAsync(services, agreement, terms, start, cancellationToken);

                if (record is null)
                {
                    return;
                }

                if (isChosen)
                {
                    await ChooseAsync(start.CollectionMode.Value);
                    record.CollectionMode = start.CollectionMode.Value;
                }
                else if (record.AccountChangedUtc is not null && terms.CollectionMode == AgreementCollectionMode.AutoPay)
                {
                    await ChooseAsync(AgreementCollectionMode.Manual);
                }

                await records.CreateAsync(record, cancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
                bills = true;

                return;
            }

            bills = true;

            var changed = isChosen;
            var wasAutomatic = record.CollectionMode == AgreementCollectionMode.AutoPay;
            var isOtherAccount = !string.IsNullOrEmpty(agreement.AccountId) && record.AccountId != agreement.AccountId;

            if (isChosen)
            {
                await ChooseAsync(start.CollectionMode.Value);
            }

            if (isOtherAccount)
            {
                record.AccountId = agreement.AccountId;
                changed = true;

                // Whoever may change the account may not have the new one charged: it is collected by hand until someone who
                // may says otherwise.
                if (start?.CollectionMode != AgreementCollectionMode.AutoPay && AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.AutoPay)
                {
                    record.AccountChangedUtc = services.GetRequiredService<IClock>().UtcNow;

                    if (terms.CollectionMode == AgreementCollectionMode.AutoPay)
                    {
                        await ChooseAsync(AgreementCollectionMode.Manual);
                    }
                }

                record.DefaultCollectionMode = AgreementCollectionMode.Manual;

                // What the account before was already asked for is charged to it, as it agreed to.
                foreach (var invoice in record.Invoices.Where(invoice => wasAutomatic && !invoice.IsClosed && !string.IsNullOrEmpty(invoice.Number)))
                {
                    invoice.KeepsCharge = true;
                }
            }

            // The activation itself may have started the billing already: what this caller agreed counts from now on.
            if (start?.CollectionMode is { } agreed && record.DefaultCollectionMode != agreed)
            {
                record.DefaultCollectionMode = agreed;
                changed = true;
            }

            var mode = AgreementBillingReader.CollectionModeOf(agreement, record);

            if (record.CollectionMode != mode)
            {
                record.CollectionMode = mode;
                changed = true;
            }

            if (record.AccountChangedUtc is not null && mode == AgreementCollectionMode.AutoPay)
            {
                record.AccountChangedUtc = null;
                changed = true;
            }

            // Someone chose by hand, which goes for every invoice.
            if (!isOtherAccount && mode == AgreementCollectionMode.Manual && (wasAutomatic || start?.CollectionMode == AgreementCollectionMode.Manual))
            {
                foreach (var invoice in record.Invoices.Where(invoice => invoice.KeepsCharge))
                {
                    invoice.KeepsCharge = false;
                    changed = true;
                }
            }

            if (record.Charges.Count == 0)
            {
                var currency = AgreementBillingWork.CurrencyOf(agreement);

                if (record.Currency != currency)
                {
                    record.Currency = currency;
                    changed = true;
                }

                if ((terms.BillFrom ?? start?.BillFrom) is { } from && record.BillFrom != from)
                {
                    record.BillFrom = from;
                    changed = true;
                }
            }

            if (record.IsSettled && !AgreementBillingReader.HasEnded(agreement))
            {
                record.IsSettled = false;
                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }

            // What was agreed when the billing was started, or follows from another account, is what the agreement says from
            // now on, for people to see and change; it is saved with the record.
            async Task ChooseAsync(AgreementCollectionMode chosenMode)
            {
                terms.CollectionMode = chosenMode;
                agreement.Put(terms);
                await agreements.UpdateAsync(agreement, null, cancellationToken);
            }
        });

        if (isGone)
        {
            await _payments.EndAsync(agreementId, result, cancellationToken);
            result.Fail(S["The agreement doesn't exist."]);
        }

        return bills;
    }

    private static async Task<AgreementBillingRecord> StartRecordAsync(IServiceProvider services, Agreement agreement, AgreementBillingTerms terms, AgreementBillingStart start, CancellationToken cancellationToken)
    {
        var clock = services.GetRequiredService<IClock>();
        var today = await AgreementBillingWork.TodayAsync(services);
        var parent = string.IsNullOrEmpty(agreement.ParentAgreementId)
            ? null
            : await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreement.ParentAgreementId, cancellationToken);

        // Seen by the hourly run only: it was active before billing was turned on. One that was just activated is left to
        // the notice of its activation, which says so.
        if (start is null && parent is null && clock.UtcNow - (agreement.ModifiedUtc ?? agreement.CreatedUtc) < _settledAfter)
        {
            return null;
        }

        var settings = await AgreementBillingWork.SettingsAsync(services);

        // The settings are for new agreements: one that renews another goes on as that one was collected, and by hand when it
        // was never billed here, as one that is only found does.
        // Another account than that one's isn't charged because of it.
        var isOtherAccount = parent is not null && start?.CollectionMode is null && parent.AccountId != agreement.AccountId;
        var mode = start?.CollectionMode
            ?? (isOtherAccount ? AgreementCollectionMode.Manual : parent?.DefaultCollectionMode)
            ?? (start is null || !string.IsNullOrEmpty(agreement.ParentAgreementId) ? AgreementCollectionMode.Manual : settings.DefaultCollectionMode);
        var from = parent is not null
            ? parent.BillFrom > agreement.StartDate ? parent.BillFrom : agreement.StartDate
            : start is not null && agreement.StartDate >= today.AddDays(-DaysBilledBack) || agreement.StartDate > today ? agreement.StartDate : today;

        return new AgreementBillingRecord
        {
            ItemId = agreement.ItemId,
            AccountId = agreement.AccountId,
            Currency = AgreementBillingWork.CurrencyOf(agreement),
            DefaultCollectionMode = mode,
            CollectionMode = isOtherAccount ? AgreementCollectionMode.Manual : terms.CollectionMode ?? mode,
            AccountChangedUtc = isOtherAccount && (terms.CollectionMode ?? parent.DefaultCollectionMode) == AgreementCollectionMode.AutoPay ? clock.UtcNow : null,
            BillFrom = terms.BillFrom ?? start?.BillFrom ?? from,
            CreatedUtc = clock.UtcNow,
        };
    }

    // Tells the observers what is written down for them, then crosses it out. One that fails is told again on the next
    // run.
    private async Task TellAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<AgreementBillingNotice> notices = [];
        await _work.RunAsync(async services => notices = [.. (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken)).Notices]);

        foreach (var notice in notices)
        {
            try
            {
                await _work.RunAsync(async services =>
                {
                    var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);

                    foreach (var observer in services.GetServices<IAgreementBillingObserver>())
                    {
                        await (notice.Kind switch
                        {
                            AgreementBillingNoticeKind.PaymentSetupMissing => observer.OnPaymentSetupMissingAsync(agreement, record, cancellationToken),
                            AgreementBillingNoticeKind.PaymentSetupCompleted => observer.OnPaymentSetupCompletedAsync(agreement, record, cancellationToken),
                            AgreementBillingNoticeKind.Overdue => observer.OnOverdueAsync(agreement, record, notice.InvoiceId, cancellationToken),
                            _ => observer.OnPaymentsCurrentAsync(agreement, record, cancellationToken),
                        });
                    }
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An observer failed on the {Kind} notice of the agreement {AgreementId}; it is told again on the next run.", notice.Kind, agreementId);

                return;
            }

            await _work.RunAsync(async services =>
            {
                var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

                if (record.Notices.RemoveAll(item => item.Id == notice.Id) > 0)
                {
                    await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                }
            });
        }
    }

    // An agreement that ended, with its periods closed and its invoices paid, isn't looked at every hour any more. It is
    // while late work is still counted, so what is recorded while this feature is off is found once it is on again.
    private Task SettleAsync(string agreementId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
            var isSettled = AgreementBillingReader.HasEnded(agreement)
                && record.MilestonesToRelease.Count == 0
                && !record.Charges.Exists(charge => charge.IsDrafted)
                && agreement is { PeriodsSettled: true, LateWorkUntil: null }
                && !(agreement.Milestones ?? []).Exists(milestone => milestone.Status != MilestoneStatus.Billed
                    && record.Charges.Exists(charge => charge.InvoiceId is not null && charge.Key == AgreementBillingReader.KeyOfMilestone(milestone.Id)))
                && record.Problem is null
                && record.Notices.Count == 0
                && record.Invoices.TrueForAll(invoice => invoice.IsClosed);

            if (isSettled)
            {
                // Its days of a period billed at the end, such as a year that its renewal shares, fall due long after its own
                // end.
                var today = await AgreementBillingWork.TodayAsync(services);
                var day = AgreementPeriods.LastDayOf(agreement)?.AddYears(1) is { } last && last > today ? last : today;
                var due = await services.GetRequiredService<AgreementBillingReader>().ReadAsync(agreement, record, day, cancellationToken);

                isSettled = due.Items.Count == 0 && due.Credits.Count == 0 && due.Problems.Count == 0;
            }

            if (record.IsSettled != isSettled)
            {
                record.IsSettled = isSettled;
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

    private sealed class Flow
    {
        public Flow(string agreementId, Flow outer)
        {
            AgreementId = agreementId;
            Outer = outer;
        }

        public Flow Outer { get; }

        public string AgreementId { get; }

        public bool LookAgain { get; set; }
    }
}
