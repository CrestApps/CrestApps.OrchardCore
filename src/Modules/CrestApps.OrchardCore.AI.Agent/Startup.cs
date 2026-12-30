using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Analytics;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Agent.ContentTypes.Access;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Roles;
using CrestApps.OrchardCore.AI.Agent.Services;
using CrestApps.OrchardCore.AI.Agent.System;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Agent.Workflows.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Contents;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Roles;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Workflows;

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
            .AsRead()
            .AnonymousSafe()
            .Selectable();

        services.AddCoreAITool<ListAIProfilesTool>(ListAIProfilesTool.TheName)
            .WithTitle(S["List AI profiles"])
            .WithDescription(S["Lists AI profiles with optional filters for type, analytics, data extraction, and post-session processing."])
            .WithCategory(S["AI profiles"])
            .AsRead()
            .RequirePermission(AIPermissions.ManageAIProfiles)
            .Selectable();

        services.AddCoreAITool<ViewAIProfileTool>(ViewAIProfileTool.TheName)
            .WithTitle(S["View AI profile"])
            .WithDescription(S["Retrieves detailed configuration for a specific AI profile by ID or name."])
            .WithCategory(S["AI profiles"])
            .AsRead()
            .RequirePermission(AIPermissions.ManageAIProfiles)
            .Selectable();

        services.AddCoreAITool<ListAIConversationsTool>(ListAIConversationsTool.TheName)
            .WithTitle(S["List AI conversations"])
            .WithDescription(S["Lists AI conversations on every channel, newest first, with optional filters."])
            .WithCategory(S["AI conversations"])
            .AsRead()
            .RequirePermission(AIPermissions.ManageAIProfiles)
            .Selectable();

        services.AddCoreAITool<ViewAIConversationTool>(ViewAIConversationTool.TheName)
            .WithTitle(S["View AI conversation"])
            .WithDescription(S["Reads an AI conversation's transcript, variables, extracted fields, analysis, evaluations and flow."])
            .WithCategory(S["AI conversations"])
            .AsRead()
            .RequirePermission(AIPermissions.ManageAIProfiles)
            .Selectable();

        services.AddCoreAITool<GetAIContactMemoryTool>(GetAIContactMemoryTool.TheName)
            .WithTitle(S["Get AI contact memory"])
            .WithDescription(S["Reads what the AI remembers about a contact."])
            .WithCategory(S["AI conversations"])
            .AsRead()
            .RequirePermission(AIPermissions.ManageAIProfiles)
            .Selectable();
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
            .RequirePermission(DeploymentPermissions.Import)
            .Selectable();

        services.AddCoreAITool<GetRecipeJsonSchemaTool>(GetRecipeJsonSchemaTool.TheName)
            .WithTitle(S["Get Orchard Core recipe JSON schema"])
            .WithDescription(S["Returns a JSON Schema definition for Orchard Core recipes or a specific recipe step. Call this immediately before importOrchardCoreRecipe whenever that tool is available, then build the recipe JSON to match the schema."])
            .WithCategory(S["Recipes"])
            .AsRead()
            .RequirePermission(DeploymentPermissions.Import)
            .Selectable();

        services.AddCoreAITool<ListRecipeStepsAndSchemasTool>(ListRecipeStepsAndSchemasTool.TheName)
            .WithTitle(S["List Orchard Core recipe steps and schemas"])
            .WithDescription(S["Lists all available Orchard Core recipe steps and returns their JSON schema definitions."])
            .WithCategory(S["Recipes"])
            .AsRead()
            .RequirePermission(DeploymentPermissions.Import)
            .Selectable();

        services.AddCoreAITool<ImportOrchardTool>(ImportOrchardTool.TheName)
            .WithTitle(S["Import Orchard Core recipe"])
            .WithDescription(S["Enables AI agents to import and run Orchard Core recipes within your site. Before calling this tool, call getOrchardCoreRecipeJsonSchema first whenever it is available, then build the recipe JSON to match that schema exactly."])
            .WithCategory(S["Recipes"])
            .WithDependency(GetRecipeJsonSchemaTool.TheName)
            .AsSecurity()
            .RequirePermission(DeploymentPermissions.Import)
            .Selectable();

        services.AddCoreAITool<ListNonStartupRecipesTool>(ListNonStartupRecipesTool.TheName)
            .WithTitle(S["List non-startup recipes"])
            .WithDescription(S["Retrieves all available Orchard Core recipes that are not executed during startup."])
            .WithCategory(S["Recipes"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageRecipes)
            .Selectable();

        services.AddCoreAITool<ExecuteStartupRecipesTool>(ExecuteStartupRecipesTool.TheName)
            .WithTitle(S["Run non-startup recipes"])
            .WithDescription(S["Executes Orchard Core recipes that are not configured to run at application startup."])
            .WithCategory(S["Recipes"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageRecipes)
            .Selectable();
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
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<CreateTenantTool>(CreateTenantTool.TheName)
            .WithTitle(S["Create tenant"])
            .WithDescription(S["Creates a new tenant in the Orchard Core application."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<GetTenantTool>(GetTenantTool.TheName)
            .WithTitle(S["Get tenant information"])
            .WithDescription(S["Retrieves detailed information about a specific tenant."])
            .WithCategory(S["Tenants management"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<ListTenantTool>(ListTenantTool.TheName)
            .WithTitle(S["List all tenants"])
            .WithDescription(S["Returns information about all tenants in the system."])
            .WithCategory(S["Tenants management"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<EnableTenantTool>(EnableTenantTool.TheName)
            .WithTitle(S["Enable tenant"])
            .WithDescription(S["Enables a tenant that is currently disabled."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<DisableTenantTool>(DisableTenantTool.TheName)
            .WithTitle(S["Disable tenant"])
            .WithDescription(S["Disables a tenant that is currently active."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<RemoveTenantTool>(RemoveTenantTool.TheName)
            .WithTitle(S["Remove tenant"])
            .WithDescription(S["Removes an existing tenant that can be safely deleted."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<ReloadTenantTool>(ReloadTenantTool.TheName)
            .WithTitle(S["Reload tenant"])
            .WithDescription(S["Reloads the configuration and state of an existing tenant."])
            .WithCategory(S["Tenants management"])
            .AsWrite()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();

        services.AddCoreAITool<SetupTenantTool>(SetupTenantTool.TheName)
            .WithTitle(S["Setup tenant"])
            .WithDescription(S["Sets up new tenants."])
            .WithCategory(S["Tenants management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageTenants)
            .Selectable();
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
            .AsRead()
            .RequirePermission(CommonPermissions.EditContent)
            .Selectable();

        services.AddCoreAITool<GetSampleContentItemForContentTypeTool>(GetSampleContentItemForContentTypeTool.TheName)
            .WithTitle(S["Generate content item sample"])
            .WithDescription(S["Generates a structured sample content item for a specified content type. Before calling createOrUpdateContentItem, call getContentItemSchema first whenever it is available to inspect the exact schema contract. If the sample contains nested or contained content items, include them in the parent payload when calling createOrUpdateContentItem instead of creating them separately."])
            .WithCategory(S["Content management"])
            .AsRead()
            .RequirePolicy<EditContentTypeItemsPolicy>()
            .Selectable();

        services.AddCoreAITool<PublishContentTool>(PublishContentTool.TheName)
            .WithTitle(S["Publish content item"])
            .WithDescription(S["Publishes a draft or previously unpublished content item."])
            .WithCategory(S["Content management"])
            .AsWrite()
            .RequirePolicy<PublishContentItemDraftPolicy>()
            .Selectable();
        services.Configure<AIToolApprovalOptions>(options => options.AskFirst(PublishContentTool.TheName));

        services.AddCoreAITool<UnpublishContentTool>(UnpublishContentTool.TheName)
            .WithTitle(S["Unpublish content item"])
            .WithDescription(S["Unpublishes a currently published content item."])
            .WithCategory(S["Content management"])
            .AsWrite()
            .RequirePolicy<PublishContentItemPolicy>()
            .Selectable();
        services.Configure<AIToolApprovalOptions>(options => options.AskFirst(UnpublishContentTool.TheName));

        services.AddCoreAITool<GetContentTool>(GetContentTool.TheName)
            .WithTitle(S["Retrieve content item"])
            .WithDescription(S["Retrieves a specific content item by its ID or type."])
            .WithCategory(S["Content management"])
            .AsRead()
            .RequirePolicy<ViewPublishedContentItemPolicy>()
            .Selectable();

        services.AddCoreAITool<DeleteContentTool>(DeleteContentTool.TheName)
            .WithTitle(S["Delete content item"])
            .WithDescription(S["Deletes a content item from the system."])
            .WithCategory(S["Content management"])
            .AsDestructive()
            .RequirePolicy<DeleteContentItemPolicy>()
            .Selectable();

        services.AddCoreAITool<CloneContentTool>(CloneContentTool.TheName)
            .WithTitle(S["Clone content item"])
            .WithDescription(S["Creates a duplicate of an existing content item."])
            .WithCategory(S["Content management"])
            .AsWrite()
            .RequirePolicy<CloneContentItemPolicy>()
            .Selectable();

        services.AddCoreAITool<CreateOrUpdateContentTool>(CreateOrUpdateContentTool.TheName)
            .WithTitle(S["Create or update content item"])
            .WithDescription(S["Creates a new content item or updates an existing one. Before calling this tool, call getContentItemSchema first whenever it is available and request the parent content type plus any nested content types you plan to include. Call this tool once for the top-level content item and include any nested or contained content items in the same payload instead of calling it separately for each nested item."])
            .WithCategory(S["Content management"])
            .WithDependency(GetContentItemSchemaTool.TheName)
            .AsWrite()
            .RequirePolicy<SaveContentItemPolicy>()
            .Selectable();
        services.Configure<AIToolApprovalOptions>(options => options.AskFirst(CreateOrUpdateContentTool.TheName));

        services.AddCoreAITool<GetContentItemLinkTool>(GetContentItemLinkTool.TheName)
            .WithTitle(S["Retrieve a link for a content item"])
            .WithDescription(S["Retrieves a link for a content item."])
            .WithCategory(S["Content management"])
            .AsRead()
            .RequirePermission(CommonPermissions.ViewContent)
            .Selectable();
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
            .WithCategory(S["Content management"])
            .AsRead()
            .RequirePolicy<EditContentTypeItemsPolicy>();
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
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewContentTypes)
            .Selectable();

        services.AddCoreAITool<GetContentPartDefinitionsTool>(GetContentPartDefinitionsTool.TheName)
            .WithTitle(S["Get content part definitions"])
            .WithDescription(S["Retrieves the definitions of all available content parts."])
            .WithCategory(S["Content definitions"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewContentTypes)
            .Selectable();

        services.AddCoreAITool<ListContentTypesDefinitionsTool>(ListContentTypesDefinitionsTool.TheName)
            .WithTitle(S["List available content types definitions"])
            .WithDescription(S["Provides a list of available content types definitions."])
            .WithCategory(S["Content definitions"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewContentTypes)
            .Selectable();

        services.AddCoreAITool<ListContentPartsDefinitionsTool>(ListContentPartsDefinitionsTool.TheName)
            .WithTitle(S["List available content parts definitions"])
            .WithDescription(S["Provides a list of available content parts definitions."])
            .WithCategory(S["Content definitions"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewContentTypes)
            .Selectable();

        services.AddCoreAITool<ListContentFieldsTool>(ListContentFieldsTool.TheName)
            .WithTitle(S["List available content fields"])
            .WithDescription(S["Provides a list of available content fields."])
            .WithCategory(S["Content definitions"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewContentTypes)
            .Selectable();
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
            .RequirePermission(OrchardCorePermissions.EditContentTypes)
            .Selectable();

        services.AddCoreAITool<RemoveContentPartDefinitionsTool>(RemoveContentPartDefinitionsTool.TheName)
            .WithTitle(S["Remove content part definitions"])
            .WithDescription(S["Removes the content part definition."])
            .WithCategory(S["Content definitions"])
            .AsDestructive()
            .RequirePermission(OrchardCorePermissions.EditContentTypes)
            .Selectable();

        // Recipe import gate (review of PR 1334, H1): the recipe can hold any step, so it asks for approval as
        // importOrchardCoreRecipe does.
        services.AddCoreAITool<CreateOrUpdateContentTypeDefinitionsTool>(CreateOrUpdateContentTypeDefinitionsTool.TheName)
            .WithTitle(S["Create or update content type definition"])
            .WithDescription(S["Creates a new content type definition or updates an existing one."])
            .WithCategory(S["Content definitions"])
            .AsSecurity()
            .RequirePolicy<ImportContentTypeDefinitionsPolicy>()
            .Selectable();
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
            .RequirePermission(OrchardCorePermissions.ManageFeatures)
            .Selectable();

        services.Initialize(SharedDocumentIds.ShareAsync);

        services.AddCoreAITool<EnableFeatureTool>(EnableFeatureTool.TheName)
            .WithTitle(S["Enable site feature"])
            .WithDescription(S["Enable site features."])
            .WithCategory(S["Features management"])
            .AsSecurity()
            .RequirePermission(OrchardCorePermissions.ManageFeatures)
            .Selectable();

        services.AddCoreAITool<FeaturesSearchTool>(FeaturesSearchTool.TheName)
            .WithTitle(S["Search for site feature"])
            .WithDescription(S["Search available features for a match."])
            .WithCategory(S["Features management"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageFeatures)
            .Selectable();

        services.AddCoreAITool<ListFeaturesTool>(ListFeaturesTool.TheName)
            .WithTitle(S["List site features"])
            .WithDescription(S["Retrieves available site features."])
            .WithCategory(S["Features management"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageFeatures)
            .Selectable();

        services.AddCoreAITool<GetFeatureTool>(GetFeatureTool.TheName)
            .WithTitle(S["Get site features"])
            .WithDescription(S["Retrieves info about a feature."])
            .WithCategory(S["Features management"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ManageFeatures)
            .Selectable();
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
            .AsExternal()
            .RequirePermission(CommunicationToolPermissions.SendNotifications)
            .Selectable();

        services.AddPermissionProvider<SendNotificationToolPermissionProvider>();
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
        // The policy decides whom a call may send to (ConversationRecipientRule) before a person is asked to approve it: the
        // permission sends anywhere, anyone else only to the customer of an e-mail conversation. No channel opens an e-mail
        // conversation yet, so without the permission the tool is not offered today.
        services.AddCoreAITool<SendEmailTool>(SendEmailTool.TheName)
            .WithTitle(S["Send emails"])
            .WithDescription(S["Sends an email using the configured email provider."])
            .WithCategory(S["Communications"])
            .AsExternal()
            .RequirePolicy<SendEmailPolicy>()
            .Selectable();

        services.AddPermissionProvider<SendEmailToolPermissionProvider>();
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
        // Anyone may call it, visitors on a phone call or a text conversation included, and the tool checks whom it may send to
        // itself (ConversationRecipientRule): the permission sends anywhere, anyone else only to the customer of the
        // conversation, at the number the channel reports. The rule stays in the tool: the decision
        // hands the tool the only address it may use, which an offer, made before there is a recipient, can't know. The tool is External, so it
        // asks for approval, except where it can only write back to the customer of the call or text conversation: nobody is there to ask.
        services.AddCoreAITool<SendSmsTool>(SendSmsTool.TheName)
            .WithTitle(S["Send SMS message"])
            .WithDescription(S["Sends a SMS message to a user."])
            .WithCategory(S["Communications"])
            .AsExternal()
            .AnonymousSafe()
            .Selectable();

        services.Configure<AIToolApprovalOptions>(options => options.RunWithoutAskingWhen(SendSmsTool.TheName, SendSmsRecipientRule.Instance.SendsOnlyToCustomerAsync));

        services.AddPermissionProvider<SendSmsToolPermissionProvider>();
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
            .AsRead()
            .RequirePermission(UsersPermissions.ViewUsers)
            .Selectable();

        services.AddCoreAITool<SearchForUsersTool>(SearchForUsersTool.TheName)
            .WithTitle(S["Search users"])
            .WithDescription(S["Search the system for users."])
            .WithCategory(S["Users management"])
            .AsRead()
            .RequirePermission(UsersPermissions.ManageUsers)
            .Selectable();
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
            .AsRead()
            .RequirePermission(RolesPermissions.ViewRoles)
            .Selectable();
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
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<ListWorkflowTypesTool>(ListWorkflowTypesTool.TheName)
            .WithTitle(S["List workflow type"])
            .WithDescription(S["List information about a workflow types."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();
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
            .RequirePolicy<ImportWorkflowPolicy>()
            .Selectable();

        services.AddCoreAITool<ListWorkflowActivitiesTool>(ListWorkflowActivitiesTool.TheName)
            .WithTitle(S["List workflow activities"])
            .WithDescription(S["List all available tasks and activities a workflow."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();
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
            .AsRead()
            .RequirePermission(AIModulePermissions.ViewChatAnalytics)
            .Selectable();
    }
}

/// <summary>
/// Registers the theme design tools, which design the front-end and admin themes in the signed-in user's theme draft,
/// when the Theme Designer feature is on.
/// </summary>
[RequireFeatures(ThemeDesignerConstants.Features.ThemeDesigner)]
public sealed class ThemeDesignToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeDesignToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeDesignToolsStartup(IStringLocalizer<ThemeDesignToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetThemeDesignOverviewTool>(GetThemeDesignOverviewTool.TheName)
            .WithTitle(S["Get theme design overview"])
            .WithDescription(S["Returns the active themes, what the user may change, the appearance profiles and how templates and site resources work."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<CreateThemeProfileTool>(CreateThemeProfileTool.TheName)
            .WithTitle(S["Create profile"])
            .WithDescription(S["Creates an appearance profile, empty or as a copy of another one, and works on it."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<ListStarterDesignsTool>(ListStarterDesignsTool.TheName)
            .WithTitle(S["List starter designs"])
            .WithDescription(S["Lists the ready-made designs of a whole site, the colors, fonts and texts each takes, and the content the home page can show."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<ApplyStarterDesignTool>(ApplyStarterDesignTool.TheName)
            .WithTitle(S["Apply starter design"])
            .WithDescription(S["Makes the templates and the stylesheet of an appearance profile from a ready-made design, with the site's colors, fonts, texts and content."])
            .WithCategory(S["Theme design"])

            // It adds templates, as saving one does. The values are data, but a person decides about a new look once.
            .AsSecurity()
            .RequirePolicy<ApplyStarterDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<SelectThemeProfileTool>(SelectThemeProfileTool.TheName)
            .WithTitle(S["Work on profile"])
            .WithDescription(S["Makes an appearance profile the one the other tools change, and previews it."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<ListThemeShapesTool>(ListThemeShapesTool.TheName)
            .WithTitle(S["List theme shapes"])
            .WithDescription(S["Lists the shapes the active front-end or admin theme renders, which templates can replace."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<GetThemeShapeSourceTool>(GetThemeShapeSourceTool.TheName)
            .WithTitle(S["Get theme shape source"])
            .WithDescription(S["Reads the template the active theme renders a shape with."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<ListShapeTemplatesTool>(ListShapeTemplatesTool.TheName)
            .WithTitle(S["List shape templates"])
            .WithDescription(S["Lists the front-end or admin templates of the profile the user works on and of the site."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<GetShapeTemplateTool>(GetShapeTemplateTool.TheName)
            .WithTitle(S["Get shape template"])
            .WithDescription(S["Reads a template as the profile the user works on and the site have it."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<SaveShapeTemplateTool>(SaveShapeTemplateTool.TheName)
            .WithTitle(S["Save shape template"])
            .WithDescription(S["Adds or changes a Liquid template in the profile the user works on, after checking it parses."])
            .WithCategory(S["Theme design"])

            // The designer's own pages render the profile, so a template is code that runs as them: a person approves it.
            .AsSecurity()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<RemoveShapeTemplateTool>(RemoveShapeTemplateTool.TheName)
            .WithTitle(S["Remove shape template"])
            .WithDescription(S["Takes a template out of the profile the user works on."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<ListSiteResourcesTool>(ListSiteResourcesTool.TheName)
            .WithTitle(S["List site resources"])
            .WithDescription(S["Lists the stylesheets and scripts of the profile the user works on and of the site."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<GetSiteResourceTool>(GetSiteResourceTool.TheName)
            .WithTitle(S["Get site resource"])
            .WithDescription(S["Reads a stylesheet or script as the profile the user works on and the site have it."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<SaveSiteResourceTool>(SaveSiteResourceTool.TheName)
            .WithTitle(S["Save site resource"])
            .WithDescription(S["Adds or changes a stylesheet or script in the profile the user works on, minified."])
            .WithCategory(S["Theme design"])

            // A script in the profile runs in the designer's browser, on the admin too: a person approves it.
            .AsSecurity()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<RemoveSiteResourceTool>(RemoveSiteResourceTool.TheName)
            .WithTitle(S["Remove site resource"])
            .WithDescription(S["Takes a stylesheet or script out of the profile the user works on."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<PreviewThemePageTool>(PreviewThemePageTool.TheName)
            .WithTitle(S["Preview page with profile"])
            .WithDescription(S["Renders a page as the user sees it, with the profile they preview: status, errors, stylesheets, scripts, and markup that shows which template drew each part."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<FindPageTemplatesTool>(FindPageTemplatesTool.TheName)
            .WithTitle(S["Find page templates"])
            .WithDescription(S["Finds which templates drew a part of a page, by its text or markup, with the name a template must take to replace each."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<RevertThemeDesignChangeTool>(RevertThemeDesignChangeTool.TheName)
            .WithTitle(S["Undo profile change"])
            .WithDescription(S["Takes one item of the profile the user works on back to how it was last published."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<SetThemeDesignPreviewTool>(SetThemeDesignPreviewTool.TheName)
            .WithTitle(S["Preview profile"])
            .WithDescription(S["Turns on or off whether the user sees the profile they work on while browsing."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<PublishThemeDesignTool>(PublishThemeDesignTool.TheName)
            .WithTitle(S["Publish profile"])
            .WithDescription(S["Publishes an appearance profile as a whole: everyone sees the site with it."])
            .WithCategory(S["Theme design"])
            .AsSecurity()
            .RequirePolicy<DesignThemePolicy>()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<DiscardThemeDesignTool>(DiscardThemeDesignTool.TheName)
            .WithTitle(S["Discard profile changes"])
            .WithDescription(S["Takes a profile back to how it was last published, or deletes it when it never was."])
            .WithCategory(S["Theme design"])
            .AsDestructive()
            .RequirePolicy<DesignThemePolicy>()
            .RequireApproval()
            .Selectable();
    }
}
