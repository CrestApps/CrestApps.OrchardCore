using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.Core.Indexes;

/// <summary>
/// An agreement type, for the list and lookups by name.
/// </summary>
public sealed class AgreementTypeIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the agreement kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets whether it is offered.
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// Indexes agreement types.
/// </summary>
public sealed class AgreementTypeIndexProvider : IndexProvider<AgreementType>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeIndexProvider"/> class.
    /// </summary>
    public AgreementTypeIndexProvider()
    {
        CollectionName = AgreementsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AgreementType> context)
        => context.For<AgreementTypeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AgreementTypeIndex
            {
                ItemId = item.ItemId,
                Name = item.Name?.Length > 255 ? item.Name[..255] : item.Name,
                Kind = item.Kind,
                Enabled = item.Enabled,
            });
}

/// <summary>
/// Creates the agreement type index table.
/// </summary>
public static class AgreementTypeIndexSchema
{
    /// <summary>
    /// Creates the table and its database indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AgreementsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<AgreementTypeIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("Kind", column => column.Nullable().WithLength(64))
            .Column<bool>("Enabled", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementTypeIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementTypeIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AgreementTypeIndex_Name", "Name");
        }, collection: collection);
    }
}
