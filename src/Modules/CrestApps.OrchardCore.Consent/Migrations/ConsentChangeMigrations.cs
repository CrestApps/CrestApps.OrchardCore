using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Consent.Migrations;

/// <summary>
/// Creates the tables of the recorded changes, of the observers still to tell and of the possible stops.
/// </summary>
internal sealed class ConsentChangeMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ConsentChangeRecordIndex>(table => table
            .Column<string>("Address", column => column.WithLength(255))
            .Column<DateTime>("HonoredUtc")
        );

        await SchemaBuilder.AlterIndexTableAsync<ConsentChangeRecordIndex>(table => table
            .CreateIndex(
                "IDX_ConsentChangeRecordIndex_Address",
                "Address",
                "HonoredUtc",
                "DocumentId")
        );

        await SchemaBuilder.CreateMapIndexTableAsync<StopRequestIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Address", column => column.WithLength(255))
            .Column<StopRequestState>("State")
            .Column<DateTime>("ReceivedUtc")
        );

        await SchemaBuilder.AlterIndexTableAsync<StopRequestIndex>(table => table
            .CreateIndex(
                "IDX_StopRequestIndex_Address",
                "Address",
                "State",
                "DocumentId")
        );

        await SchemaBuilder.AlterIndexTableAsync<StopRequestIndex>(table => table
            .CreateIndex(
                "IDX_StopRequestIndex_State",
                "State",
                "ReceivedUtc",
                "DocumentId")
        );

        await SchemaBuilder.AlterIndexTableAsync<StopRequestIndex>(table => table
            .CreateIndex(
                "IDX_StopRequestIndex_ItemId",
                "ItemId",
                "DocumentId")
        );

        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, ConsentChangeWork.CollectionName);

        return 1;
    }
}
