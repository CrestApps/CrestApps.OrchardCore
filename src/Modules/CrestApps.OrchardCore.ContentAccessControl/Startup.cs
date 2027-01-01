using CrestApps.OrchardCore.ContentAccessControl.Drivers;
using CrestApps.OrchardCore.ContentAccessControl.Feeds;
using CrestApps.OrchardCore.ContentAccessControl.Handlers;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Indexing;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Schemas;
using CrestApps.OrchardCore.ContentAccessControl.Search;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.ContentAccessControl.Sitemaps;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Indexing;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Feeds;
using OrchardCore.Indexing;
using OrchardCore.Modules;
using OrchardCore.Search.Abstractions;
using OrchardCore.Sitemaps.Builders;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IContentTypePartDefinitionDisplayDriver, RolePickerPartContentAccessControlSettingsDisplayDriver>()
            .AddScoped<IAuthorizationHandler, RoleBasedContentItemAuthorizationHandler>();

        services.AddScopedIndexProvider<ContentAccessRoleIndexProvider>();
        services.AddDataMigration<ContentAccessControlMigrations>();
        services.AddScoped<RestrictedItemsIndexer>();
        services.AddResumableStep<RestrictedItemsReindexStep>();
        services.AddResumableStep<RestrictedTypesReindexStep>();

        // Keeps lists and searches to what their reader may open, in SQL.
        services.AddScoped<IContentAccessQueryFilter, ContentAccessQueryFilter>();
        services.AddScoped<ContentAccessReadableItems>();

        // The lists of other modules, such as the content searches of the AI tools.
        services.AddScoped<IContentListRestriction, ContentAccessListRestriction>();

        // So an AI knowledge base, which answers anyone allowed to chat, leaves restricted items out.
        services.AddIndexedDocumentVisibility<ContentAccessIndexedDocumentVisibility>();
    }
}

/// <summary>
/// Registers recipe schema contributors for Content Access Control.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, RolePickerPartContentAccessControlSchemaDefinition>();
    }
}
