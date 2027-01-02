using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Owners;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Lets CRM contacts own assets, and lists them on contact and account pages.
/// </summary>
[RequireFeatures(OmnichannelConstants.Features.Managements)]
public sealed class ContactOwnersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The CRM registers contacts as a party source; this feature only needs it to be there.
        services.TryAddScoped<IOmnichannelContactTypeProvider, ContentDefinitionOmnichannelContactTypeProvider>();
        services.AddPartySource<ContactPartySource>();
        services.AddScoped<IContentDisplayDriver, ContactAssetsDisplayDriver>();
    }
}
