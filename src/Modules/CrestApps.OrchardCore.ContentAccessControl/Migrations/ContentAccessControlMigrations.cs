using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContentAccessControl.Migrations;

/// <summary>
/// Creates <see cref="ContentAccessRoleIndex"/> and fills it with the items that were restricted before it existed.
/// </summary>
internal sealed class ContentAccessControlMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentAccessControlMigrations"/> class.
    /// </summary>
    /// <param name="steps">Asks for the background step that indexes the restricted items again.</param>
    public ContentAccessControlMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await CreateRoleIndexTableAsync(SchemaBuilder);

        // Items restricted before the index existed are indexed again once the feature is running, a batch at a time.
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<RestrictedItemsIndexer>().IndexItemsAsync());

        return 2;
    }

    /// <summary>
    /// Indexes every restricted item again, in the background. An item published before its type was restricted, or before
    /// the type got a second role picker, has missing or outdated rows, and one with a role name longer than the column got
    /// none. Lists and searches now show an item only when its rows let the reader open it, so such an item would be
    /// hidden from everyone, the people allowed to see it included.
    /// </summary>
    /// <returns>The new version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await _steps.RequestAsync(RestrictedItemsReindexStep.StepName);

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
}
