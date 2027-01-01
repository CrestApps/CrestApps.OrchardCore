using YesSql.Sql;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Creates the table of the agreements between states.
/// </summary>
public static class IncomeTaxReciprocityIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<IncomeTaxReciprocityIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Home", column => column.Nullable().WithLength(50))
            .Column<string>("Work", column => column.Nullable().WithLength(50)),
            collection: TaxationConstants.IncomeTaxCollectionName);

        await schemaBuilder.AlterIndexTableAsync<IncomeTaxReciprocityIndex>(table => table
            .CreateIndex("IDX_IncomeTaxReciprocityIndex_ItemId", "ItemId", "DocumentId"),
            collection: TaxationConstants.IncomeTaxCollectionName);
    }
}
