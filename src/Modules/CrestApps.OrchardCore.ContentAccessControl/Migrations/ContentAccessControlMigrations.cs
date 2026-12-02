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
using OrchardCore.Security.Services;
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

    // The tries of a batch whose items editors change meanwhile.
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
    /// now gets one in its short form. Nothing is done on a tenant that has no role that long.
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
    /// Indexes again the restricted items that have a role name longer than the column, when the tenant has such a role.
    /// </summary>
    /// <param name="services">The services of a shell scope.</param>
    /// <returns>A task that completes when the items are indexed.</returns>
    internal static async Task IndexItemsWithLongRoleNamesAsync(IServiceProvider services)
    {
        if (services.GetService<IRoleService>() is { } roleService &&
            !(await roleService.GetRolesAsync()).Any(role => role.RoleName?.Length > ContentAccessRoleIndex.MaxRoleNameLength))
        {
            return;
        }

        await IndexItemsAsync(services, include: HasLongRoleName);
    }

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
    /// Each item is saved with a concurrency check, so a batch an editor changed meanwhile is read again rather than
    /// overwritten, and each item saved is queued for the search indexes, which copy it again into the AI knowledge
    /// bases built from them, with its new visibility.
    /// </summary>
    /// <param name="services">The services of a shell scope.</param>
    /// <param name="contentTypes">The content types, or <see langword="null"/> for every restricted type.</param>
    /// <param name="include">Which items to index again, or <see langword="null"/> for all of them.</param>
    /// <returns>A task that completes when the items are indexed.</returns>
    internal static async Task IndexItemsAsync(IServiceProvider services, IReadOnlyCollection<string> contentTypes = null, Func<ContentTypeDefinition, ContentItem, bool> include = null)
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
    // gets the scoped index providers as Orchard's own does. A batch an editor changed meanwhile is read again.
    private static async Task<(long LastId, List<string> Saved)?> IndexBatchAsync(IServiceProvider services, IContentDefinitionManager definitions, string[] types, long afterId, Func<ContentTypeDefinition, ContentItem, bool> include, ILogger logger)
    {
        var store = services.GetRequiredService<IStore>();

        for (var attempt = 1; ; attempt++)
        {
            await using var session = store.CreateSession();
            session.RegisterIndexes([.. services.GetServices<IScopedIndexProvider>()]);
            var items = (await session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types) && index.DocumentId > afterId)
                .OrderBy(index => index.DocumentId)
                .Take(BatchSize)
                .ListAsync()).ToList();

            if (items.Count == 0)
            {
                return null;
            }

            var saved = new List<string>();

            foreach (var item in items)
            {
                if (include is null || include(await definitions.GetTypeDefinitionAsync(item.ContentType), item))
                {
                    await session.SaveAsync(item, checkConcurrency: true);
                    saved.Add(item.ContentItemId);
                }
            }

            try
            {
                await session.SaveChangesAsync();

                return (items[^1].Id, saved);
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // An item of the batch was saved meanwhile: read the batch again.
            }
            catch (ConcurrencyException ex)
            {
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning(ex, "Content Access Control could not index the roles of {Count} content items that kept changing; they are indexed when next saved.", saved.Count);
                }

                return (items[^1].Id, []);
            }
        }
    }
}
