using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContactCenter.Migrations;

internal sealed class DialerCampaignAnswerIndexMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<DialerCampaignAnswerIndex>(table => table
            .Column<string>("CampaignId", column => column.WithLength(DialerDecisionIndexColumns.IdLength))
            .Column<DateTime>("DayUtc", column => column.NotNull())
            .Column<int>("Answered")
            .Column<int>("Abandoned"),
            collection: ContactCenterStorage.CollectionName);

        // It holds every column the count reads, so the table itself isn't touched.
        await SchemaBuilder.AlterIndexTableAsync<DialerCampaignAnswerIndex>(table => table
            .CreateIndex(
                "IDX_DialerCampaignAnswerIndex_Day",
                "CampaignId",
                "DayUtc",
                "Answered",
                "Abandoned"),
            collection: ContactCenterStorage.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<DialerCampaignAnswerIndex>(table => table
            .CreateIndex(
                "IDX_DialerCampaignAnswerIndex_DocumentId",
                "DocumentId"),
            collection: ContactCenterStorage.CollectionName);

        return 1;
    }
}
