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
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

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
        services.AddScoped<IAIFilterEditor, Editors.AIFilterEditor>();

        services.AddCoreAITool<ListTimeZoneTool>(ListTimeZoneTool.TheName)
            .WithTitle(S["List System Time Zones"])
            .WithDescription(S["Retrieves a list of the available time zones in the system."])
            .WithCategory(S["System"])
            .Selectable();

        services.AddCoreAITool<ListAIProfilesTool>(ListAIProfilesTool.TheName)
            .WithTitle(S["List AI Profiles"])
            .WithDescription(S["Lists AI profiles with optional filters for type, analytics, data extraction, and post-session processing."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<ViewAIProfileTool>(ViewAIProfileTool.TheName)
            .WithTitle(S["View AI Profile"])
            .WithDescription(S["Retrieves detailed configuration for a specific AI profile by ID or name."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<ListAIConversationsTool>(ListAIConversationsTool.TheName)
            .WithTitle(S["List AI Conversations"])
            .WithDescription(S["Lists AI conversations on every channel, newest first, with optional filters."])
            .WithCategory(S["AI Conversations"])
            .Selectable();

        services.AddCoreAITool<ViewAIConversationTool>(ViewAIConversationTool.TheName)
            .WithTitle(S["View AI Conversation"])
            .WithDescription(S["Reads an AI conversation's transcript, variables, extracted fields, analysis, evaluations and flow."])
            .WithCategory(S["AI Conversations"])
            .Selectable();

        services.AddCoreAITool<GetAIContactMemoryTool>(GetAIContactMemoryTool.TheName)
            .WithTitle(S["Get AI Contact Memory"])
            .WithDescription(S["Reads what the AI remembers about a contact."])
            .WithCategory(S["AI Conversations"])
            .Selectable();

        services.AddCoreAITool<SetAIContactMemoryTool>(SetAIContactMemoryTool.TheName)
            .WithTitle(S["Set AI Contact Memory"])
            .WithDescription(S["Replaces the note the AI keeps about a contact across conversations, or clears it with an empty text. Needs the permission to manage AI profiles."])
            .WithCategory(S["AI Conversations"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ReanalyzeAIConversationTool>(ReanalyzeAIConversationTool.TheName)
            .WithTitle(S["Reanalyze AI Conversation"])
            .WithDescription(S["Runs the profile's post-session analysis (tasks and conversion goals) on a conversation again and returns the new results. It makes paid model calls."])
            .WithCategory(S["AI Conversations"])
            .AsWrite()
            .Selectable();

        services.AddCoreAITool<EvaluateAIConversationTool>(EvaluateAIConversationTool.TheName)
            .WithTitle(S["Evaluate AI Conversation"])
            .WithDescription(S["Scores a conversation against criteria with the utility model and saves the evaluation: score, pass or fail, criteria met and issues. It makes a paid model call."])
            .WithCategory(S["AI Quality"])
            .AsWrite()
            .Selectable();

        services.AddCoreAITool<SimulateAIConversationTool>(SimulateAIConversationTool.TheName)
            .WithTitle(S["Simulate AI Conversation"])
            .WithDescription(S["Runs a test conversation where a model plays the customer from a scenario and the profile answers with its tools on, then judges it against criteria. The profile's tools really run, so a simulation can send e-mails or change records. testAIProfile turns tools off instead."])
            .WithCategory(S["AI Quality"])
            .AsExternal()
            .RequireApproval()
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
            .WithTitle(S["Apply Site Configuration"])
            .WithDescription(S["Applies site settings from a recipe of Settings steps only; any other step is refused."])
            .WithCategory(S["Recipes"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<GetRecipeJsonSchemaTool>(GetRecipeJsonSchemaTool.TheName)
            .WithTitle(S["Get Orchard Core Recipe JSON Schema"])
            .WithDescription(S["Returns a JSON Schema definition for Orchard Core recipes or a specific recipe step. Call this immediately before importOrchardCoreRecipe whenever that tool is available, then build the recipe JSON to match the schema."])
            .WithCategory(S["Recipes"])
            .Selectable();

        services.AddCoreAITool<ListRecipeStepsAndSchemasTool>(ListRecipeStepsAndSchemasTool.TheName)
            .WithTitle(S["List Orchard Core Recipe Steps and Schemas"])
            .WithDescription(S["Lists all available Orchard Core recipe steps and returns their JSON schema definitions."])
            .WithCategory(S["Recipes"])
            .Selectable();

        services.AddCoreAITool<ImportOrchardTool>(ImportOrchardTool.TheName)
            .WithTitle(S["Import Orchard Core Recipe"])
            .WithDescription(S["Enables AI agents to import and run Orchard Core recipes within your site. Before calling this tool, call getOrchardCoreRecipeJsonSchema first whenever it is available, then build the recipe JSON to match that schema exactly."])
            .WithCategory(S["Recipes"])
            .WithDependency(GetRecipeJsonSchemaTool.TheName)
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<ListNonStartupRecipesTool>(ListNonStartupRecipesTool.TheName)
            .WithTitle(S["List Non-Startup Recipes"])
            .WithDescription(S["Retrieves all available Orchard Core recipes that are not executed during startup."])
            .WithCategory(S["Recipes"])
            .Selectable();

        services.AddCoreAITool<ExecuteStartupRecipesTool>(ExecuteStartupRecipesTool.TheName)
            .WithTitle(S["Run Non-Startup Recipes"])
            .WithDescription(S["Executes Orchard Core recipes that are not configured to run at application startup."])
            .WithCategory(S["Recipes"])
            .AsSecurity()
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
            .WithTitle(S["List Startup Recipes"])
            .WithDescription(S["Retrieves a list of Orchard Core recipes configured to run at application startup."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<CreateTenantTool>(CreateTenantTool.TheName)
            .WithTitle(S["Create Tenant"])
            .WithDescription(S["Creates a new tenant in the Orchard Core application."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<GetTenantTool>(GetTenantTool.TheName)
            .WithTitle(S["Get Tenant Information"])
            .WithDescription(S["Retrieves detailed information about a specific tenant."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<ListTenantTool>(ListTenantTool.TheName)
            .WithTitle(S["List All Tenants"])
            .WithDescription(S["Returns information about all tenants in the system."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<EnableTenantTool>(EnableTenantTool.TheName)
            .WithTitle(S["Enable Tenant"])
            .WithDescription(S["Enables a tenant that is currently disabled."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<DisableTenantTool>(DisableTenantTool.TheName)
            .WithTitle(S["Disable Tenant"])
            .WithDescription(S["Disables a tenant that is currently active."])
            .WithCategory(S["Tenants Management"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<RemoveTenantTool>(RemoveTenantTool.TheName)
            .WithTitle(S["Remove Tenant"])
            .WithDescription(S["Removes an existing tenant that can be safely deleted."])
            .WithCategory(S["Tenants Management"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ReloadTenantTool>(ReloadTenantTool.TheName)
            .WithTitle(S["Reload Tenant"])
            .WithDescription(S["Reloads the configuration and state of an existing tenant."])
            .WithCategory(S["Tenants Management"])
            .Selectable();

        services.AddCoreAITool<SetupTenantTool>(SetupTenantTool.TheName)
            .WithTitle(S["Setup Tenant"])
            .WithDescription(S["Sets up new tenants."])
            .WithCategory(S["Tenants Management"])
            .AsSecurity()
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
            .WithTitle(S["Search Content Items"])
            .WithDescription(S["Provides a way to search for content items."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<GetSampleContentItemForContentTypeTool>(GetSampleContentItemForContentTypeTool.TheName)
            .WithTitle(S["Generate Content Item Sample"])
            .WithDescription(S["Generates a structured sample content item for a specified content type. Before calling createOrUpdateContentItem, call getContentItemSchema first whenever it is available to inspect the exact schema contract. If the sample contains nested or contained content items, include them in the parent payload when calling createOrUpdateContentItem instead of creating them separately."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<PublishContentTool>(PublishContentTool.TheName)
            .WithTitle(S["Publish Content Item"])
            .WithDescription(S["Publishes a draft or previously unpublished content item."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<UnpublishContentTool>(UnpublishContentTool.TheName)
            .WithTitle(S["Unpublish Content Item"])
            .WithDescription(S["Unpublishes a currently published content item."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<GetContentTool>(GetContentTool.TheName)
            .WithTitle(S["Retrieve Content Item"])
            .WithDescription(S["Retrieves a specific content item by its ID or type."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<DeleteContentTool>(DeleteContentTool.TheName)
            .WithTitle(S["Delete Content Item"])
            .WithDescription(S["Deletes a content item from the system."])
            .WithCategory(S["Content Management"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<CloneContentTool>(CloneContentTool.TheName)
            .WithTitle(S["Clone Content Item"])
            .WithDescription(S["Creates a duplicate of an existing content item."])
            .WithCategory(S["Content Management"])
            .Selectable();

        services.AddCoreAITool<CreateOrUpdateContentTool>(CreateOrUpdateContentTool.TheName)
            .WithTitle(S["Create or Update Content Item"])
            .WithDescription(S["Creates a new content item or updates an existing one. Before calling this tool, call getContentItemSchema first whenever it is available and request the parent content type plus any nested content types you plan to include. Call this tool once for the top-level content item and include any nested or contained content items in the same payload instead of calling it separately for each nested item."])
            .WithCategory(S["Content Management"])
            .WithDependency(GetContentItemSchemaTool.TheName)
            .Selectable();

        services.AddCoreAITool<GetContentItemLinkTool>(GetContentItemLinkTool.TheName)
            .WithTitle(S["Retrieve a Link for a Content Item"])
            .WithDescription(S["Retrieves a link for a content item."])
            .WithCategory(S["Content Management"])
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
            .WithTitle(S["Get Content Item Schema"])
            .WithDescription(S["Returns the current content-item JSON schema for one or more Orchard Core content types. Call this immediately before createOrUpdateContentItem whenever that tool is available so the payload follows the exact schema contract for the parent content type and any nested content types."])
            .WithCategory(S["Content Management"]);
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
            .WithTitle(S["Get Content Type Definitions"])
            .WithDescription(S["Retrieves the definitions of all available content types."])
            .WithCategory(S["Content Definitions"])
            .Selectable();

        services.AddCoreAITool<GetContentPartDefinitionsTool>(GetContentPartDefinitionsTool.TheName)
            .WithTitle(S["Get Content Part Definitions"])
            .WithDescription(S["Retrieves the definitions of all available content parts."])
            .WithCategory(S["Content Definitions"])
            .Selectable();

        services.AddCoreAITool<ListContentTypesDefinitionsTool>(ListContentTypesDefinitionsTool.TheName)
            .WithTitle(S["List Available Content Types Definitions"])
            .WithDescription(S["Provides a list of available content types definitions."])
            .WithCategory(S["Content Definitions"])
            .Selectable();

        services.AddCoreAITool<ListContentPartsDefinitionsTool>(ListContentPartsDefinitionsTool.TheName)
            .WithTitle(S["List Available Content Parts Definitions"])
            .WithDescription(S["Provides a list of available content parts definitions."])
            .WithCategory(S["Content Definitions"])
            .Selectable();

        services.AddCoreAITool<ListContentFieldsTool>(ListContentFieldsTool.TheName)
            .WithTitle(S["List Available Content Fields"])
            .WithDescription(S["Provides a list of available content fields."])
            .WithCategory(S["Content Definitions"])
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
            .WithTitle(S["Remove Content Type Definitions"])
            .WithDescription(S["Removes the content type definition."])
            .WithCategory(S["Content Definitions"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RemoveContentPartDefinitionsTool>(RemoveContentPartDefinitionsTool.TheName)
            .WithTitle(S["Remove Content Part Definitions"])
            .WithDescription(S["Removes the content part definition."])
            .WithCategory(S["Content Definitions"])
            .AsDestructive()
            .Selectable();

        // Recipe import gate (review of PR 1334, H1): the recipe can hold any step, so it asks for approval as
        // importOrchardCoreRecipe does.
        services.AddCoreAITool<CreateOrUpdateContentTypeDefinitionsTool>(CreateOrUpdateContentTypeDefinitionsTool.TheName)
            .WithTitle(S["Create or Update Content Type Definition"])
            .WithDescription(S["Creates a new content type definition or updates an existing one."])
            .WithCategory(S["Content Definitions"])
            .AsSecurity()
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
            .WithTitle(S["Disable Site Feature"])
            .WithDescription(S["Disables site features, on this tenant or, from the default tenant, on another tenant."])
            .WithCategory(S["Features Management"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<EnableFeatureTool>(EnableFeatureTool.TheName)
            .WithTitle(S["Enable Site Feature"])
            .WithDescription(S["Enables site features, on this tenant or, from the default tenant, on another tenant."])
            .WithCategory(S["Features Management"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<FeaturesSearchTool>(FeaturesSearchTool.TheName)
            .WithTitle(S["Search for Site Feature"])
            .WithDescription(S["Search available features for a match."])
            .WithCategory(S["Features Management"])
            .Selectable();

        services.AddCoreAITool<ListFeaturesTool>(ListFeaturesTool.TheName)
            .WithTitle(S["List Site Features"])
            .WithDescription(S["Retrieves the available site features with which are enabled, on this tenant or, from the default tenant, on another tenant."])
            .WithCategory(S["Features Management"])
            .Selectable();

        services.AddCoreAITool<GetFeatureTool>(GetFeatureTool.TheName)
            .WithTitle(S["Get Site Features"])
            .WithDescription(S["Retrieves info about a feature."])
            .WithCategory(S["Features Management"])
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
            .WithTitle(S["Send User Notification"])
            .WithDescription(S["Sends a notification message to a user."])
            .WithCategory(S["Communications"])
            .Selectable();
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
            .WithTitle(S["Send Emails"])
            .WithDescription(S["Sends one email to one person, using the configured email provider. A newsletter or mail to a mailing list or segment is never sent this way: it goes through sendMarketingCampaign or sendMessagingBroadcast."])
            .WithCategory(S["Communications"])
            .AsExternal()
            .Selectable();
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
            .WithTitle(S["Get User Info"])
            .WithDescription(S["Gets information about a user."])
            .WithCategory(S["Users Management"])
            .Selectable();

        services.AddCoreAITool<SearchForUsersTool>(SearchForUsersTool.TheName)
            .WithTitle(S["Search Users"])
            .WithDescription(S["Search the system for users."])
            .WithCategory(S["Users Management"])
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
            .WithTitle(S["Get Role Info"])
            .WithDescription(S["Gets information about a role."])
            .WithCategory(S["Roles Management"])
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
            .WithTitle(S["Get Workflow Type Info"])
            .WithDescription(S["Gets information about a workflow type."])
            .WithCategory(S["Workflow Management"])
            .Selectable();

        services.AddCoreAITool<ListWorkflowTypesTool>(ListWorkflowTypesTool.TheName)
            .WithTitle(S["List Workflow Type"])
            .WithDescription(S["List information about a workflow types."])
            .WithCategory(S["Workflow Management"])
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
            .WithTitle(S["Create Workflows"])
            .WithDescription(S["Create or update information a workflow."])
            .WithCategory(S["Workflow Management"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<ListWorkflowActivitiesTool>(ListWorkflowActivitiesTool.TheName)
            .WithTitle(S["List Workflow Activities"])
            .WithDescription(S["List all available tasks and activities a workflow."])
            .WithCategory(S["Workflow Management"])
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
            .WithTitle(S["Query Chat Session Metrics"])
            .WithDescription(S["Queries aggregated chat session analytics metrics with optional date range and profile filters. Returns statistics for generating charts and reports."])
            .WithCategory(S["AI Analytics"])
            .Selectable();
    }
}
