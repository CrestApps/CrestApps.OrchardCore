using CrestApps.OrchardCore.ContentTransfer.Indexes;
using Microsoft.Extensions.Logging;
using OrchardCore.Data.Migration;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContentTransfer.Migrations;

public sealed class ContentTransferMigrations : DataMigration
{
    private readonly IStore _store;
    private readonly ILogger _logger;

    public ContentTransferMigrations(
        IStore store,
        ILogger<ContentTransferMigrations> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ContentTransferEntryIndex>(table => table
            .Column<string>("EntryId", column => column.WithLength(26))
            .Column<ContentTransferEntryStatus>("Status", column => column.NotNull())
            .Column<ContentTransferDirection>("Direction")
            .Column<DateTime>("CreatedUtc", column => column.NotNull())
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<string>("Owner", column => column.WithLength(26))
        );

        await SchemaBuilder.AlterIndexTableAsync<ContentTransferEntryIndex>(table => table
            .CreateIndex("IDX_ContentTransferEntryIndex_DocumentId",
                "DocumentId",
                "EntryId",
                "Status",
                "CreatedUtc",
                "ContentType",
                "Owner")
        );

        await SchemaBuilder.AlterIndexTableAsync<ContentTransferEntryIndex>(table => table
            .CreateIndex("IDX_ContentTransferEntryIndex_Status",
                "Status",
                "CreatedUtc",
                "DocumentId",
                "ContentType",
                "Owner")
        );

        await SchemaBuilder.AlterIndexTableAsync<ContentTransferEntryIndex>(table => table
            .CreateIndex("IDX_ContentTransferEntryIndex_Direction",
                "Direction",
                "Status",
                "CreatedUtc",
                "DocumentId")
        );

        return 3;
    }

    public async Task<int> UpdateFrom1Async()
    {
        try
        {
            await SchemaBuilder.AlterIndexTableAsync<ContentTransferEntryIndex>(table =>
                table.AddColumn<ContentTransferDirection>("Direction"));

            await SchemaBuilder.AlterIndexTableAsync<ContentTransferEntryIndex>(table => table
                .CreateIndex("IDX_ContentTransferEntryIndex_Direction",
                    "Direction",
                    "Status",
                    "CreatedUtc",
                    "DocumentId")
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The 'Direction' column may already exist on the ContentTransferEntryIndex table.");
        }

        return 2;
    }

    public async Task<int> UpdateFrom2Async()
    {
        // The status was declared as text, while its number is what is written and asked for. PostgreSQL doesn't compare
        // the two, so no import ever ran there. Other databases convert by themselves, and keep the column they have.
        if (SchemaBuilder.Dialect.Name == "PostgreSql")
        {
            var tableName = SchemaBuilder.Dialect.QuoteForTableName(
                SchemaBuilder.TablePrefix + SchemaBuilder.TableNameConvention.GetIndexTable(typeof(ContentTransferEntryIndex), collection: null),
                _store.Configuration.Schema);
            var columnName = SchemaBuilder.Dialect.QuoteForColumnName(nameof(ContentTransferEntryIndex.Status));

            await using var command = SchemaBuilder.Connection.CreateCommand();
            command.Transaction = SchemaBuilder.Transaction;
            command.CommandText = $"ALTER TABLE {tableName} ALTER COLUMN {columnName} TYPE integer USING {columnName}::integer";
            await command.ExecuteNonQueryAsync();
        }

        return 3;
    }
}
