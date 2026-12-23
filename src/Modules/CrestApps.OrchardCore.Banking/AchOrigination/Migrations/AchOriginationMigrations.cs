using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Migrations;

/// <summary>
/// Creates the tables of ACH files, their entries and the bank's returns, then has the bank file settings that accounts
/// carried moved to originator profiles, a batch at a time in the background.
/// </summary>
internal sealed class AchOriginationMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public AchOriginationMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<AchOriginatedFileIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("ProfileId", column => column.Nullable().WithLength(26))
            .Column<string>("OwnerKind", column => column.WithLength(100))
            .Column<string>("GroupId", column => column.Nullable().WithLength(100))
            .Column<string>("SourceKind", column => column.Nullable().WithLength(100))
            .Column<string>("AccessKey", column => column.Nullable().WithLength(255))
            .Column<string>("Status", column => column.WithLength(30))
            .Column<string>("FileName", column => column.Nullable().WithLength(255))
            .Column<string>("OriginKey", column => column.WithLength(50))
            .Column<string>("CreationDate", column => column.WithLength(10))
            .Column<string>("ContentHash", column => column.WithLength(64))
            .Column<DateTime>("CreatedUtc"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedFileIndex>(table => table
            .CreateIndex("IDX_AchOriginatedFileIndex_ItemId", "ItemId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedFileIndex>(table => table
            .CreateIndex("IDX_AchOriginatedFileIndex_Group", "GroupId", "OwnerKind", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedFileIndex>(table => table
            .CreateIndex("IDX_AchOriginatedFileIndex_Day", "OriginKey", "CreationDate", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedFileIndex>(table => table
            .CreateIndex("IDX_AchOriginatedFileIndex_Hash", "ContentHash", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedFileIndex>(table => table
            .CreateIndex("IDX_AchOriginatedFileIndex_Created", "CreatedUtc", "Status", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("FileId", column => column.Nullable().WithLength(26))
            .Column<string>("ProfileId", column => column.Nullable().WithLength(26))
            .Column<string>("OwnerKind", column => column.WithLength(100))
            .Column<string>("OwnerId", column => column.WithLength(100))
            .Column<string>("SourceKind", column => column.Nullable().WithLength(100))
            .Column<string>("AccessKey", column => column.Nullable().WithLength(255))
            .Column<string>("TraceNumber", column => column.WithLength(15))
            .Column<string>("BankAccountId", column => column.Nullable().WithLength(26))
            .Column<bool>("IsDebit")
            .Column<bool>("IsPrenote")
            .Column<bool>("IsRejected")
            .Column<string>("ReturnCode", column => column.Nullable().WithLength(3))
            .Column<DateTime>("CreatedUtc"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_ItemId", "ItemId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_Trace", "TraceNumber", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_File", "FileId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_Owner", "OwnerId", "OwnerKind", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_Account", "BankAccountId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchOriginatedEntryIndex>(table => table
            .CreateIndex("IDX_AchOriginatedEntryIndex_Rates", "ProfileId", "CreatedUtc", "IsDebit", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<AchReturnItemIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Kind", column => column.WithLength(30))
            .Column<string>("Status", column => column.WithLength(30))
            .Column<string>("TraceNumber", column => column.WithLength(30))
            .Column<string>("Code", column => column.WithLength(10))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("FileId", column => column.Nullable().WithLength(26))
            .Column<string>("SourceKind", column => column.Nullable().WithLength(100))
            .Column<string>("AccessKey", column => column.Nullable().WithLength(255))
            .Column<DateTime>("ReceivedUtc"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchReturnItemIndex>(table => table
            .CreateIndex("IDX_AchReturnItemIndex_ItemId", "ItemId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchReturnItemIndex>(table => table
            .CreateIndex("IDX_AchReturnItemIndex_Trace", "TraceNumber", "Kind", "Code", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchReturnItemIndex>(table => table
            .CreateIndex("IDX_AchReturnItemIndex_File", "FileId", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AchReturnItemIndex>(table => table
            .CreateIndex("IDX_AchReturnItemIndex_Received", "Status", "ReceivedUtc", "DocumentId"),
            collection: AchOriginationConstants.CollectionName);

        await _steps.RequestAsync(NachaOriginSettingsUpgradeStep.StepName);

        return 1;
    }
}
