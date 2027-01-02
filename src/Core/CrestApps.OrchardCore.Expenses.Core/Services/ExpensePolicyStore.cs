using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Keeps expense policies in the Expenses collection.
/// </summary>
public sealed class ExpensePolicyStore : DocumentCatalog<ExpensePolicy, ExpensePolicyIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensePolicyStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ExpensePolicyStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the policies that apply.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The policies.</returns>
    public async Task<IReadOnlyList<ExpensePolicy>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ExpensePolicy, ExpensePolicyIndex>(index => index.Enabled, collection: CollectionName).ListAsync(cancellationToken));
}
