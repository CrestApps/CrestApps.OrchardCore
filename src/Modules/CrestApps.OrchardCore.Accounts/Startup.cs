using CrestApps.OrchardCore.Accounts.Core.Indexes;
using CrestApps.OrchardCore.Accounts.Core.Services;
using CrestApps.OrchardCore.Accounts.Deployments;
using CrestApps.OrchardCore.Accounts.Drivers;
using CrestApps.OrchardCore.Accounts.Endpoints;
using CrestApps.OrchardCore.Accounts.Handlers;
using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Migrations;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Navigation;
using CrestApps.OrchardCore.Accounts.Recipes;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.Workflows;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.PageSections;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentTypes.Events;
using OrchardCore.Contents;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Recipes;
using OrchardCore.Recipes.Services;
using OrchardCore.Security.Permissions;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Registers the account part, the <c>Account</c> type, the account picker and search, and the account lists.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountPart>()
            .AddHandler<AccountPartHandler>();

        services.AddScoped<IAccountContentTypeProvider, AccountContentTypeProvider>();

        // Accounts are parties: pickers and lists in any module (asset owners, work orders) find and name them.
        services.AddPartySource<AccountPartySource>(PartyKinds.Account, LocalizationSource.Create<Startup>("Account"), CommonPermissions.ListContent);

        // An account is billed under its name at its billing location; modules that keep more about it add their own
        // billing profile source after this one.
        services.AddPartyBillingProfileSource<AccountBillingProfileSource>();
        services.AddScoped<AccountListSynchronizer>();
        services.AddScoped<IContentDefinitionEventHandler, AccountsContentDefinitionEventHandler>();
        services.AddScoped<IContentDisplayDriver, AccountPickerDisplayDriver>();
        services.AddDataMigration<AccountMigrations>();
        services.AddNavigationProvider<AccountsAdminMenu>();
        services.AddShapeTableProvider<AccountPageShapeTableProvider>();
        AddAccountPageSections(services);

        // Account health: the modules that own the data give signals; the score and the child accounts' roll-up show
        // in the Overview tab, and the weights live under Settings > Accounts.
        services.TryAddScoped<IAccountHealthService, AccountHealthService>();
        services.TryAddScoped<IAccountChildAccounts, ContainedChildAccounts>();
        services.TryAddScoped<AccountRollUpService>();
        services.AddScoped<IContentDisplayDriver, AccountHealthDisplayDriver>();
        services.AddSiteDisplayDriver<AccountHealthSettingsDisplayDriver>();
        services.AddNavigationProvider<AccountSettingsAdminMenu>();
        services.AddPermissionProvider<AccountsPermissionProvider>();
        services.AddSiteSettingsPermission(AccountSettingsAdminMenu.GroupId, AccountsPermissions.ManageAccountSettings);
    }

    // The sections of the account page. The modules that fill a section use its name; the titles and icons live here
    // so the page lists them the same whichever modules are on.
    private static void AddAccountPageSections(IServiceCollection services)
    {
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Overview, LocalizationSource.Create<Startup>("Overview"), "fa-solid fa-building", AccountPageTabs.GetPosition(AccountPageTabs.Overview));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Members, LocalizationSource.Create<Startup>("Members"), "fa-solid fa-users", AccountPageTabs.GetPosition(AccountPageTabs.Members));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Locations, LocalizationSource.Create<Startup>("Locations"), "fa-solid fa-location-dot", AccountPageTabs.GetPosition(AccountPageTabs.Locations));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Contacts, LocalizationSource.Create<Startup>("Contacts"), "fa-solid fa-address-book", AccountPageTabs.GetPosition(AccountPageTabs.Contacts));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Opportunities, LocalizationSource.Create<Startup>("Opportunities"), "fa-solid fa-handshake", AccountPageTabs.GetPosition(AccountPageTabs.Opportunities));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Leads, LocalizationSource.Create<Startup>("Leads"), "fa-solid fa-user-plus", AccountPageTabs.GetPosition(AccountPageTabs.Leads));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Activities, LocalizationSource.Create<Startup>("Activities"), "fa-solid fa-list-check", AccountPageTabs.GetPosition(AccountPageTabs.Activities));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Notes, LocalizationSource.Create<Startup>("Notes"), "fa-regular fa-note-sticky", AccountPageTabs.GetPosition(AccountPageTabs.Notes));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Orders, LocalizationSource.Create<Startup>("Orders"), "fa-solid fa-bag-shopping", AccountPageTabs.GetPosition(AccountPageTabs.Orders));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Business, LocalizationSource.Create<Startup>("Business buying"), "fa-solid fa-briefcase", AccountPageTabs.GetPosition(AccountPageTabs.Business));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Service, LocalizationSource.Create<Startup>("Service"), "fa-solid fa-screwdriver-wrench", AccountPageTabs.GetPosition(AccountPageTabs.Service));
        services.AddPageSection(AccountPageTabs.PageName, AccountPageTabs.Records, LocalizationSource.Create<Startup>("All records"), "fa-solid fa-folder-open", AccountPageTabs.GetPosition(AccountPageTabs.Records));
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddAccountSearchEndpoints();
    }
}

/// <summary>
/// Registers the members part, its editor and index, and the service that finds the account a user signs in for.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
public sealed class MembersStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    public MembersStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountMembersPart>()
            .UseDisplayDriver<AccountMembersPartDisplayDriver>()
            .AddHandler<AccountMembersPartHandler>();

        // The admins of the accounts are put in a site role (none unless configured), so Orchard Core's settings, such
        // as two-factor sign-in for specific roles, reach them. The role is granted with the account as its source.
        services.Configure<AccountMembersOptions>(_shellConfiguration.GetSection("CrestApps:Accounts:Members"));
        services.AddRoleGrants();
        services.AddScoped<AccountAdministratorRoles>();

        // A user's account is chosen on the user editor, and changed once the user is saved.
        services.AddScoped<UserAccountMembershipService>();
        services.AddDisplayDriver<User, UserAccountMembershipDisplayDriver>();
        services.AddScoped<IUserEventHandler, UserAccountMembershipEventHandler>();

        services.AddScoped<IAccountMemberService, AccountMemberService>();

        // The access review lists who belongs to which account and who administers it.
        services.AddScoped<IAccessReviewSource, AccountAccessReviewSource>();

        // The members of an account act for it wherever a party's members are asked for, such as a billing portal.
        services.AddPartyMemberSource<AccountPartyMemberSource>();
        services.AddIndexProvider<AccountMemberIndexProvider>();
        services.AddDataMigration<AccountMembersMigrations>();
        services.AddPermissionProvider<AccountMembersPermissionProvider>();

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AccountsConstants.InvitationsCollectionName));
        services.AddDataMigration<AccountInvitationsMigrations>()
            .AddIndexProvider<AccountInvitationIndexProvider>();
        services.TryAddScoped<AccountInvitationStore>();
        services.TryAddScoped<IAccountInvitationService, DefaultAccountInvitationService>();
        services.AddNavigationProvider<AccountMembersAccountMenu>();
        services.AddPersonalDataContributor<AccountInvitationsPersonalDataContributor>();
        services.AddSingleton<IBackgroundTask, AccountInvitationExpiryBackgroundTask>();
    }
}

/// <summary>
/// Holds each signed-in user to a number of account invitations from the members page when Orchard Core's Rate Limits
/// feature is on: each one sends an e-mail to an address the inviter typed.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class InvitationRateLimitsStartup : StartupBase
{
    /// <summary>
    /// The invitations one user may send in an hour.
    /// </summary>
    public const int InvitationsPerHour = 30;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            AccountsConstants.InvitationsRateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPolicy(AccountsConstants.InvitationsRateLimitGroup, InvitationsPerHour, TimeSpan.FromHours(1), RateLimitPartitionHelpers.GetClientPartitionKey)));
}

/// <summary>
/// E-mails account invitations.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(OrchardCoreFeatureIds.Email)]
public sealed class InvitationEmailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAccountInvitationObserver<AccountInvitationEmailObserver>();
    }
}

/// <summary>
/// Adds the account invitation workflow events and the Invite to Account task.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class InvitationWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAccountInvitationObserver<AccountInvitationWorkflowObserver>();
        services.AddActivity<AccountInvitationSentEvent, AccountInvitationSentEventDisplayDriver>();
        services.AddActivity<AccountInvitationAcceptedEvent, AccountInvitationAcceptedEventDisplayDriver>();
        services.AddActivity<InviteToAccountTask, InviteToAccountTaskDisplayDriver>();
    }
}

/// <summary>
/// Describes the account invitation workflow activities to CrestApps Recipes.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class InvitationWorkflowsSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AccountInvitationSentEventSchema>()
            .AddWorkflowActivitySchema<AccountInvitationAcceptedEventSchema>()
            .AddWorkflowActivitySchema<InviteToAccountTaskSchema>();
    }
}

/// <summary>
/// Registers the account team part and its editor.
/// </summary>
[Feature(AccountsConstants.TeamFeature)]
public sealed class TeamStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountTeamPart>()
            .UseDisplayDriver<AccountTeamPartDisplayDriver>()
            .AddHandler<AccountTeamPartHandler>();
        services.AddPermissionProvider<AccountTeamPermissionProvider>();

        // Notices addressed to "the account manager" or "the account team" go to the users of these staff members.
        services.TryAddScoped<IAccountTeamResolver, AccountTeamResolver>();

        // "My accounts" of the record families scoped by account (plan 16.2): the accounts a member of staff looks after.
        services.AddIndexProvider<AccountTeamIndexProvider>();
        services.TryAddScoped<IAccountScopeService, AccountScopeService>();

        services.AddResumableStep<AccountTeamReindexStep>();
        services.AddDataMigration<AccountTeamMigrations>();
    }
}

/// <summary>
/// Adds the Notes tab to the account page: the account's timeline.
/// </summary>
[RequireFeatures(TimelineConstants.Features.Timeline)]
public sealed class TimelineStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountPart>()
            .UseDisplayDriver<AccountNotesDisplayDriver>();
    }
}

/// <summary>
/// Describes the account team part to CrestApps Recipes.
/// </summary>
[Feature(AccountsConstants.TeamFeature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TeamRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, AccountTeamPartSchemaDefinition>();
    }
}

/// <summary>
/// Registers the locations part and its editor.
/// </summary>
/// <summary>
/// Registers the accounts' e-mail domains.
/// </summary>
[Feature(AccountsConstants.EmailDomainsFeature)]
public sealed class EmailDomainsStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    public EmailDomainsStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountEmailDomainsPart>()
            .UseDisplayDriver<AccountEmailDomainsPartDisplayDriver>()
            .AddHandler<Handlers.AccountEmailDomainsPartHandler>();
        services.Configure<AccountEmailDomainsOptions>(_shellConfiguration.GetSection("CrestApps:Accounts:EmailDomains"));
        services.AddIndexProvider<AccountEmailDomainIndexProvider>();
        services.AddDataMigration<AccountEmailDomainsMigrations>();
        services.AddScoped<IAccountEmailDomains, AccountEmailDomains>();
    }
}

[Feature(AccountsConstants.LocationsFeature)]
public sealed class LocationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<AccountLocationsPart>()
            .UseDisplayDriver<AccountLocationsPartDisplayDriver>();

        services.AddDataMigration<AccountLocationsMigrations>();
    }
}

/// <summary>
/// Keeps the account lists up to date after a recipe defines content types, and registers the Accounts recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStepHandler, AccountsRecipeStepHandler>();
        services.AddRecipeExecutionStep<AccountsStep>();
    }
}

/// <summary>
/// Registers the Accounts deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AccountsDeploymentSource, AccountsDeploymentStep>();
        services.AddDisplayDriver<DeploymentStep, AccountsDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Describes the Accounts recipe and deployment steps and settings to CrestApps Recipes, so they can be checked and
/// written with help.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AccountsRecipeStepSchema>();
        services.AddDeploymentStepSchema<AccountsDeploymentStepSchema>();
        services.AddScoped<IContentSchemaDefinition, AccountPartSchemaDefinition>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AccountHealthSettingsSchema>();
    }
}

/// <summary>
/// Describes the account members part to CrestApps Recipes.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class MembersRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, AccountMembersPartSchemaDefinition>();
    }
}

/// <summary>
/// Describes the account locations part to CrestApps Recipes.
/// </summary>
[Feature(AccountsConstants.LocationsFeature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class LocationsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, AccountLocationsPartSchemaDefinition>();
    }
}

/// <summary>
/// Adds the <c>Account</c> column to the import and export of the records that can belong to an account.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentImportHandler, AccountContentImportHandler>();
    }
}
