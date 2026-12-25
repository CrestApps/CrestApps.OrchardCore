using CrestApps.OrchardCore.Psa.Analytics.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Psa.Analytics.Indexes;

/// <summary>
/// Finds the snapshot of a day.
/// </summary>
public sealed class PsaKpiSnapshotIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ID of the snapshot.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the UTC instant the snapshot's day starts.
    /// </summary>
    public DateTime DayStartUtc { get; set; }
}

internal sealed class PsaKpiSnapshotIndexProvider : IndexProvider<PsaKpiSnapshot>
{
    public PsaKpiSnapshotIndexProvider()
    {
        CollectionName = PsaAnalyticsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<PsaKpiSnapshot> context)
        => context.For<PsaKpiSnapshotIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(snapshot => new PsaKpiSnapshotIndex
            {
                ItemId = snapshot.ItemId,
                DayStartUtc = snapshot.DayStartUtc,
            });

    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        const string collection = PsaAnalyticsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<PsaKpiSnapshotIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<DateTime>("DayStartUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PsaKpiSnapshotIndex>(table =>
        {
            table.CreateIndex("IDX_PsaKpiSnapshotIndex_Day", "DayStartUtc");
            table.CreateIndex("IDX_PsaKpiSnapshotIndex_ItemId", "ItemId");
        }, collection: collection);
    }
}
