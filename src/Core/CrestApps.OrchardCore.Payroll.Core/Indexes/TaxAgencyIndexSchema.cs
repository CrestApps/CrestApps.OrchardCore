using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Creates the tables of the agencies payroll taxes are paid to and of the legal holidays that move a deposit.
/// </summary>
public static class TaxAgencyIndexSchema
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollTaxAgencyIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(100)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollTaxAgencyIndex>(table => table
            .CreateIndex("IDX_PayrollTaxAgencyIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollTaxHolidayIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Calendar", column => column.Nullable().WithLength(100)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollTaxHolidayIndex>(table => table
            .CreateIndex("IDX_PayrollTaxHolidayIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);
    }
}
