using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.Moodle.Migrations;

/// <summary>
/// Makes the tables of the moves from Moodle.
/// </summary>
internal sealed class MoodleMoveMigrations : DataMigration
{
    /// <summary>
    /// Makes the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<MoodleSourceIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("SiteKey", column => column.Nullable().WithLength(64))
            .Column<DateTime>("CreatedUtc"),
            collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.AlterIndexTableAsync<MoodleSourceIndex>(table =>
        {
            table.CreateIndex("IDX_MoodleSourceIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleSourceIndex_Created", "CreatedUtc", "ItemId", "DocumentId");
        }, collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<MoodleMappingIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("SiteKey", column => column.WithLength(64))
            .Column<int>("Version"),
            collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.AlterIndexTableAsync<MoodleMappingIndex>(table =>
        {
            table.CreateIndex("IDX_MoodleMappingIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleMappingIndex_Site", "SiteKey", "Version", "DocumentId");
        }, collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<MoodleReviewIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("SiteKey", column => column.WithLength(64)),
            collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.AlterIndexTableAsync<MoodleReviewIndex>(table =>
        {
            table.CreateIndex("IDX_MoodleReviewIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleReviewIndex_Site", "SiteKey", "DocumentId");
        }, collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<MoodleAcceptanceIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("SiteKey", column => column.WithLength(64))
            .Column<string>("RecordKey", column => column.WithLength(64)),
            collection: MoodleConstants.MoveCollectionName);

        await SchemaBuilder.AlterIndexTableAsync<MoodleAcceptanceIndex>(table =>
        {
            table.CreateIndex("IDX_MoodleAcceptanceIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleAcceptanceIndex_Record", "RecordKey", "DocumentId");
            table.CreateIndex("IDX_MoodleAcceptanceIndex_Site", "SiteKey", "DocumentId");
        }, collection: MoodleConstants.MoveCollectionName);

        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, MoodleConstants.MoveCollectionName);

        return 1;
    }
}
