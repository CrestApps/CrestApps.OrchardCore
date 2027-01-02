using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Creates the table of the days to report a new hire.
/// </summary>
public static class NewHireReportingRuleIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollNewHireReportingRuleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(50)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollNewHireReportingRuleIndex>(table => table
            .CreateIndex("IDX_PayrollNewHireReportingRuleIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);
    }
}
