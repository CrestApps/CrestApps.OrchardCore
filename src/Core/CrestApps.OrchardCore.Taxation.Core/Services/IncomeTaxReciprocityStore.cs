using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stores the agreements between states in the Income Tax collection.
/// </summary>
public sealed class IncomeTaxReciprocityStore : DocumentCatalog<IncomeTaxReciprocity, IncomeTaxReciprocityIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public IncomeTaxReciprocityStore(ISession session)
        : base(session)
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }
}

/// <summary>
/// Indexes the agreements between states.
/// </summary>
public sealed class IncomeTaxReciprocityIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the state the person lives in.</summary>
    public string Home { get; set; }

    /// <summary>Gets or sets the state the person works in.</summary>
    public string Work { get; set; }
}

/// <summary>
/// Maps agreements between states to <see cref="IncomeTaxReciprocityIndex"/> rows.
/// </summary>
public sealed class IncomeTaxReciprocityIndexProvider : IndexProvider<IncomeTaxReciprocity>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityIndexProvider"/> class.
    /// </summary>
    public IncomeTaxReciprocityIndexProvider()
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<IncomeTaxReciprocity> context)
    {
        context
            .For<IncomeTaxReciprocityIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(agreement => new IncomeTaxReciprocityIndex
            {
                ItemId = agreement.ItemId,
                Home = agreement.Home,
                Work = agreement.Work,
            });
    }
}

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
