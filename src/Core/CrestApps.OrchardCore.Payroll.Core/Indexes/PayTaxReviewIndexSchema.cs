using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// The table of <see cref="PayrollPayTaxReviewIndex"/>.
/// </summary>
public static class PayTaxReviewIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollPayTaxReviewIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("EmployerId", column => column.Nullable().WithLength(26))
            .Column<bool>("IsOpen"),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollPayTaxReviewIndex>(table => table
            .CreateIndex("IDX_PayrollPayTaxReviewIndex_Employer", "EmployerId", "IsOpen"),
            collection: PayrollConstants.CollectionName);
    }
}
