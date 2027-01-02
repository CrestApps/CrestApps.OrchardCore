using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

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
