using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Banking.BankDebits.Migrations;

/// <summary>
/// Creates the tables of bank debits.
/// </summary>
internal sealed class BankDebitsMigrations : DataMigration
{
    /// <summary>
    /// Creates the index tables.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<BankDebitIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Status", column => column.WithLength(30))
            .Column<string>("IdempotencyKey", column => column.WithLength(BankDebitsConstants.MaxKeyLength))
            .Column<string>("SourceKind", column => column.WithLength(100))
            .Column<string>("SourceId", column => column.WithLength(100))
            .Column<string>("PayerName", column => column.Nullable().WithLength(255))
            .Column<string>("Description", column => column.Nullable().WithLength(255))
            .Column<string>("BankAccountId", column => column.Nullable().WithLength(26))
            .Column<string>("AuthorizationId", column => column.Nullable().WithLength(26))
            .Column<string>("FileId", column => column.Nullable().WithLength(26))
            .Column<string>("TraceNumber", column => column.Nullable().WithLength(15))
            .Column<string>("ReturnFailure", column => column.Nullable().WithLength(30))
            .Column<int>("DueDay")
            .Column<bool>("NeedsReview")
            .Column<DateTime>("CreatedUtc"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_ItemId", "ItemId", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Key", "IdempotencyKey", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Source", "SourceId", "SourceKind", "Status", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Account", "BankAccountId", "Status", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Authorization", "AuthorizationId", "Status", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_File", "FileId", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Due", "Status", "DueDay", "CreatedUtc", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankDebitIndex>(table => table
            .CreateIndex("IDX_BankDebitIndex_Created", "CreatedUtc", "Status", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<BankAccountCheckIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("BankAccountId", column => column.WithLength(26))
            .Column<string>("AccountKey", column => column.WithLength(50))
            .Column<DateTime>("CreatedUtc"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankAccountCheckIndex>(table => table
            .CreateIndex("IDX_BankAccountCheckIndex_ItemId", "ItemId", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankAccountCheckIndex>(table => table
            .CreateIndex("IDX_BankAccountCheckIndex_Account", "BankAccountId", "CreatedUtc", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<BankAccountCheckIndex>(table => table
            .CreateIndex("IDX_BankAccountCheckIndex_Key", "AccountKey", "CreatedUtc", "DocumentId"),
            collection: BankDebitsConstants.CollectionName);

        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, BankDebitsConstants.WorkCollectionName);

        return 1;
    }
}
