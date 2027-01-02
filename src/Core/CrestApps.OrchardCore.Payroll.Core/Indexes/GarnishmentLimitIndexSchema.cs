using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Creates the table of the limits of garnishment orders.
/// </summary>
public static class GarnishmentLimitIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollGarnishmentLimitIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Type", column => column.Nullable().WithLength(50)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollGarnishmentLimitIndex>(table => table
            .CreateIndex("IDX_PayrollGarnishmentLimitIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);
    }
}
