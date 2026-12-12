using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.Core.Indexes;

/// <summary>
/// An agreement amendment, for an agreement's list of amendments.
/// </summary>
public sealed class AgreementAmendmentIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the amendment's number within the agreement.
    /// </summary>
    public int Sequence { get; set; }

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Indexes agreement amendments.
/// </summary>
public sealed class AgreementAmendmentIndexProvider : IndexProvider<AgreementAmendment>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementAmendmentIndexProvider"/> class.
    /// </summary>
    public AgreementAmendmentIndexProvider()
    {
        CollectionName = AgreementsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AgreementAmendment> context)
        => context.For<AgreementAmendmentIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AgreementAmendmentIndex
            {
                ItemId = item.ItemId,
                AgreementId = item.AgreementId,
                Sequence = item.Sequence,
                CreatedUtc = item.CreatedUtc,
            });
}

/// <summary>
/// Creates the agreement amendment index table.
/// </summary>
public static class AgreementAmendmentIndexSchema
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

        await schemaBuilder.CreateMapIndexTableAsync<AgreementAmendmentIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AgreementId", column => column.Nullable().WithLength(26))
            .Column<int>("Sequence", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementAmendmentIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementAmendmentIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AgreementAmendmentIndex_Agreement", "AgreementId", "Sequence");
        }, collection: collection);
    }
}

/// <summary>
/// Stores agreement amendments in the agreements' collection.
/// </summary>
public sealed class AgreementAmendmentStore : DocumentCatalog<AgreementAmendment, AgreementAmendmentIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementAmendmentStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AgreementAmendmentStore(ISession session)
        : base(session)
    {
        CollectionName = AgreementsConstants.CollectionName;
    }
}
