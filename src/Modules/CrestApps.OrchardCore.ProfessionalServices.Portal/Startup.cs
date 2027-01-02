using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;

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
