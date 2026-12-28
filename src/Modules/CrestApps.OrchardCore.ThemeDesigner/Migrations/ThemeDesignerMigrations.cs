using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ThemeDesigner.Migrations;

internal sealed class ThemeDesignerMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        // The longest key is a template name of 255 characters after the longest kind and a colon.
        await SchemaBuilder.CreateMapIndexTableAsync<ThemeDesignVersionIndex>(table => table
            .Column<string>("VersionId", column => column.WithLength(26))
            .Column<string>("ItemKey", column => column.WithLength(280))
            .Column<bool>("Removed")
            .Column<string>("Fingerprint", column => column.WithLength(64))
            .Column<string>("Source", column => column.WithLength(32))
            .Column<DateTime>("RecordedUtc")
            .Column<string>("UserName", column => column.WithLength(255))
            .Column<int>("Length"),
            collection: ThemeDesignerStorage.CollectionName);

        // SQLite index names are global to the database, so they carry the module's name.
        await SchemaBuilder.AlterIndexTableAsync<ThemeDesignVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_VersionIndex_ItemKey", "ItemKey", "RecordedUtc", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ThemeDesignVersionIndex>(table => table
            .CreateIndex("IDX_ThemeDesigner_VersionIndex_VersionId", "VersionId", "DocumentId"),
            collection: ThemeDesignerStorage.CollectionName);

        return 1;
    }
}
