using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Keeps expense categories in the Expenses collection.
/// </summary>
public sealed class ExpenseCategoryStore : DocumentCatalog<ExpenseCategory, ExpenseCategoryIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseCategoryStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ExpenseCategoryStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the categories that can be chosen, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    public async Task<IReadOnlyList<ExpenseCategory>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ExpenseCategory, ExpenseCategoryIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));

    /// <summary>
    /// Finds the category with a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The category, or <see langword="null"/>.</returns>
    public async Task<ExpenseCategory> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        var category = await Session.Query<ExpenseCategory, ExpenseCategoryIndex>(index => index.Name == trimmed, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return category is null ? null : await LoadedAsync(category);
    }
}
