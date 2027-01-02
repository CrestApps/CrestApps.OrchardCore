using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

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
