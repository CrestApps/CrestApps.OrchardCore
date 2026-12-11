using CrestApps.Core.AI;
using CrestApps.OrchardCore.Marketplace.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketplace;

/// <summary>
/// Registers the self-service vendor AI tool whenever the Marketplace and AI features are on. It acts only for the
/// signed-in vendor, on the vendor they run, as their vendor page on the storefront account does.
/// </summary>
[Feature(MarketplaceConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyVendorAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyVendorAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyVendorAIToolsStartup(IStringLocalizer<MyVendorAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetMyVendorAccountTool>(GetMyVendorAccountTool.TheName)
            .WithTitle(S["Get My Vendor Account"])
            .WithDescription(S["For a signed-in vendor: shows their own earnings held, available and paid out, their recent earnings and payouts, whether payouts are set up, and the link to their vendor page, where payouts are set up. It takes no vendor and works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();
    }
}
