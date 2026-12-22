using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.FollowUps.Migrations;

internal sealed class FollowUpsMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<FollowUpIndex>(table => table
            .Column<string>(nameof(FollowUpIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(FollowUpIndex.Kind), column => column.WithLength(100))
            .Column<string>(nameof(FollowUpIndex.Subject), column => column.WithLength(FollowUpsConstants.MaxSubjectLength))
            .Column<string>(nameof(FollowUpIndex.SubjectKind), column => column.WithLength(FollowUpsConstants.MaxSubjectKindLength))
            .Column<string>(nameof(FollowUpIndex.Recipient), column => column.WithLength(FollowUpsConstants.MaxRecipientLength))
            .Column<string>(nameof(FollowUpIndex.State), column => column.WithLength(20))
            .Column<DateTime>(nameof(FollowUpIndex.NextDueUtc), column => column.Nullable())
            .Column<DateTime>(nameof(FollowUpIndex.CreatedUtc))
            .Column<long>(nameof(FollowUpIndex.Sequence))
            .Column<DateTime>(nameof(FollowUpIndex.ClosedUtc), column => column.Nullable())
            .Column<DateTime>(nameof(FollowUpIndex.ModifiedUtc)),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_ItemId", nameof(FollowUpIndex.ItemId), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_Subject", nameof(FollowUpIndex.Subject), nameof(FollowUpIndex.Kind), nameof(FollowUpIndex.State), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_Due", nameof(FollowUpIndex.State), nameof(FollowUpIndex.NextDueUtc), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_Created", nameof(FollowUpIndex.CreatedUtc), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_Closed", nameof(FollowUpIndex.ClosedUtc), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpIndex>(table => table
            .CreateIndex("IDX_FollowUpIndex_Recipient", nameof(FollowUpIndex.Recipient), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<FollowUpRequestedChangeIndex>(table => table
            .Column<string>(nameof(FollowUpRequestedChangeIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(FollowUpRequestedChangeIndex.FollowUpId), column => column.WithLength(26))
            .Column<DateTime>(nameof(FollowUpRequestedChangeIndex.RequestedUtc)),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpRequestedChangeIndex>(table => table
            .CreateIndex("IDX_FollowUpRequestedChangeIndex_ItemId", nameof(FollowUpRequestedChangeIndex.ItemId), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<FollowUpRequestedChangeIndex>(table => table
            .CreateIndex("IDX_FollowUpRequestedChangeIndex_FollowUpId", nameof(FollowUpRequestedChangeIndex.FollowUpId), nameof(FollowUpRequestedChangeIndex.RequestedUtc), "DocumentId"),
            collection: FollowUpsConstants.CollectionName);

        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, FollowUpsConstants.CollectionName);

        return 1;
    }
}
