using CrestApps.Core.AI.Models;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.AI.Migrations;

internal sealed class AIChatSessionIndexMigrations : DataMigration
{
    private readonly YesSqlStoreOptions _option;
    private readonly IStore _store;
    private readonly ILogger<AIChatSessionIndexMigrations> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIChatSessionIndexMigrations"/> class.
    /// </summary>
    /// <param name="option">The option.</param>
    /// <param name="store">The YesSql store, read for the database schema of the index table.</param>
    /// <param name="logger">The logger.</param>
    public AIChatSessionIndexMigrations(
        IOptions<YesSqlStoreOptions> option,
        IStore store,
        ILogger<AIChatSessionIndexMigrations> logger)
    {
        _option = option.Value;
        _store = store;
        _logger = logger;
    }

    /// <summary>
    /// Creates a new async.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateAIChatSessionIndexSchemaAsync(_option);

        await CreateReportIndexAsync();

        return 6;
    }

    /// <summary>
    /// Updates the from1 async.
    /// </summary>
    public async Task<int> UpdateFrom1Async()
    {
        await BackwardCompatibleMigrationStep();

        return 4;
    }

    /// <summary>
    /// Updates the from1 async.
    /// </summary>
    public async Task<int> UpdateFrom2Async()
    {
        await BackwardCompatibleMigrationStep();

        return 4;
    }

    /// <summary>
    /// Updates the from1 async.
    /// </summary>
    public async Task<int> UpdateFrom3Async()
    {
        await BackwardCompatibleMigrationStep();

        return 4;
    }

    private async Task BackwardCompatibleMigrationStep()
    {
        try
        {
            await SchemaBuilder.AlterIndexTableAsync<AIChatSessionIndex>(table =>
            {
                table.AddColumn<ChatSessionStatus>("Status");
                table.AddColumn<DateTime>("LastActivityUtc");
            }, collection: _option.AICollectionName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add the Status and LastActivityUtc columns to the AI chat session index table. It's probably that the columns exists. You can ignore it.");
        }
    }

    /// <summary>
    /// Adds the index reports read the records through, newest first by <c>LastActivityUtc</c> a page at a time, so
    /// each page and each date range is found by seeking.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom4Async()
    {
        await CreateReportIndexAsync();

        return 5;
    }

    /// <summary>
    /// Adds the <c>ClientId</c> column, and its index, that an AI chat session index table created before the column
    /// existed does not have, then indexes the client id of the anonymous sessions that are already stored.
    /// </summary>
    /// <remarks>
    /// A tenant whose table lacks the column fails every query that reads it with <c>Invalid column name 'ClientId'</c>.
    /// The column and the index are added only when they are missing, and a failure is logged instead of thrown, so a
    /// tenant whose column was already added by hand still records the new version and the migrations after this one
    /// still run.
    /// </remarks>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom5Async()
    {
        try
        {
            await SchemaBuilder.AddAIChatSessionIndexClientIdColumnAsync(_option, _store.Configuration.Schema);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add the ClientId column or its index to the AI chat session index table. It's probably that they exist. You can ignore it.");
        }

        ShellScope.AddDeferredTask(BackfillClientIdAsync);

        return 6;
    }

    private async Task BackfillClientIdAsync(ShellScope scope)
    {
        try
        {
            var session = scope.ServiceProvider.GetRequiredService<ISession>();
            var count = await session.BackfillAIChatSessionIndexClientIdAsync(_option);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Indexed the client id of {Count} AI chat session(s).", count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to index the client id of the stored AI chat sessions. Anonymous visitors may not see their older sessions until each one is saved again.");
        }
    }

    private Task<bool> CreateReportIndexAsync()
    {
        return IndexTableIndexCreation.CreateIfMissingAsync<AIChatSessionIndex>(
            SchemaBuilder,
            "IDX_AIChatSessionIndex_Report",
            _option.AICollectionName,
            "LastActivityUtc", "Id");
    }
}
