using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Telemetry;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketplace.Services;

/// <summary>
/// A Disbursements provider that can pay a vendor: the disbursement's payee is the vendor
/// (<see cref="MarketplaceConstants.VendorPartyKind"/>) and its source the order whose earnings it pays
/// (<see cref="MarketplaceConstants.PayoutSourceKind"/>). Vendor payouts are disbursements, so they are batched,
/// released, listed and reported by the Disbursements building block.
/// </summary>
public interface IVendorPayoutProvider : IDisbursementProvider
{
}

/// <summary>
/// What vendors earn: each paid sale of their products, less the store's commission, held in escrow until released,
/// with refunds taken back, then paid out order by order.
/// </summary>
public sealed class MarketplaceService
{
    private readonly IVendorStore _vendors;
    private readonly IVendorEarningStore _earnings;
    private readonly IVendorPayoutStore _payouts;
    private readonly IContentManager _contentManager;
    private readonly IOrderStore _orders;
    private readonly ISiteService _siteService;
    private readonly IEnumerable<IVendorPayoutProvider> _payoutProviders;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public MarketplaceService(
        IVendorStore vendors,
        IVendorEarningStore earnings,
        IVendorPayoutStore payouts,
        IContentManager contentManager,
        IOrderStore orders,
        ISiteService siteService,
        IEnumerable<IVendorPayoutProvider> payoutProviders,
        IServiceProvider serviceProvider,
        ILocalClock localClock,
        IClock clock,
        ILogger<MarketplaceService> logger,
        IStringLocalizer<MarketplaceService> stringLocalizer)
    {
        _vendors = vendors;
        _earnings = earnings;
        _payouts = payouts;
        _contentManager = contentManager;
        _orders = orders;
        _siteService = siteService;
        _payoutProviders = payoutProviders;
        _serviceProvider = serviceProvider;
        _localClock = localClock;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    public bool CanPayOut
        => _payoutProviders.Any() && _serviceProvider.GetService<IDisbursementService>() is not null;

    /// <summary>
    /// Records what each vendor earns on a paid order. Recording an order twice records nothing more.
    /// </summary>
    public async Task<int> RecordSaleAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if ((await _earnings.ListByOrderAsync(order.ItemId, cancellationToken)).Any(earning => earning.Kind == VendorEarningKind.Sale))
        {
            return 0;
        }

        var settings = await _siteService.GetSettingsAsync<MarketplaceSettings>();
        var now = _clock.UtcNow;
        var paidUtc = order.PaidUtc ?? now;
        var recorded = 0;

        foreach (var line in order.Lines ?? [])
        {
            var item = await _contentManager.GetPurchasedAsync(line);

            if (item?.TryGet<VendorPart>(out var part) != true || string.IsNullOrEmpty(part.VendorId) ||
                await _vendors.FindByIdAsync(part.VendorId, cancellationToken) is not { } vendor)
            {
                continue;
            }

            var gross = MarketplaceLedger.GetLineGross(line.LineTotal, order.Subtotal, order.DiscountTotal, order.Currency);
            var percent = vendor.CommissionPercent ?? settings.CommissionPercent;
            var (commission, net) = MarketplaceLedger.Split(gross, percent, order.Currency);

            await _earnings.CreateAsync(new VendorEarning
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                VendorId = vendor.ItemId,
                OrderId = order.ItemId,
                OrderNumber = order.OrderNumber,
                LineId = line.LineId,
                Title = line.Title,
                Currency = order.Currency,
                Gross = gross,
                CommissionPercent = percent,
                Commission = commission,
                Net = net,
                Kind = VendorEarningKind.Sale,
                Status = VendorEarningStatus.Held,
                HoldUntilUtc = paidUtc.AddDays(Math.Max(0, settings.HoldDays)),

                // Goods wait until they're on their way; a service or a download only for the hold.
                AwaitsFulfillment = settings.ReleaseOnFulfillment && line.ProductType is ProductType.Good or ProductType.Undefined,
                CreatedUtc = now,
            }, cancellationToken);

            recorded++;
        }

        return recorded;
    }

    /// <summary>
    /// Takes back each vendor's share of a refund: an entry against what it earned on the order, released with it, or
    /// against its next payout when that was paid out already.
    /// </summary>
    public async Task RecordRefundAsync(Order order, OrderRefund refund, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(refund);

        var earnings = await _earnings.ListByOrderAsync(order.ItemId, cancellationToken);
        var sales = earnings.Where(earning => earning.Kind == VendorEarningKind.Sale).ToList();

        if (sales.Count == 0 || earnings.Any(earning => earning.Kind == VendorEarningKind.Refund && earning.LineId == refund.RefundId))
        {
            return;
        }

        var paid = order.Total ?? order.Subtotal;
        var now = _clock.UtcNow;

        foreach (var sale in sales)
        {
            var gross = MarketplaceLedger.GetRefundShare(sale.Gross, refund.Amount, paid, sale.Currency);

            if (gross <= 0m)
            {
                continue;
            }

            var (commission, net) = MarketplaceLedger.Split(-gross, sale.CommissionPercent, sale.Currency);

            await _earnings.CreateAsync(new VendorEarning
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                VendorId = sale.VendorId,
                OrderId = order.ItemId,
                OrderNumber = order.OrderNumber,

                // The refund's id, so the same refund is taken back once.
                LineId = refund.RefundId,
                Title = sale.Title,
                Currency = sale.Currency,
                Gross = -gross,
                CommissionPercent = sale.CommissionPercent,
                Commission = commission,
                Net = net,
                Kind = VendorEarningKind.Refund,

                // Held with its sale, or, when the sale was paid out, ready to come off the next payout.
                Status = sale.Status == VendorEarningStatus.Held ? VendorEarningStatus.Held : VendorEarningStatus.Available,
                HoldUntilUtc = sale.HoldUntilUtc,
                AwaitsFulfillment = sale.AwaitsFulfillment,
                CreatedUtc = now,
            }, cancellationToken);
        }
    }

    /// <summary>
    /// Releases what's held whose hold ended, and whose order is fulfilled when it waits for that.
    /// </summary>
    public async Task<int> ReleaseDueAsync(int take, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var released = 0;
        var fulfilled = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var earning in await _earnings.ListByStatusAsync(VendorEarningStatus.Held, now, take, cancellationToken))
        {
            if (earning.AwaitsFulfillment)
            {
                if (!fulfilled.TryGetValue(earning.OrderId, out var isFulfilled))
                {
                    // An order nothing in which ships, or a store that doesn't track shipping, has no fulfillment to wait for.
                    isFulfilled = await _orders.FindByIdAsync(earning.OrderId, cancellationToken) is { FulfillmentStatus: null or OrderFulfillmentStatus.Fulfilled };
                    fulfilled[earning.OrderId] = isFulfilled;
                }

                if (!isFulfilled)
                {
                    continue;
                }
            }

            await ReleaseAsync(earning, now, cancellationToken);
            released++;
        }

        return released;
    }

    /// <summary>
    /// Releases what a vendor earned on an order now, such as for a service delivered, whatever the hold.
    /// </summary>
    public async Task<int> ReleaseOrderAsync(string vendorId, string orderId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var held = (await _earnings.ListByOrderAsync(orderId, cancellationToken)).Where(earning => earning.VendorId == vendorId && earning.Status == VendorEarningStatus.Held).ToList();

        foreach (var earning in held)
        {
            await ReleaseAsync(earning, now, cancellationToken);
        }

        return held.Count;
    }

    /// <summary>
    /// Pays a vendor what's released, one transfer per order, from that order's payment. Returns how much was paid and
    /// why anything wasn't.
    /// </summary>
    public async Task<(decimal Paid, IReadOnlyList<string> Failures)> PayOutAsync(Vendor vendor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vendor);

        var failures = new List<string>();
        var settings = await _siteService.GetSettingsAsync<MarketplaceSettings>();

        if (SelectPayoutProvider(_payoutProviders, settings.PayoutProvider) is not { } provider)
        {
            return (0m, [_payoutProviders.Any()
                ? S["Choose the payout provider in the marketplace settings: more than one is enabled, or the one chosen is not."].Value
                : S["No payout provider is enabled, such as 'Marketplace payouts' with Stripe Connect."].Value]);
        }

        if (vendor.Status != VendorStatus.Active || !vendor.PayoutsEnabled)
        {
            return (0m, ["The vendor can't be paid out yet: it's suspended, or its payout account isn't set up."]);
        }

        if (_serviceProvider.GetService<IDisbursementService>() is not { } disbursements)
        {
            return (0m, [S["Turn on 'Disbursements': vendor payouts are sent as disbursements."].Value]);
        }

        // One payout of a vendor at a time, committed before the next one reads the earnings, so two payouts started
        // together never send the same earnings twice.
        var (locker, locked) = _serviceProvider.GetService<IDistributedLock>() is { } locks
            ? await locks.TryAcquireLockAsync($"Marketplace:Payout:{vendor.ItemId}", TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5))
            : (null, true);

        if (!locked)
        {
            return (0m, [S["A payout of this vendor is already running. Try again in a moment."].Value]);
        }

        try
        {
            var paid = 0m;
            var now = _clock.UtcNow;
            var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

            foreach (var group in (await _earnings.ListAvailableAsync(vendor.ItemId, cancellationToken)).GroupBy(earning => (earning.OrderId, earning.Currency)))
            {
                var amount = Money.Round(group.Sum(earning => earning.Net), group.Key.Currency);

                // A refund bigger than what's left of the order waits for later sales to make up for it.
                if (amount <= 0m)
                {
                    continue;
                }

                var order = await _orders.FindByIdAsync(group.Key.OrderId, cancellationToken);
                var payout = new VendorPayout
                {
                    ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                    VendorId = vendor.ItemId,
                    OrderId = group.Key.OrderId,
                    OrderNumber = order?.OrderNumber ?? group.First().OrderNumber,
                    Amount = amount,
                    Currency = group.Key.Currency,
                    EarningIds = [.. group.Select(earning => earning.ItemId)],
                    Provider = provider.Name,
                    CreatedUtc = now,
                };

                // Stable for the same vendor, order and earnings, so a retry after a transfer went through but its save
                // failed is answered with the same transfer instead of paying the vendor twice.
                payout.IdempotencyKey = MarketplaceLedger.GetPayoutKey(vendor.ItemId, group.Key.OrderId, payout.EarningIds, group.Max(earning => earning.RefusedPayouts));

                string transferId;
                string failure;

                try
                {
                    (transferId, failure, payout.DisbursementId) = await DisburseAsync(disbursements, provider, vendor, payout, today, cancellationToken);
                }
                catch (Exception exception)
                {
                    MarketplaceTelemetry.RecordPayout(provider.Name, CrestAppsOrchardCoreTelemetry.GetOutcome(exception));

                    throw;
                }

                MarketplaceTelemetry.RecordPayout(provider.Name, failure is null ? MarketplaceTelemetry.OutcomePaid : MarketplaceTelemetry.OutcomeFailed);

                payout.TransferId = transferId;
                payout.Failure = failure;
                payout.Status = failure is null ? VendorPayoutStatus.Paid : VendorPayoutStatus.Failed;

                await _payouts.CreateAsync(payout, cancellationToken);

                if (failure is not null)
                {
                    // The provider keeps its answer for a key, so the next try of these earnings needs a new key.
                    foreach (var earning in group)
                    {
                        earning.RefusedPayouts++;

                        await _earnings.UpdateAsync(earning, cancellationToken);
                    }

                    failures.Add(failure);
                    _logger.LogWarning("Order '{OrderNumber}' couldn't be paid out to vendor '{VendorId}': {Failure}", payout.OrderNumber, vendor.ItemId, failure);

                    continue;
                }

                // Read again, since the transfer may have committed what was read before it.
                foreach (var earningId in payout.EarningIds)
                {
                    if (await _earnings.FindByIdAsync(earningId, cancellationToken) is { } earning)
                    {
                        earning.Status = VendorEarningStatus.PaidOut;
                        earning.PayoutId = payout.ItemId;

                        await _earnings.UpdateAsync(earning, cancellationToken);
                    }
                }

                paid += amount;
            }

            if (_serviceProvider.GetService<global::YesSql.ISession>() is { } session)
            {
                await session.SaveChangesAsync(cancellationToken);
            }

            return (paid, failures);
        }
        finally
        {
            if (locker is not null)
            {
                await locker.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Pays out every active vendor whose payouts are set up, for the automatic payouts.
    /// </summary>
    public async Task PayOutAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var vendor in await _vendors.ListAllAsync(cancellationToken))
        {
            if (vendor.Status == VendorStatus.Active && vendor.PayoutsEnabled)
            {
                await PayOutAsync(vendor, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Returns a vendor's totals by currency: held, ready to pay out, and paid out.
    /// </summary>
    public static IList<(string Currency, decimal Held, decimal Available, decimal PaidOut)> GetTotals(IEnumerable<VendorEarning> earnings)
        => [.. earnings
            .GroupBy(earning => earning.Currency ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .Select(group => (
                group.Key,
                group.Where(earning => earning.Status == VendorEarningStatus.Held).Sum(earning => earning.Net),
                group.Where(earning => earning.Status == VendorEarningStatus.Available).Sum(earning => earning.Net),
                group.Where(earning => earning.Status == VendorEarningStatus.PaidOut).Sum(earning => earning.Net)))];

    /// <summary>
    /// Returns the payout provider named <paramref name="name"/>, or the only one enabled when no name is given;
    /// <see langword="null"/> when none matches or several are enabled and none is named.
    /// </summary>
    /// <param name="providers">The enabled payout providers.</param>
    /// <param name="name">The name chosen in the settings, if any.</param>
    public static IVendorPayoutProvider SelectPayoutProvider(IEnumerable<IVendorPayoutProvider> providers, string name)
    {
        ArgumentNullException.ThrowIfNull(providers);

        if (!string.IsNullOrWhiteSpace(name))
        {
            return providers.FirstOrDefault(provider => string.Equals(provider.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        var enabled = providers.Take(2).ToList();

        return enabled.Count == 1 ? enabled[0] : null;
    }

    // Records the payout as a disbursement (the same key gives the same disbursement, so a retry after the transfer went
    // through is answered with that transfer) and, while it is pending, sends it in a batch of its own.
    private async Task<(string TransferId, string Failure, string DisbursementId)> DisburseAsync(
        IDisbursementService disbursements,
        IVendorPayoutProvider provider,
        Vendor vendor,
        VendorPayout payout,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var created = await disbursements.CreateAsync(new DisbursementRequest
        {
            Payee = new PartyRef(MarketplaceConstants.VendorPartyKind, vendor.ItemId),
            PayeeName = vendor.Name,
            IsBusinessPayee = true,
            Amount = payout.Amount,
            Currency = payout.Currency,
            Method = provider.Method,
            SourceKind = MarketplaceConstants.PayoutSourceKind,
            SourceId = payout.OrderId,
            AccessScope = vendor.ItemId,
            Memo = string.IsNullOrEmpty(payout.OrderNumber) ? null : S["Order {0}", payout.OrderNumber].Value,
            EffectiveDate = today,
            IdempotencyKey = payout.IdempotencyKey,
        }, cancellationToken);

        if (!created.Succeeded)
        {
            return (null, string.Join(" ", created.Errors), null);
        }

        var disbursement = created.Disbursement;

        if (disbursement.Status == DisbursementStatus.Pending)
        {
            var (batch, problems) = await disbursements.CreateBatchAsync(provider.Name, [disbursement.ItemId], today, cancellationToken);

            if (batch is null)
            {
                return (null, string.Join(" ", problems), disbursement.ItemId);
            }

            var errors = await disbursements.ReleaseBatchAsync(batch, cancellationToken);

            if (errors.Count > 0)
            {
                return (null, string.Join(" ", errors), disbursement.ItemId);
            }

            disbursement = await _serviceProvider.GetRequiredService<IDisbursementManager>().FindByIdAsync(disbursement.ItemId, cancellationToken) ?? disbursement;
        }

        return disbursement.Status switch
        {
            DisbursementStatus.Failed or DisbursementStatus.Canceled or DisbursementStatus.Returned or DisbursementStatus.Reversed
                => (null, disbursement.FailureReason ?? S["The payout was not sent."].Value, disbursement.ItemId),
            DisbursementStatus.Pending or DisbursementStatus.Batched
                => (null, S["The payout is waiting in a batch that was not released."].Value, disbursement.ItemId),
            _ => (disbursement.TraceNumber, null, disbursement.ItemId),
        };
    }

    private async Task ReleaseAsync(VendorEarning earning, DateTime now, CancellationToken cancellationToken)
    {
        earning.Status = VendorEarningStatus.Available;
        earning.ReleasedUtc = now;

        await _earnings.UpdateAsync(earning, cancellationToken);
    }
}
