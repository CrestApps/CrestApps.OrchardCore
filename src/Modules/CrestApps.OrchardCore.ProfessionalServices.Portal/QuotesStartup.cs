using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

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
