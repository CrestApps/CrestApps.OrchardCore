using CrestApps.OrchardCore.Consent.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Consent.Migrations;

/// <summary>
/// Creates the table of the <see cref="ConsentGrantIndex"/>.
/// </summary>
internal sealed class ConsentGrantMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ConsentGrantIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("GrantKey", column => column.NotNull().Unique().WithLength(64))
            .Column<string>("Channel", column => column.WithLength(50))
            .Column<string>("Address", column => column.WithLength(255))
            .Column<DateTime>("GivenUtc")
            .Column<DateTime>("EndsUtc")
            .Column<bool>("IsRevoked")
        );

        await SchemaBuilder.AlterIndexTableAsync<ConsentGrantIndex>(table => table
            .CreateIndex(
                "IDX_ConsentGrantIndex_Address",
                "Address",
                "GivenUtc",
                "DocumentId")
        );

        await SchemaBuilder.AlterIndexTableAsync<ConsentGrantIndex>(table => table
            .CreateIndex(
                "IDX_ConsentGrantIndex_ItemId",
                "ItemId",
                "DocumentId")
        );

        return 1;
    }
}
