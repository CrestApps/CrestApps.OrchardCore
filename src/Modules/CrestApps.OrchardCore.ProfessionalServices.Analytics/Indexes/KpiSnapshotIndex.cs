using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;

/// <summary>
/// Finds the snapshot of a day.
/// </summary>
public sealed class KpiSnapshotIndex : MapIndex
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

internal sealed class KpiSnapshotIndexProvider : IndexProvider<ProfessionalServicesKpiSnapshot>
{
    public KpiSnapshotIndexProvider()
    {
        CollectionName = ProfessionalServicesAnalyticsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<ProfessionalServicesKpiSnapshot> context)
        => context.For<KpiSnapshotIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(snapshot => new KpiSnapshotIndex
            {
                ItemId = snapshot.ItemId,
                DayStartUtc = snapshot.DayStartUtc,
            });

    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        const string collection = ProfessionalServicesAnalyticsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<KpiSnapshotIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<DateTime>("DayStartUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<KpiSnapshotIndex>(table =>
        {
            table.CreateIndex("IDX_KpiSnapshotIndex_Day", "DayStartUtc");
            table.CreateIndex("IDX_KpiSnapshotIndex_ItemId", "ItemId");
        }, collection: collection);
    }
}
