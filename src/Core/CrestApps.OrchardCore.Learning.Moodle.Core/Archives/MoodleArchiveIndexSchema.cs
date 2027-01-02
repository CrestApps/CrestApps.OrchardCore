using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Makes the tables of the archive.
/// </summary>
public static class MoodleArchiveIndexSchema
{
    /// <summary>
    /// Makes the tables.
    /// </summary>
    /// <param name="builder">The schema builder.</param>
    public static async Task CreateAsync(ISchemaBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        await builder.CreateMapIndexTableAsync<MoodleArchiveItemIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("CourseId", column => column.WithLength(26))
            .Column<string>("Kind", column => column.WithLength(64))
            .Column<DateTime>("WrittenUtc", column => column.Nullable())
            .Column<string>("SearchText", column => column.Nullable().Unlimited()),
            collection: MoodleConstants.ArchiveCollectionName);

        await builder.AlterIndexTableAsync<MoodleArchiveItemIndex>(table =>
        {
            table.CreateIndex("IDX_MoodleArchiveItemIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleArchiveItemIndex_Course", "CourseId", "Kind", "WrittenUtc", "ItemId", "DocumentId");
            table.CreateIndex("IDX_MoodleArchiveItemIndex_Written", "WrittenUtc", "ItemId", "DocumentId");
        }, collection: MoodleConstants.ArchiveCollectionName);

        await builder.CreateMapIndexTableAsync<MoodleArchiveAuthorIndex>(table => table
            .Column<string>("UserId", column => column.WithLength(26)),
            collection: MoodleConstants.ArchiveCollectionName);

        await builder.AlterIndexTableAsync<MoodleArchiveAuthorIndex>(
            table => table.CreateIndex("IDX_MoodleArchiveAuthorIndex_User", "UserId", "DocumentId"),
            collection: MoodleConstants.ArchiveCollectionName);
    }
}
