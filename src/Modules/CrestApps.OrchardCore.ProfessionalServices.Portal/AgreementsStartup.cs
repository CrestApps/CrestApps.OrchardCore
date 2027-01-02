using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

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
