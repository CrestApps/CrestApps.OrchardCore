using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Omnichannel.Managements.Drivers;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements;

/// <summary>
/// Adds the Consents card to a contact's page, and takes back automated contacts planned for a person who opts out.
/// </summary>
[RequireFeatures(ConsentConstants.Features.Grants)]
public sealed class ConsentGrantsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, ContactConsentGrantsDisplayDriver>();
        services.AddConsentChangeObserver<PlannedContactConsentObserver>();
    }
}
