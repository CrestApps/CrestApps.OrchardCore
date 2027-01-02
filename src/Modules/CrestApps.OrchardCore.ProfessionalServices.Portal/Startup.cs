using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// Registers the professional services portal: the portal page and its sections, the account setting that shares
/// requests with members and the approvals of portal administrators. Who signs in with a second factor is Orchard Core's
/// User Login setting.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ProfessionalServicesPortalMigrations>();
        services.AddContentPart<ProfessionalServicesPortalAccountPart>()
            .UseDisplayDriver<ProfessionalServicesPortalAccountPartDisplayDriver>();
        services.TryAddScoped<ProfessionalServicesPortalAccess>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketPortalAccountSharing, ProfessionalServicesPortalTicketSharing>());

        services
            .AddProfessionalServicesPortalSection(ProfessionalServicesPortalConstants.Sections.MyRequests, ProfessionalServicesPortalConstants.AccountMenuItems.Requests, LocalizationSource.Create<Startup>("Follow your requests and your organization's, reply and add files."), position: 10)
            .AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.RequestService, LocalizationSource.Create<Startup>("Request a service"), LocalizationSource.Create<Startup>("Choose what you need from the service catalog: a kind of request, then a category."), "fa-solid fa-bell-concierge", "~/account/requests/new", position: 20, accountMenuPosition: "40.5")
            .AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.Approvals, LocalizationSource.Create<Startup>("Approvals"), LocalizationSource.Create<Startup>("Your organization's requests waiting for your approval."), "fa-solid fa-check-double", "~/portal/approvals", position: 40, accountMenuPosition: "41", administratorsOnly: true)
            .AddProfessionalServicesPortalSection(ProfessionalServicesPortalConstants.Sections.People, ProfessionalServicesPortalConstants.AccountMenuItems.Members, LocalizationSource.Create<Startup>("Your organization's portal users: invite them, change their role, remove them."), position: 50, administratorsOnly: true)
            .AddProfessionalServicesPortalSection(ProfessionalServicesPortalConstants.Sections.Account, ProfessionalServicesPortalConstants.AccountMenuItems.Home, LocalizationSource.Create<Startup>("Your notifications, invoices and the other pages of your account."), position: 100, title: LocalizationSource.Create<Startup>("Your account"));

        services.AddNavigationProvider<ProfessionalServicesPortalAccountMenu>();
    }
}

/// <summary>
/// Describes an account's portal setting to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentSchemaDefinition, ProfessionalServicesPortalAccountPartSchemaDefinition>();
}

/// <summary>
/// The Help Center section, with the Knowledge Base on.
/// </summary>
[RequireFeatures(ProfessionalServicesPortalConstants.KnowledgeBaseFeature)]
public sealed class KnowledgeBaseStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.HelpCenter, LocalizationSource.Create<KnowledgeBaseStartup>("Help center"), LocalizationSource.Create<KnowledgeBaseStartup>("Find answers in the help articles before you ask."), "fa-solid fa-book-open", "~/help", position: 30, accountMenuPosition: "45");
}

/// <summary>
/// Holds portal administrators to a number of approval decisions, when Orchard Core's Rate Limits feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <summary>
    /// Decisions a portal user may post in ten minutes.
    /// </summary>
    public const int DecisionsPerTenMinutes = 60;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            ProfessionalServicesPortalConstants.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPolicy(ProfessionalServicesPortalConstants.RateLimitGroup, DecisionsPerTenMinutes, TimeSpan.FromMinutes(10), RateLimitPartitionHelpers.GetClientPartitionKey)));
}

/// <summary>
/// Registers the sections of the portal page.
/// </summary>
public static class ProfessionalServicesPortalServiceCollectionExtensions
{
    /// <summary>
    /// Adds a section to the portal page: a page the account menu (<c>/account</c>) already lists. The tile takes the
    /// menu item's title, icon and link, and shows only when the menu has the item for the viewer.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The section's name.</param>
    /// <param name="menuItemId">The id of the page's item in the account menu.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="position">Its position in the portal.</param>
    /// <param name="administratorsOnly">Whether only an account's portal administrators see it.</param>
    /// <param name="title">Its title, or <see langword="null"/> for the menu item's.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddProfessionalServicesPortalSection(this IServiceCollection services, string name, string menuItemId, LocalizationSource description, double position, bool administratorsOnly = false, LocalizationSource title = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(menuItemId);

        return services.Configure<ProfessionalServicesPortalOptions>(options => options.Sections[name] = new ProfessionalServicesPortalSection
        {
            Name = name,
            MenuItemId = menuItemId,
            Title = title,
            Description = description,
            Position = position,
            AdministratorsOnly = administratorsOnly,
        });
    }

    /// <summary>
    /// Adds a section to the portal page for a page no other module lists in the account menu: the portal adds the page to
    /// the menu, and the section shows it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The section's name.</param>
    /// <param name="title">Its title.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="icon">Its icon's Font Awesome classes.</param>
    /// <param name="url">The page it leads to, application-relative.</param>
    /// <param name="position">Its position in the portal.</param>
    /// <param name="accountMenuPosition">Its position in the account menu.</param>
    /// <param name="administratorsOnly">Whether only an account's portal administrators see it, in both places.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddProfessionalServicesPortalPage(this IServiceCollection services, string name, LocalizationSource title, LocalizationSource description, string icon, string url, double position, string accountMenuPosition, bool administratorsOnly = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return services.Configure<ProfessionalServicesPortalOptions>(options => options.Sections[name] = new ProfessionalServicesPortalSection
        {
            Name = name,
            MenuItemId = ProfessionalServicesPortalConstants.AccountMenuItems.PagePrefix + name,
            Title = title,
            Description = description,
            Icon = icon,
            Url = url,
            Position = position,
            AdministratorsOnly = administratorsOnly,
            AccountMenuPosition = accountMenuPosition,
        });
    }
}

/// <summary>
/// The invoices section, with Invoicing on.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Area)]
public sealed class InvoicesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalSection(ProfessionalServicesPortalConstants.Sections.MyInvoices, ProfessionalServicesPortalConstants.AccountMenuItems.Invoices, LocalizationSource.Create<InvoicesStartup>("Your organization's invoices: read them, download them and pay them."), position: 60, administratorsOnly: true);
}

/// <summary>
/// The Agreements section, with Agreements on.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Agreements.AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.Agreements, LocalizationSource.Create<AgreementsStartup>("Agreements"), LocalizationSource.Create<AgreementsStartup>("Your organization's agreements and what is left of their hours, money and incidents."), "fa-solid fa-file-signature", "~/account/agreements", position: 70, accountMenuPosition: "42");
}

/// <summary>
/// The Projects section, with the Project Portal on.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Portal)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.Projects, LocalizationSource.Create<ProjectsStartup>("Projects"), LocalizationSource.Create<ProjectsStartup>("Your organization's projects: their milestones, and change orders to approve."), "fa-solid fa-diagram-project", "~/account/projects", position: 80, accountMenuPosition: "43");
}

/// <summary>
/// The estimates section, with Invoicing Estimates on.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Estimates)]
public sealed class QuotesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalSection(ProfessionalServicesPortalConstants.Sections.Quotes, ProfessionalServicesPortalConstants.AccountMenuItems.Estimates, LocalizationSource.Create<QuotesStartup>("Estimates sent to your organization: read them, accept and sign them, or decline them."), position: 90, administratorsOnly: true);
}
