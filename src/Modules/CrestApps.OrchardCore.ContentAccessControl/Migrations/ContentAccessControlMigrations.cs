using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Models;
using YesSql;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContentAccessControl.Migrations;

/// <summary>
/// Creates <see cref="ContentAccessRoleIndex"/> and fills it with the items that were restricted before it existed.
/// </summary>
internal sealed class ContentAccessControlMigrations : DataMigration
{
    /// <summary>
    /// The category of Orchard Core's indexing tasks for content items (<c>IndexingConstants.ContentsIndexSource</c>).
    /// </summary>
    internal const string ContentIndexingCategory = "Content";

    private const int BatchSize = 100;

    // The tries of a batch whose items editors change meanwhile; the last one saves the items one by one.
    private const int MaxAttempts = 3;

    public async Task<int> CreateAsync()
    {
        await CreateRoleIndexTableAsync(SchemaBuilder);

        // Items restricted before the index existed are indexed again once the feature is running, a batch at a time.
        ShellScope.AddDeferredTask(IndexRestrictedItemsAsync);

        return 2;
    }

    /// <summary>
    /// Indexes again the restricted items that have a role name longer than the column, which used to get no row and
    /// now gets one in its short form. The items are read once; only those with such a role are written.
    /// </summary>
    /// <returns>The new version.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Orchard Core calls migration steps on the migration instance.")]
    public int UpdateFrom1()
    {
        ShellScope.AddDeferredTask(scope => IndexItemsWithLongRoleNamesAsync(scope.ServiceProvider));

        return 2;
    }

    /// <summary>
    /// Creates the table of <see cref="ContentAccessRoleIndex"/>.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the table exists.</returns>
    internal static async Task CreateRoleIndexTableAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<ContentAccessRoleIndex>(table => table
            .Column<string>(nameof(ContentAccessRoleIndex.ContentItemId), column => column.WithLength(26))
            .Column<string>(nameof(ContentAccessRoleIndex.ContentType), column => column.WithLength(ContentItemIndex.MaxContentTypeSize))
            .Column<string>(nameof(ContentAccessRoleIndex.RoleName), column => column.WithLength(ContentAccessRoleIndex.MaxRoleNameLength)));

        await schemaBuilder.AlterIndexTableAsync<ContentAccessRoleIndex>(table =>
        {
            table.CreateIndex("IDX_ContentAccessRoleIndex_ContentItemId", nameof(ContentAccessRoleIndex.ContentItemId), nameof(ContentAccessRoleIndex.RoleName));
            table.CreateIndex("IDX_ContentAccessRoleIndex_RoleName", nameof(ContentAccessRoleIndex.RoleName), nameof(ContentAccessRoleIndex.ContentType), "DocumentId");
        });
    }

    private static Task IndexRestrictedItemsAsync(ShellScope scope)
        => IndexItemsAsync(scope.ServiceProvider);

    /// <summary>
    /// Indexes again the restricted items that have a role name longer than the column, whether or not the role is
    /// still defined: an item keeps the names it was restricted to even after a role is renamed or deleted.
    /// </summary>
    /// <param name="services">The services of a shell scope.</param>
    /// <returns>A task that completes when the items are indexed.</returns>
    internal static Task IndexItemsWithLongRoleNamesAsync(IServiceProvider services)
        => IndexItemsAsync(services, include: (definition, contentItem) => Task.FromResult(HasLongRoleName(definition, contentItem)));

    /// <summary>
    /// Whether an item is restricted to a role name longer than the column of <see cref="ContentAccessRoleIndex"/>.
    /// </summary>
    /// <param name="definition">The item's content type.</param>
    /// <param name="contentItem">The item.</param>
    /// <returns>Whether it has such a role.</returns>
    internal static bool HasLongRoleName(ContentTypeDefinition definition, ContentItem contentItem)
        => ContentAccessRestriction.GetRoleNames(definition, contentItem).Any(name => name.Length > ContentAccessRoleIndex.MaxRoleNameLength);

    /// <summary>
    /// Indexes again the roles of the published items of the given content types, or of every restricted type, a batch
    /// at a time: a type whose restriction was turned on gets its rows, one whose restriction was turned off loses them.
    /// Each item saved is queued for the search indexes, which copy it again into the AI knowledge bases built from
    /// them, with its new visibility.
    /// </summary>
    /// <remarks>
    /// An item is saved as it was read. Just before the batch is written, the items still published and latest as they
    /// were read are kept and the others left alone (deleted, unpublished, a draft discarded meanwhile), and each one is
    /// saved with a concurrency check, which catches an editor's save that checks concurrency too: such a batch is read
    /// again, and on the last try each item is saved on its own, skipping the ones that still conflict. A change made in
    /// the instant between that last check and the write, by a save that doesn't check concurrency, can still be
    /// overwritten.
    /// </remarks>
    /// <param name="services">The services of a shell scope.</param>
    /// <param name="contentTypes">The content types, or <see langword="null"/> for every restricted type.</param>
    /// <param name="include">Which items to index again, or <see langword="null"/> for all of them.</param>
    /// <returns>A task that completes when the items are indexed.</returns>
    internal static async Task IndexItemsAsync(IServiceProvider services, IReadOnlyCollection<string> contentTypes = null, Func<ContentTypeDefinition, ContentItem, Task<bool>> include = null)
    {
        var logger = services.GetRequiredService<ILogger<ContentAccessControlMigrations>>();
        var definitions = services.GetRequiredService<IContentDefinitionManager>();
        var types = contentTypes?.ToArray() ?? (await definitions.ListTypeDefinitionsAsync())
            .Where(ContentAccessRestriction.IsRestricted)
            .Select(type => type.Name)
            .ToArray();

        if (types.Length == 0)
        {
            return;
        }

        var indexingTasks = services.GetService<IIndexingTaskManager>();
        var lastId = 0L;
        var count = 0;

        while (await IndexBatchAsync(services, definitions, types, lastId, include, logger) is { } batch)
        {
            lastId = batch.LastId;
            count += batch.Saved.Count;

            if (indexingTasks is null)
            {
                continue;
            }

            foreach (var contentItemId in batch.Saved)
            {
                await indexingTasks.CreateTaskAsync(new CreateIndexingTaskContext(contentItemId, ContentIndexingCategory, RecordIndexingTaskTypes.Update));
            }
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Content Access Control indexed the roles of {Count} restricted content items.", count);
        }
    }

    // One batch after the given document, in its own session so a large site never holds every item at once; the session
    // gets the scoped index providers as Orchard's own does.
    private static async Task<(long LastId, List<string> Saved)?> IndexBatchAsync(IServiceProvider services, IContentDefinitionManager definitions, string[] types, long afterId, Func<ContentTypeDefinition, ContentItem, Task<bool>> include, ILogger logger)
    {
        var store = services.GetRequiredService<IStore>();

        for (var attempt = 1; ; attempt++)
        {
            await using var session = CreateSession(store, services);
            var items = (await session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types) && index.DocumentId > afterId)
                .OrderBy(index => index.DocumentId)
                .Take(BatchSize)
                .ListAsync()).ToList();

            if (items.Count == 0)
            {
                return null;
            }

            var candidates = new List<ContentItem>();

            foreach (var item in items)
            {
                if (include is null || await include(await definitions.GetTypeDefinitionAsync(item.ContentType), item))
                {
                    candidates.Add(item);
                }
            }

            var current = await KeepCurrentAsync(store, candidates);

            if (attempt == MaxAttempts)
            {
                return (items[^1].Id, await SaveOneByOneAsync(store, services, current, logger));
            }

            foreach (var item in current)
            {
                await session.SaveAsync(item, checkConcurrency: true);
            }

            try
            {
                await session.SaveChangesAsync();

                return (items[^1].Id, [.. current.Select(item => item.ContentItemId)]);
            }
            catch (ConcurrencyException)
            {
                // An item of the batch was saved meanwhile: read the batch again.
            }
        }
    }

    // The items whose version is still published and latest as it was read: not deleted, unpublished or replaced since.
    private static async Task<List<ContentItem>> KeepCurrentAsync(IStore store, List<ContentItem> items)
    {
        if (items.Count == 0)
        {
            return items;
        }

        var ids = items.Select(item => item.Id).ToArray();

        await using var session = store.CreateSession();
        var rows = (await session.QueryIndex<ContentItemIndex>(index => index.DocumentId.IsIn(ids)).ListAsync())
            .ToDictionary(row => row.DocumentId);

        return [.. items.Where(item => rows.TryGetValue(item.Id, out var row) && row.Published == item.Published && row.Latest == item.Latest)];
    }

    // Each item read again and saved in its own session, so an item that keeps changing doesn't hold back the others.
    private static async Task<List<string>> SaveOneByOneAsync(IStore store, IServiceProvider services, List<ContentItem> items, ILogger logger)
    {
        var saved = new List<string>();
        var skipped = 0;

        foreach (var read in items)
        {
            await using var session = CreateSession(store, services);
            var item = await session.GetAsync<ContentItem>(read.Id);

            if (item is null || item.Published != read.Published || item.Latest != read.Latest)
            {
                continue;
            }

            await session.SaveAsync(item, checkConcurrency: true);

            try
            {
                await session.SaveChangesAsync();
                saved.Add(item.ContentItemId);
            }
            catch (ConcurrencyException)
            {
                skipped++;
            }
        }

        if (skipped > 0 && logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning("Content Access Control could not index the roles of {Count} content items that kept changing; they are indexed when next saved.", skipped);
        }

        return saved;
    }

    private static ISession CreateSession(IStore store, IServiceProvider services)
    {
        var session = store.CreateSession();
        session.RegisterIndexes([.. services.GetServices<IScopedIndexProvider>()]);

        return session;
    }
}
