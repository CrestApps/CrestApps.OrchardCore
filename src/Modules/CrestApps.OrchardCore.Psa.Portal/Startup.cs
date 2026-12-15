using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.PageSections;
using CrestApps.OrchardCore.Psa.Portal.Models;
using CrestApps.OrchardCore.Psa.Portal.Navigation;
using CrestApps.OrchardCore.Psa.Portal.Services;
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
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.Psa.Portal;

/// <summary>
/// Registers the PSA portal: the portal page and its sections from the Tickets Portal, the account setting that shares
/// requests with members, the approvals of portal administrators and their second sign-in factor.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<PsaPortalMigrations>();
        services.AddContentPart<PsaPortalAccountPart>()
            .UseDisplayDriver<PsaPortalAccountPartDisplayDriver>();
        services.TryAddScoped<PsaPortalAccess>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketPortalAccountSharing, PsaPortalTicketSharing>());
        services.AddScoped<ITwoFactorAuthenticationHandler, PortalAdministratorTwoFactorHandler>();

        services
            .AddPsaPortalSection(PsaPortalConstants.Sections.MyRequests, LocalizationSource.Create<Startup>("My Requests"), LocalizationSource.Create<Startup>("Follow your requests and your organization's, reply and add files."), "fa-solid fa-ticket", "~/account/requests", position: 10)
            .AddPsaPortalSection(PsaPortalConstants.Sections.RequestService, LocalizationSource.Create<Startup>("Request a Service"), LocalizationSource.Create<Startup>("Choose what you need from the service catalog: a kind of request, then a category."), "fa-solid fa-bell-concierge", "~/account/requests/new", position: 20)
            .AddPsaPortalSection(PsaPortalConstants.Sections.Approvals, LocalizationSource.Create<Startup>("Approvals"), LocalizationSource.Create<Startup>("Your organization's requests waiting for your approval."), "fa-solid fa-check-double", "~/portal/approvals", position: 40, administratorsOnly: true, accountMenuPosition: "41")
            .AddPsaPortalSection(PsaPortalConstants.Sections.People, LocalizationSource.Create<Startup>("People"), LocalizationSource.Create<Startup>("Your organization's portal users: invite them, change their role, remove them."), "fa-solid fa-users", "~/account/members", position: 50, administratorsOnly: true)
            .AddPsaPortalSection(PsaPortalConstants.Sections.Account, LocalizationSource.Create<Startup>("Your Account"), LocalizationSource.Create<Startup>("Your notifications, invoices and the other pages of your account."), "fa-solid fa-user-gear", "~/account", position: 100);

        services.AddNavigationProvider<PsaPortalAccountMenu>();
    }
}

/// <summary>
/// The Help Center section, with the Knowledge Base on.
/// </summary>
[RequireFeatures(PsaPortalConstants.KnowledgeBaseFeature)]
public sealed class KnowledgeBaseStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPsaPortalSection(PsaPortalConstants.Sections.HelpCenter, LocalizationSource.Create<KnowledgeBaseStartup>("Help Center"), LocalizationSource.Create<KnowledgeBaseStartup>("Find answers in the help articles before you ask."), "fa-solid fa-book-open", "~/help", position: 30, accountMenuPosition: "45");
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
            PsaPortalConstants.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPolicy(PsaPortalConstants.RateLimitGroup, DecisionsPerTenMinutes, TimeSpan.FromMinutes(10), RateLimitPartitionHelpers.GetClientPartitionKey)));
}

/// <summary>
/// Registers the sections of the portal page.
/// </summary>
public static class PsaPortalServiceCollectionExtensions
{
    /// <summary>
    /// Adds a section to the portal page: its menu entry (a page section of <see cref="PsaPortalConstants.PageName"/>)
    /// and where it leads.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The section's name.</param>
    /// <param name="title">Its title.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="icon">Its icon's Font Awesome classes.</param>
    /// <param name="url">The page it leads to, application-relative.</param>
    /// <param name="position">Its position.</param>
    /// <param name="administratorsOnly">Whether only an account's portal administrators see it.</param>
    /// <param name="accountMenuPosition">
    /// Its position in the account menu (<c>/account</c>), or <see langword="null"/> when the module that owns the page
    /// already adds it there.
    /// </param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPsaPortalSection(this IServiceCollection services, string name, LocalizationSource title, LocalizationSource description, string icon, string url, double position, bool administratorsOnly = false, string accountMenuPosition = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        services.AddPageSection(PsaPortalConstants.PageName, name, title, icon, position);

        return services.Configure<PsaPortalOptions>(options => options.Sections[name] = new PsaPortalSection
        {
            Name = name,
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
/// The My Invoices section, with Invoicing on (PSA lane wp14).
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Area)]
public sealed class InvoicesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPsaPortalSection(PsaPortalConstants.Sections.MyInvoices, LocalizationSource.Create<InvoicesStartup>("My Invoices"), LocalizationSource.Create<InvoicesStartup>("Your organization's invoices: read them, download them and pay them."), "fa-solid fa-file-invoice-dollar", "~/my-invoices", position: 60, administratorsOnly: true);
}

/// <summary>
/// The Agreements section, with Agreements on (PSA lane wp14).
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Agreements.AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPsaPortalSection(PsaPortalConstants.Sections.Agreements, LocalizationSource.Create<AgreementsStartup>("Agreements"), LocalizationSource.Create<AgreementsStartup>("Your organization's agreements and what is left of their hours, money and incidents."), "fa-solid fa-file-signature", "~/account/agreements", position: 70, accountMenuPosition: "42");
}

/// <summary>
/// The Projects section, with the Project Portal on (PSA lane wp14).
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Portal)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPsaPortalSection(PsaPortalConstants.Sections.Projects, LocalizationSource.Create<ProjectsStartup>("Projects"), LocalizationSource.Create<ProjectsStartup>("Your organization's projects: their milestones, and change orders to approve."), "fa-solid fa-diagram-project", "~/account/projects", position: 80, accountMenuPosition: "43");
}

/// <summary>
/// The Quotes section, with Invoicing Estimates on (PSA lane wp14).
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Estimates)]
public sealed class QuotesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPsaPortalSection(PsaPortalConstants.Sections.Quotes, LocalizationSource.Create<QuotesStartup>("Quotes"), LocalizationSource.Create<QuotesStartup>("Quotes sent to your organization: read them, accept and sign them, or decline them."), "fa-solid fa-file-contract", "~/my-estimates", position: 90, administratorsOnly: true, accountMenuPosition: "44");
}
