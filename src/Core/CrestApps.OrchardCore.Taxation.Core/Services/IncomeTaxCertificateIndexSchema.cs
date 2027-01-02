using YesSql.Sql;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Creates the table of the withholding certificates.
/// </summary>
public static class IncomeTaxCertificateIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<IncomeTaxCertificateIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(100)),
            collection: TaxationConstants.IncomeTaxCollectionName);

        await schemaBuilder.AlterIndexTableAsync<IncomeTaxCertificateIndex>(table => table
            .CreateIndex("IDX_IncomeTaxCertificateIndex_ItemId", "ItemId", "DocumentId"),
            collection: TaxationConstants.IncomeTaxCollectionName);
    }
}
