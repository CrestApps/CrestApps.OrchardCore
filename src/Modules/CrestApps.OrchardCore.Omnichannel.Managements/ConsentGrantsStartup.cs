using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Managements.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements;

/// <summary>
/// Adds the Consents card to a contact's page.
/// </summary>
[RequireFeatures(ConsentConstants.Features.Grants)]
public sealed class ConsentGrantsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, ContactConsentGrantsDisplayDriver>();
    }
}
