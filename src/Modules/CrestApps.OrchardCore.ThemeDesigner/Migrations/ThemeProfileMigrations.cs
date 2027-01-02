using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ThemeDesigner.Migrations;

internal sealed class ThemeProfileMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ThemeProfileIndex>(table => table
            .Column<string>("ProfileId", column => column.WithLength(26))
            .Column<string>("Name", column => column.WithLength(255)),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<ThemeProfileVersionIndex>(table => table
            .Column<string>("VersionId", column => column.WithLength(26))
            .Column<string>("ProfileId", column => column.WithLength(26))
            .Column<int>("Number")
            .Column<int>("ItemCount")
            .Column<DateTime>("PublishedUtc")
            .Column<string>("PublishedBy", column => column.WithLength(255)),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<ThemeProfileItemVersionIndex>(table => table
            .Column<string>("VersionId", column => column.WithLength(26))
            .Column<string>("ProfileId", column => column.WithLength(26))
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.WithLength(255))
            .Column<bool>("Hidden")
            .Column<string>("Fingerprint", column => column.WithLength(64))
            .Column<string>("Source", column => column.WithLength(32))
            .Column<DateTime>("RecordedUtc")
            .Column<string>("UserName", column => column.WithLength(255))
            .Column<int>("Length"),
            collection: ThemeDesignerStorage.CollectionName);

        // SQLite index names are global to the database, so they carry the module's name.
        await SchemaBuilder.AlterIndexTableAsync<ThemeProfileIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_ProfileIndex_ProfileId", "ProfileId", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeProfileVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_ProfileVersionIndex_ProfileId", "ProfileId", "Number", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeProfileVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_ProfileVersionIndex_VersionId", "VersionId", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeProfileItemVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_ItemVersionIndex_ItemId", "ItemId", "ProfileId", "RecordedUtc", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeProfileItemVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_ItemVersionIndex_VersionId", "VersionId", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await CreateUserStatesAsync();

        return 2;
    }

    public async Task<int> UpdateFrom1Async()
    {
        await CreateUserStatesAsync();

        return 2;
    }

    // Opening a profile or a preview is soon done again, so what an early version kept for all designers in one document
    // isn't brought over.
    private async Task CreateUserStatesAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ThemeDesignUserStateIndex>(table => table
            .Column<string>("UserId", column => column.WithLength(255)),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeDesignUserStateIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_UserStateIndex_UserId", "UserId", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);
    }
}
