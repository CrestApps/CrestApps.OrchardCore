using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Creates the table of the layouts of the agencies' files.
/// </summary>
public static class PayrollFileLayoutIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollFileLayoutIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("File", column => column.Nullable().WithLength(50)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollFileLayoutIndex>(table => table
            .CreateIndex("IDX_PayrollFileLayoutIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);
    }
}
