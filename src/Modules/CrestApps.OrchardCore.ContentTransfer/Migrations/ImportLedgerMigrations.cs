using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using OrchardCore.Data.Migration;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContentTransfer.Migrations;

internal sealed class ImportLedgerMigrations : DataMigration
{
    private readonly IStore _store;

    public ImportLedgerMigrations(IStore store)
    {
        _store = store;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ImportRunIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Importer", column => column.WithLength(64))
            .Column<int>("Status")
            .Column<DateTime>("CreatedUtc"),
            collection: ImportLedgerConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ImportRunIndex>(table =>
        {
            table.CreateIndex("IDX_ImportRunIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_ImportRunIndex_Importer", "Importer", "CreatedUtc", "Status", "DocumentId");
        }, collection: ImportLedgerConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<ImportLedgerEntryIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("EntryKey", column => column.WithLength(ImportLedgerEntryKey.Length))
            .Column<string>("RunId", column => column.WithLength(26))
            .Column<string>("SourceSystem", column => column.WithLength(ExternalRecordKey.MaxSourceLength))
            .Column<string>("SourceKind", column => column.WithLength(ExternalRecordKey.MaxKindLength))
            .Column<int>("Outcome")
            .Column<string>("ReasonCode", column => column.Nullable().WithLength(ImportReason.MaxCodeLength))
            .Column<string>("GroupId", column => column.Nullable().WithLength(64))
            .Column<string>("TargetKind", column => column.Nullable().WithLength(64))
            .Column<string>("TargetId", column => column.Nullable().WithLength(ExternalRecordKey.MaxIdLength))
            .Column<string>("PersonId", column => column.Nullable().WithLength(ExternalRecordKey.MaxIdLength))
            .Column<bool>("IsDryRun")
            .Column<DateTime>("ModifiedUtc"),
            collection: ImportLedgerConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ImportLedgerEntryIndex>(table =>
        {
            table.CreateIndex("IDX_ImportLedgerEntryIndex_ItemId", "ItemId", "DocumentId");

            // A run's rows in their order, and the last page of a million without reading the rows themselves.
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Run", "RunId", "DocumentId");

            // The totals of a run, and its rows of one kind and outcome.
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Totals", "RunId", "SourceKind", "Outcome", "ReasonCode", "GroupId", "DocumentId");
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Group", "RunId", "GroupId", "DocumentId");

            // What earlier runs brought of one kind, to find what the other system has no more.
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Source", "SourceSystem", "SourceKind", "DocumentId");
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Target", "TargetKind", "TargetId", "DocumentId");
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Person", "PersonId", "DocumentId");
            table.CreateIndex("IDX_ImportLedgerEntryIndex_Expired", "IsDryRun", "ModifiedUtc", "DocumentId");
        }, collection: ImportLedgerConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<ImportLedgerAliasIndex>(table => table
            .Column<string>("AliasKey", column => column.WithLength(ImportLedgerEntryKey.Length)),
            collection: ImportLedgerConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ImportLedgerAliasIndex>(
            table => table.CreateIndex("IDX_ImportLedgerAliasIndex_Alias", "AliasKey", "DocumentId"),
            collection: ImportLedgerConstants.CollectionName);

        await IndexMigrationSql.CreateUniqueIndexAsync(
            SchemaBuilder,
            _store,
            typeof(ImportLedgerEntryIndex),
            ImportLedgerConstants.CollectionName,
            "UQ_ImportLedgerEntryIndex_Key",
            "EntryKey");

        return 1;
    }
}
