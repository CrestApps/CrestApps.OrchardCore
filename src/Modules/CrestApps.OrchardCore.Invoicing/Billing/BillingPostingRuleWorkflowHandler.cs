using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Starts <see cref="BillingPostingRuleChangedEvent"/> after a posting rule is saved or deleted.
/// </summary>
internal sealed class BillingPostingRuleWorkflowHandler : CatalogEntryHandlerBase<BillingPostingRule>
{
    public override Task CreatedAsync(CreatedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(BillingPostingRule rule, string change)
    {
        BillingReviewWorkflowObserver.Trigger(nameof(BillingPostingRuleChangedEvent), new Dictionary<string, object>
        {
            ["RuleId"] = rule.ItemId,
            ["Name"] = rule.Name,
            ["SourceType"] = rule.SourceType,
            ["Enabled"] = rule.Enabled,
            ["Change"] = change,
        }, rule.ItemId);

        return Task.CompletedTask;
    }
}
