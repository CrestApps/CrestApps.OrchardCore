using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <inheritdoc cref="IBillingPostingRuleStore"/>
public sealed class BillingPostingRuleStore : DocumentCatalog<BillingPostingRule, BillingPostingRuleIndex>, IBillingPostingRuleStore
{
    public BillingPostingRuleStore(ISession session)
        : base(session)
    {
        CollectionName = InvoicingConstants.CollectionName;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BillingPostingRule>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => [.. await Session.Query<BillingPostingRule, BillingPostingRuleIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken)];

    /// <inheritdoc/>
    public async Task<BillingPostingRule> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();

        return await Session.Query<BillingPostingRule, BillingPostingRuleIndex>(index => index.Name == trimmed, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
