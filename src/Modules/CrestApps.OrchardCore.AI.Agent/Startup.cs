using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.Analytics;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Roles;
using CrestApps.OrchardCore.AI.Agent.Services;
using CrestApps.OrchardCore.AI.Agent.System;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Startup(IStringLocalizer<Startup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListTimeZoneTool>(ListTimeZoneTool.TheName)
            .WithTitle(S["List system time zones"])
            .WithDescription(S["Retrieves a list of the available time zones in the system."])
            .WithCategory(S["System"])
            .Selectable();
        services.MarkAIToolAnonymousSafe(ListTimeZoneTool.TheName);

        services.AddCoreAITool<ListAIProfilesTool>(ListAIProfilesTool.TheName)
            .WithTitle(S["List AI profiles"])
            .WithDescription(S["Lists AI profiles with optional filters for type, analytics, data extraction, and post-session processing."])
            .WithCategory(S["AI profiles"])
            .Selectable();
        services.RequireAIToolPermission(ListAIProfilesTool.TheName, AIPermissions.ManageAIProfiles);

        services.AddCoreAITool<ViewAIProfileTool>(ViewAIProfileTool.TheName)
            .WithTitle(S["View AI profile"])
            .WithDescription(S["Retrieves detailed configuration for a specific AI profile by ID or name."])
            .WithCategory(S["AI profiles"])
            .Selectable();
        services.RequireAIToolPermission(ViewAIProfileTool.TheName, AIPermissions.ManageAIProfiles);

        services.AddCoreAITool<ListAIConversationsTool>(ListAIConversationsTool.TheName)
            .WithTitle(S["List AI conversations"])
            .WithDescription(S["Lists AI conversations on every channel, newest first, with optional filters."])
            .WithCategory(S["AI conversations"])
            .Selectable();
        services.RequireAIToolPermission(ListAIConversationsTool.TheName, AIPermissions.ManageAIQuality);

        services.AddCoreAITool<ViewAIConversationTool>(ViewAIConversationTool.TheName)
            .WithTitle(S["View AI conversation"])
            .WithDescription(S["Reads an AI conversation's transcript, variables, extracted fields, analysis, evaluations and flow."])
            .WithCategory(S["AI conversations"])
            .Selectable();
        services.RequireAIToolPermission(ViewAIConversationTool.TheName, AIPermissions.ManageAIQuality);

        services.AddCoreAITool<GetAIContactMemoryTool>(GetAIContactMemoryTool.TheName)
            .WithTitle(S["Get AI contact memory"])
            .WithDescription(S["Reads what the AI remembers about a contact."])
            .WithCategory(S["AI conversations"])
            .Selectable();
        services.RequireAIToolPermission(GetAIContactMemoryTool.TheName, AIPermissions.ManageAIQuality);
    }
}

/// <summary>
/// Registers services and configuration for the Recipes feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecipesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecipesStartup(IStringLocalizer<RecipesStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // Recipe import gate (review of PR 1334, F1 and F5): the recipe can hold any step, so it asks for approval as
        // importOrchardCoreRecipe does.
        services.AddCoreAITool<ApplySystemSettingsTool>(ApplySystemSettingsTool.TheName)
            .WithTitle(S["Apply site configuration"])
            .WithDescription(S["Applies predefined system configurations and settings using AI assistance."])
            .WithCategory(S["Recipes"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(ApplySystemSettingsTool.TheName, OrchardCorePermissions.ManageRecipes);

        services.AddCoreAITool<GetRecipeJsonSchemaTool>(GetRecipeJsonSchemaTool.TheName)
            .WithTitle(S["Get Orchard Core recipe JSON schema"])
            .WithDescription(S["Returns a JSON Schema definition for Orchard Core recipes or a specific recipe step. Call this immediately before importOrchardCoreRecipe whenever that tool is available, then build the recipe JSON to match the schema."])
            .WithCategory(S["Recipes"])
            .Selectable();
        services.RequireAIToolPermission(GetRecipeJsonSchemaTool.TheName, OrchardCorePermissions.ManageRecipes);

        services.AddCoreAITool<ListRecipeStepsAndSchemasTool>(ListRecipeStepsAndSchemasTool.TheName)
            .WithTitle(S["List Orchard Core recipe steps and schemas"])
            .WithDescription(S["Lists all available Orchard Core recipe steps and returns their JSON schema definitions."])
            .WithCategory(S["Recipes"])
            .Selectable();
        services.RequireAIToolPermission(ListRecipeStepsAndSchemasTool.TheName, OrchardCorePermissions.ManageRecipes);

        services.AddCoreAITool<ImportOrchardTool>(ImportOrchardTool.TheName)
            .WithTitle(S["Import Orchard Core recipe"])
            .WithDescription(S["Enables AI agents to import and run Orchard Core recipes within your site. Before calling this tool, call getOrchardCoreRecipeJsonSchema first whenever it is available, then build the recipe JSON to match that schema exactly."])
            .WithCategory(S["Recipes"])
            .WithDependency(GetRecipeJsonSchemaTool.TheName)
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(ImportOrchardTool.TheName, OrchardCorePermissions.ManageRecipes);

        services.AddCoreAITool<ListNonStartupRecipesTool>(ListNonStartupRecipesTool.TheName)
            .WithTitle(S["List non-startup recipes"])
            .WithDescription(S["Retrieves all available Orchard Core recipes that are not executed during startup."])
            .WithCategory(S["Recipes"])
            .Selectable();
        services.RequireAIToolPermission(ListNonStartupRecipesTool.TheName, OrchardCorePermissions.ManageRecipes);

        services.AddCoreAITool<ExecuteStartupRecipesTool>(ExecuteStartupRecipesTool.TheName)
            .WithTitle(S["Run non-startup recipes"])
            .WithDescription(S["Executes Orchard Core recipes that are not configured to run at application startup."])
            .WithCategory(S["Recipes"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(ExecuteStartupRecipesTool.TheName, OrchardCorePermissions.ManageRecipes);
    }
}

/// <summary>
/// Registers services and configuration for the Tenants feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Tenants)]
public sealed class TenantsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TenantsStartup(IStringLocalizer<TenantsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListStartupRecipesTool>(ListStartupRecipesTool.TheName)
            .WithTitle(S["List startup recipes"])
            .WithDescription(S["Retrieves a list of Orchard Core recipes configured to run at application startup."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(ListStartupRecipesTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<CreateTenantTool>(CreateTenantTool.TheName)
            .WithTitle(S["Create tenant"])
            .WithDescription(S["Creates a new tenant in the Orchard Core application."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(CreateTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<GetTenantTool>(GetTenantTool.TheName)
            .WithTitle(S["Get tenant information"])
            .WithDescription(S["Retrieves detailed information about a specific tenant."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(GetTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<ListTenantTool>(ListTenantTool.TheName)
            .WithTitle(S["List all tenants"])
            .WithDescription(S["Returns information about all tenants in the system."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(ListTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<EnableTenantTool>(EnableTenantTool.TheName)
            .WithTitle(S["Enable tenant"])
            .WithDescription(S["Enables a tenant that is currently disabled."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(EnableTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<DisableTenantTool>(DisableTenantTool.TheName)
            .WithTitle(S["Disable tenant"])
            .WithDescription(S["Disables a tenant that is currently active."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(DisableTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<RemoveTenantTool>(RemoveTenantTool.TheName)
            .WithTitle(S["Remove tenant"])
            .WithDescription(S["Removes an existing tenant that can be safely deleted."])
            .WithCategory(S["Tenants management"])
            .AsDestructive()
            .Selectable();
        services.RequireAIToolPermission(RemoveTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<ReloadTenantTool>(ReloadTenantTool.TheName)
            .WithTitle(S["Reload tenant"])
            .WithDescription(S["Reloads the configuration and state of an existing tenant."])
            .WithCategory(S["Tenants management"])
            .Selectable();
        services.RequireAIToolPermission(ReloadTenantTool.TheName, OrchardCorePermissions.ManageTenants);

        services.AddCoreAITool<SetupTenantTool>(SetupTenantTool.TheName)
            .WithTitle(S["Setup tenant"])
            .WithDescription(S["Sets up new tenants."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(SetupTenantTool.TheName, OrchardCorePermissions.ManageTenants);
    }
}

/// <summary>
/// Registers services and configuration for the Contents feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentsStartup(IStringLocalizer<ContentsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IContentItemPayloadAssistanceService, DefaultContentItemPayloadAssistanceService>();
        services.TryAddScoped<ContentItemPreparationService>();

        services.AddCoreAITool<SearchForContentsTool>(SearchForContentsTool.TheName)
            .WithTitle(S["Search content items"])
            .WithDescription(S["Provides a way to search for content items."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(SearchForContentsTool.TheName, CommonPermissions.ListContent);

        services.AddCoreAITool<GetSampleContentItemForContentTypeTool>(GetSampleContentItemForContentTypeTool.TheName)
            .WithTitle(S["Generate content item sample"])
            .WithDescription(S["Generates a structured sample content item for a specified content type. Before calling createOrUpdateContentItem, call getContentItemSchema first whenever it is available to inspect the exact schema contract. If the sample contains nested or contained content items, include them in the parent payload when calling createOrUpdateContentItem instead of creating them separately."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(GetSampleContentItemForContentTypeTool.TheName, ContentTypesPermissions.ViewContentTypes);

        services.AddCoreAITool<PublishContentTool>(PublishContentTool.TheName)
            .WithTitle(S["Publish content item"])
            .WithDescription(S["Publishes a draft or previously unpublished content item."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(PublishContentTool.TheName, CommonPermissions.PublishOwnContent);

        services.AddCoreAITool<UnpublishContentTool>(UnpublishContentTool.TheName)
            .WithTitle(S["Unpublish content item"])
            .WithDescription(S["Unpublishes a currently published content item."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(UnpublishContentTool.TheName, CommonPermissions.PublishOwnContent);

        services.AddCoreAITool<GetContentTool>(GetContentTool.TheName)
            .WithTitle(S["Retrieve content item"])
            .WithDescription(S["Retrieves a specific content item by its ID or type."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(GetContentTool.TheName, CommonPermissions.ViewContent);

        services.AddCoreAITool<DeleteContentTool>(DeleteContentTool.TheName)
            .WithTitle(S["Delete content item"])
            .WithDescription(S["Deletes a content item from the system."])
            .WithCategory(S["Content management"])
            .AsDestructive()
            .Selectable();
        services.RequireAIToolPermission(DeleteContentTool.TheName, CommonPermissions.DeleteOwnContent);

        services.AddCoreAITool<CloneContentTool>(CloneContentTool.TheName)
            .WithTitle(S["Clone content item"])
            .WithDescription(S["Creates a duplicate of an existing content item."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(CloneContentTool.TheName, CommonPermissions.CloneOwnContent);

        services.AddCoreAITool<CreateOrUpdateContentTool>(CreateOrUpdateContentTool.TheName)
            .WithTitle(S["Create or update content item"])
            .WithDescription(S["Creates a new content item or updates an existing one. Before calling this tool, call getContentItemSchema first whenever it is available and request the parent content type plus any nested content types you plan to include. Call this tool once for the top-level content item and include any nested or contained content items in the same payload instead of calling it separately for each nested item."])
            .WithCategory(S["Content management"])
            .WithDependency(GetContentItemSchemaTool.TheName)
            .Selectable();
        services.RequireAIToolPermission(CreateOrUpdateContentTool.TheName, CommonPermissions.EditOwnContent);

        services.AddCoreAITool<GetContentItemLinkTool>(GetContentItemLinkTool.TheName)
            .WithTitle(S["Retrieve a link for a content item"])
            .WithDescription(S["Retrieves a link for a content item."])
            .WithCategory(S["Content management"])
            .Selectable();
        services.RequireAIToolPermission(GetContentItemLinkTool.TheName, CommonPermissions.ViewContent);
    }
}

/// <summary>
/// Registers recipe-backed content payload assistance when the Recipes feature is enabled.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents, CrestAppsRecipesConstants.Feature.Area)]
public sealed class ContentRecipesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentRecipesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentRecipesStartup(IStringLocalizer<ContentRecipesStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IContentItemPayloadAssistanceService, RecipeContentItemPayloadAssistanceService>());

        services.AddCoreAITool<GetContentItemSchemaTool>(GetContentItemSchemaTool.TheName)
            .WithTitle(S["Get content item schema"])
            .WithDescription(S["Returns the current content-item JSON schema for one or more Orchard Core content types. Call this immediately before createOrUpdateContentItem whenever that tool is available so the payload follows the exact schema contract for the parent content type and any nested content types."])
            .WithCategory(S["Content management"]);
        services.RequireAIToolPermission(GetContentItemSchemaTool.TheName, ContentTypesPermissions.ViewContentTypes);
    }
}

/// <summary>
/// Registers services and configuration for the ContentDefinitions feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ContentTypes)]
public sealed class ContentDefinitionsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentDefinitionsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentDefinitionsStartup(IStringLocalizer<ContentDefinitionsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ContentMetadataService>();

        services.AddCoreAITool<GetContentTypeDefinitionsTool>(GetContentTypeDefinitionsTool.TheName)
            .WithTitle(S["Get content type definitions"])
            .WithDescription(S["Retrieves the definitions of all available content types."])
            .WithCategory(S["Content definitions"])
            .Selectable();
        services.RequireAIToolPermission(GetContentTypeDefinitionsTool.TheName, ContentTypesPermissions.ViewContentTypes);

        services.AddCoreAITool<GetContentPartDefinitionsTool>(GetContentPartDefinitionsTool.TheName)
            .WithTitle(S["Get content part definitions"])
            .WithDescription(S["Retrieves the definitions of all available content parts."])
            .WithCategory(S["Content definitions"])
            .Selectable();
        services.RequireAIToolPermission(GetContentPartDefinitionsTool.TheName, ContentTypesPermissions.ViewContentTypes);

        services.AddCoreAITool<ListContentTypesDefinitionsTool>(ListContentTypesDefinitionsTool.TheName)
            .WithTitle(S["List available content types definitions"])
            .WithDescription(S["Provides a list of available content types definitions."])
            .WithCategory(S["Content definitions"])
            .Selectable();
        services.RequireAIToolPermission(ListContentTypesDefinitionsTool.TheName, ContentTypesPermissions.ViewContentTypes);

        services.AddCoreAITool<ListContentPartsDefinitionsTool>(ListContentPartsDefinitionsTool.TheName)
            .WithTitle(S["List available content parts definitions"])
            .WithDescription(S["Provides a list of available content parts definitions."])
            .WithCategory(S["Content definitions"])
            .Selectable();
        services.RequireAIToolPermission(ListContentPartsDefinitionsTool.TheName, ContentTypesPermissions.ViewContentTypes);

        services.AddCoreAITool<ListContentFieldsTool>(ListContentFieldsTool.TheName)
            .WithTitle(S["List available content fields"])
            .WithDescription(S["Provides a list of available content fields."])
            .WithCategory(S["Content definitions"])
            .Selectable();
        services.RequireAIToolPermission(ListContentFieldsTool.TheName, ContentTypesPermissions.ViewContentTypes);
    }
}

/// <summary>
/// Registers services and configuration for the ContentDefinitionRecipesTools feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ContentTypes, OrchardCoreFeatureIds.RecipesCore)]
public sealed class ContentDefinitionRecipesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentDefinitionRecipesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentDefinitionRecipesToolsStartup(IStringLocalizer<ContentDefinitionRecipesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<RemoveContentTypeDefinitionsTool>(RemoveContentTypeDefinitionsTool.TheName)
            .WithTitle(S["Remove content type definitions"])
            .WithDescription(S["Removes the content type definition."])
            .WithCategory(S["Content definitions"])
            .AsDestructive()
            .Selectable();
        services.RequireAIToolPermission(RemoveContentTypeDefinitionsTool.TheName, ContentTypesPermissions.EditContentTypes);

        services.AddCoreAITool<RemoveContentPartDefinitionsTool>(RemoveContentPartDefinitionsTool.TheName)
            .WithTitle(S["Remove content part definitions"])
            .WithDescription(S["Removes the content part definition."])
            .WithCategory(S["Content definitions"])
            .AsDestructive()
            .Selectable();
        services.RequireAIToolPermission(RemoveContentPartDefinitionsTool.TheName, ContentTypesPermissions.EditContentTypes);

        // Recipe import gate (review of PR 1334, H1): the recipe can hold any step, so it asks for approval as
        // importOrchardCoreRecipe does.
        services.AddCoreAITool<CreateOrUpdateContentTypeDefinitionsTool>(CreateOrUpdateContentTypeDefinitionsTool.TheName)
            .WithTitle(S["Create or update content type definition"])
            .WithDescription(S["Creates a new content type definition or updates an existing one."])
            .WithCategory(S["Content definitions"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(CreateOrUpdateContentTypeDefinitionsTool.TheName, ContentTypesPermissions.EditContentTypes);
    }
}

/// <summary>
/// Registers services and configuration for the Features feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Features)]
public sealed class FeaturesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FeaturesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FeaturesStartup(IStringLocalizer<FeaturesStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<DisableFeatureTool>(DisableFeatureTool.TheName)
            .WithTitle(S["Disable site feature"])
            .WithDescription(S["Disabled site features."])
            .WithCategory(S["Features management"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(DisableFeatureTool.TheName, OrchardCorePermissions.ManageFeatures);

        services.AddCoreAITool<EnableFeatureTool>(EnableFeatureTool.TheName)
            .WithTitle(S["Enable site feature"])
            .WithDescription(S["Enable site features."])
            .WithCategory(S["Features management"])
            .Selectable();
        services.RequireAIToolPermission(EnableFeatureTool.TheName, OrchardCorePermissions.ManageFeatures);

        services.AddCoreAITool<FeaturesSearchTool>(FeaturesSearchTool.TheName)
            .WithTitle(S["Search for site feature"])
            .WithDescription(S["Search available features for a match."])
            .WithCategory(S["Features management"])
            .Selectable();
        services.RequireAIToolPermission(FeaturesSearchTool.TheName, OrchardCorePermissions.ManageFeatures);

        services.AddCoreAITool<ListFeaturesTool>(ListFeaturesTool.TheName)
            .WithTitle(S["List site features"])
            .WithDescription(S["Retrieves available site features."])
            .WithCategory(S["Features management"])
            .Selectable();
        services.RequireAIToolPermission(ListFeaturesTool.TheName, OrchardCorePermissions.ManageFeatures);

        services.AddCoreAITool<GetFeatureTool>(GetFeatureTool.TheName)
            .WithTitle(S["Get site features"])
            .WithDescription(S["Retrieves info about a feature."])
            .WithCategory(S["Features management"])
            .Selectable();
        services.RequireAIToolPermission(GetFeatureTool.TheName, OrchardCorePermissions.ManageFeatures);
    }
}

/// <summary>
/// Registers services and configuration for the Notifications feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NotificationsStartup(IStringLocalizer<NotificationsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SendNotificationTool>(SendNotificationTool.TheName)
            .WithTitle(S["Send user notification"])
            .WithDescription(S["Sends a notification message to a user."])
            .WithCategory(S["Communications"])
            .Selectable();
        services.RequireAIToolPermission(SendNotificationTool.TheName, AIPermissions.CreateAIToolPermission(SendNotificationTool.TheName));
    }
}

/// <summary>
/// Registers services and configuration for the Email feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Email)]
public sealed class EmailStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailStartup(IStringLocalizer<EmailStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SendEmailTool>(SendEmailTool.TheName)
            .WithTitle(S["Send emails"])
            .WithDescription(S["Sends an email using the configured email provider."])
            .WithCategory(S["Communications"])
            .AsExternal()
            .Selectable();
        services.RequireAIToolPermission(SendEmailTool.TheName, AIPermissions.CreateAIToolPermission(SendEmailTool.TheName));
    }
}

/// <summary>
/// Registers services and configuration for the Sms feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sms)]
public sealed class SmsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SmsStartup(IStringLocalizer<SmsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SendSmsTool>(SendSmsTool.TheName)
            .WithTitle(S["Send SMS message"])
            .WithDescription(S["Sends a SMS message to a user."])
            .WithCategory(S["Communications"])
            .AsExternal()
            .Selectable();
        services.RequireAIToolPermission(SendSmsTool.TheName, AIPermissions.CreateAIToolPermission(SendSmsTool.TheName));
    }
}

/// <summary>
/// Registers services and configuration for the Users feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Users)]
public sealed class UsersStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="UsersStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UsersStartup(IStringLocalizer<UsersStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetUserInfoTool>(GetUserInfoTool.TheName)
            .WithTitle(S["Get user info"])
            .WithDescription(S["Gets information about a user."])
            .WithCategory(S["Users management"])
            .Selectable();
        services.RequireAIToolPermission(GetUserInfoTool.TheName, UsersPermissions.ViewUsers);

        services.AddCoreAITool<SearchForUsersTool>(SearchForUsersTool.TheName)
            .WithTitle(S["Search users"])
            .WithDescription(S["Search the system for users."])
            .WithCategory(S["Users management"])
            .Selectable();
        services.RequireAIToolPermission(SearchForUsersTool.TheName, UsersPermissions.ListUsers);
    }
}

/// <summary>
/// Registers services and configuration for the Roles feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Roles)]
public sealed class RolesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RolesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RolesStartup(IStringLocalizer<RolesStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetRoleTool>(GetRoleTool.TheName)
            .WithTitle(S["Get role info"])
            .WithDescription(S["Gets information about a role."])
            .WithCategory(S["Roles management"])
            .Selectable();
        services.RequireAIToolPermission(GetRoleTool.TheName, OrchardCorePermissions.ViewRoles);
    }
}

/// <summary>
/// Registers services and configuration for the Workflows feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkflowsStartup(IStringLocalizer<WorkflowsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetWorkflowTypesTool>(GetWorkflowTypesTool.TheName)
            .WithTitle(S["Get workflow type info"])
            .WithDescription(S["Gets information about a workflow type."])
            .WithCategory(S["Workflow management"])
            .Selectable();
        services.RequireAIToolPermission(GetWorkflowTypesTool.TheName, OrchardCorePermissions.ManageWorkflows);

        services.AddCoreAITool<ListWorkflowTypesTool>(ListWorkflowTypesTool.TheName)
            .WithTitle(S["List workflow type"])
            .WithDescription(S["List information about a workflow types."])
            .WithCategory(S["Workflow management"])
            .Selectable();
        services.RequireAIToolPermission(ListWorkflowTypesTool.TheName, OrchardCorePermissions.ManageWorkflows);
    }
}

/// <summary>
/// Registers services and configuration for the WorkflowsRecipes feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows, OrchardCoreFeatureIds.RecipesCore)]
public sealed class WorkflowsRecipesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowsRecipesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkflowsRecipesStartup(IStringLocalizer<WorkflowsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // Recipe import gate (review of PR 1334, F1 and F5): the recipe can hold any step and can bring in an enabled
        // workflow, so it asks for approval as importOrchardCoreRecipe does.
        services.AddCoreAITool<CreateOrUpdateWorkflowTool>(CreateOrUpdateWorkflowTool.TheName)
            .WithTitle(S["Create workflows"])
            .WithDescription(S["Create or update information a workflow."])
            .WithCategory(S["Workflow management"])
            .AsSecurity()
            .Selectable();
        services.RequireAIToolPermission(CreateOrUpdateWorkflowTool.TheName, OrchardCorePermissions.ManageWorkflows);

        services.AddCoreAITool<ListWorkflowActivitiesTool>(ListWorkflowActivitiesTool.TheName)
            .WithTitle(S["List workflow activities"])
            .WithDescription(S["List all available tasks and activities a workflow."])
            .WithCategory(S["Workflow management"])
            .Selectable();
        services.RequireAIToolPermission(ListWorkflowActivitiesTool.TheName, OrchardCorePermissions.ManageWorkflows);
    }
}

/// <summary>
/// Registers services and configuration for the ChatAnalyticsTools feature.
/// </summary>
[RequireFeatures(AIConstants.Feature.ChatAnalytics)]
public sealed class ChatAnalyticsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatAnalyticsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatAnalyticsToolsStartup(IStringLocalizer<ChatAnalyticsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<QueryChatSessionMetricsTool>(QueryChatSessionMetricsTool.TheName)
            .WithTitle(S["Query chat session metrics"])
            .WithDescription(S["Queries aggregated chat session analytics metrics with optional date range and profile filters. Returns statistics for generating charts and reports."])
            .WithCategory(S["AI analytics"])
            .Selectable();
        services.RequireAIToolPermission(QueryChatSessionMetricsTool.TheName, AIPermissions.ViewChatAnalytics);
    }
}
