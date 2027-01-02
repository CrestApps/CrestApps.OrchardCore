using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The default <see cref="IPurchaseRequisitionDelivery"/>: under the requisition's lock, every line with units ready is
/// checked first (serial numbers, units held), then each is issued for the requisition from what is held for it, to its
/// customer, so serialized units can become the customer's assets.
/// </summary>
public sealed class PurchaseRequisitionDelivery : IPurchaseRequisitionDelivery
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(60);

    private readonly PurchaseRequisitionManager _requisitions;
    private readonly PurchaseRequisitionService _service;
    private readonly IStockIssueService _issues;
    private readonly IStockItemStore _items;
    private readonly IDistributedLock _distributedLock;

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionDelivery(
        PurchaseRequisitionManager requisitions,
        PurchaseRequisitionService service,
        IStockIssueService issues,
        IStockItemStore items,
        IDistributedLock distributedLock,
        IStringLocalizer<PurchaseRequisitionDelivery> stringLocalizer)
    {
        _requisitions = requisitions;
        _service = service;
        _issues = issues;
        _items = items;
        _distributedLock = distributedLock;
        S = stringLocalizer;
    }

    public async Task<PurchaseRequisitionDeliveryResult> DeliverAsync(string requisitionId, IReadOnlyDictionary<string, IReadOnlyList<string>> serialNumbers, StockActor actor, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(requisitionId))
        {
            return new PurchaseRequisitionDeliveryResult(0, [S["Choose a requisition."].Value]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(PurchaseRequisitionService.LockName(requisitionId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new PurchaseRequisitionDeliveryResult(0, [S["The requisition is being changed by someone else. Try again in a moment."].Value]);
        }

        await using (locker)
        {
            if (await _requisitions.FindByIdAsync(requisitionId, cancellationToken) is not { } requisition)
            {
                return new PurchaseRequisitionDeliveryResult(0, [S["The requisition doesn't exist."].Value]);
            }

            if (requisition.IsClosed)
            {
                return new PurchaseRequisitionDeliveryResult(0, [S["A delivered or canceled requisition can't be delivered."].Value]);
            }

            var issues = new List<(PurchaseRequisitionLine Line, StockIssue Issue)>();
            var errors = new List<string>();

            foreach (var line in requisition.Lines.Where(line => line.ReadyToDeliver > 0))
            {
                var serials = serialNumbers?.GetValueOrDefault(line.LineId) ?? [];
                var item = await _items.FindByIdAsync(line.StockItemId, cancellationToken);
                var quantity = line.ReadyToDeliver;

                // A serialized line delivers the units whose serial numbers are given, no more than are ready.
                if (item?.Tracking == StockTracking.Serial)
                {
                    if (serials.Count == 0)
                    {
                        continue;
                    }

                    if (serials.Count > quantity)
                    {
                        errors.Add(S["Only {0} units of {1} are ready; {2} serial numbers were entered.", quantity, line.Title, serials.Count].Value);

                        continue;
                    }

                    quantity = serials.Count;
                }

                var issue = new StockIssue
                {
                    StockItemId = line.StockItemId,
                    LocationId = requisition.LocationId,
                    Quantity = quantity,
                    SerialNumbers = serials,
                    IssuedFor = PurchaseRequisitionService.Ref(requisition),
                    AccountId = requisition.AccountId,
                    FromHold = true,
                    Reason = S["Delivered for requisition {0}.", requisition.Number].Value,
                };

                errors.AddRange(await _issues.ValidateAsync(issue, cancellationToken));
                issues.Add((line, issue));
            }

            if (errors.Count > 0)
            {
                return new PurchaseRequisitionDeliveryResult(0, errors);
            }

            if (issues.Count == 0)
            {
                return new PurchaseRequisitionDeliveryResult(0, [S["Enter the serial numbers of the units to deliver."].Value]);
            }

            var delivered = 0;

            foreach (var (line, issue) in issues)
            {
                var result = await _issues.IssueAsync(issue, actor, cancellationToken);

                if (!result.Succeeded)
                {
                    // Checked above in the same unit of work, so only a race lands here; the caller discards the work.
                    return new PurchaseRequisitionDeliveryResult(0, result.Errors);
                }

                line.Delivered += issue.Quantity;
                delivered += issue.Quantity;
            }

            await _service.RefreshAsync(requisition, cancellationToken);
            await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);

            return new PurchaseRequisitionDeliveryResult(delivered, []);
        }
    }
}
