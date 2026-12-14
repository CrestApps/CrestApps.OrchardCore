using CrestApps.OrchardCore.Expenses.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Expenses.Migrations;

/// <summary>
/// Creates the tables of Expenses.
/// </summary>
internal sealed class ExpensesMigrations : DataMigration
{
    /// <summary>
    /// Creates the report, item, category, policy and mileage rate tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await ExpensesIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
