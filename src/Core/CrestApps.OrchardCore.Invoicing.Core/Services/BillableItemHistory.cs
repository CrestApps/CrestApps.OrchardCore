using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Writes what happened to a billable item in billing review into its history.
/// </summary>
internal static class BillableItemHistory
{
    public static void Record(BillableItem item, string action, string reason, BillingReviewer reviewer, BillableItemValues before, DateTime utcNow, string postingRuleId = null)
    {
        item.Adjustments ??= [];
        item.Adjustments.Add(new BillableItemAdjustment
        {
            Action = action,
            Utc = utcNow,
            UserId = reviewer?.UserId,
            UserName = reviewer?.UserName,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Before = before,
            After = BillableItemValues.Of(item),
            PostingRuleId = postingRuleId,
        });
    }
}
