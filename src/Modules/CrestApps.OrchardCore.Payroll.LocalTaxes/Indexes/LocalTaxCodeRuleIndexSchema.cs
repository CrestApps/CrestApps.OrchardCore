using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;

/// <summary>
/// Creates the table of how each state's local tax codes are found.
/// </summary>
public static class LocalTaxCodeRuleIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollLocalTaxCodeRuleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(50)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollLocalTaxCodeRuleIndex>(table => table
            .CreateIndex("IDX_PayrollLocalTaxCodeRuleIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);
    }
}
