using YesSql.Sql;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Creates the table of the taxes a site is expected to have rules for.
/// </summary>
public static class IncomeTaxCoverageIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<IncomeTaxCoverageIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(100))
            .Column<string>("TaxCode", column => column.Nullable().WithLength(100)),
            collection: TaxationConstants.IncomeTaxCollectionName);

        await schemaBuilder.AlterIndexTableAsync<IncomeTaxCoverageIndex>(table => table
            .CreateIndex("IDX_IncomeTaxCoverageIndex_ItemId", "ItemId", "DocumentId"),
            collection: TaxationConstants.IncomeTaxCollectionName);

        await schemaBuilder.AlterIndexTableAsync<IncomeTaxCoverageIndex>(table => table
            .CreateIndex("IDX_IncomeTaxCoverageIndex_TaxCode", "TaxCode", "DocumentId"),
            collection: TaxationConstants.IncomeTaxCollectionName);
    }
}
