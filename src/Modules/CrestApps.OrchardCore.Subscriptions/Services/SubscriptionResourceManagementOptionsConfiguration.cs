using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Registers the client-side resources of subscriptions.
/// </summary>
public sealed class SubscriptionResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static SubscriptionResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        // Keeps the amount and quantity fields of the sign-up form in step with the chosen price.
        _manifest
            .DefineScript("subscription-signup-price")
            .SetUrl("~/CrestApps.OrchardCore.Subscriptions/scripts/signup-price.min.js", "~/CrestApps.OrchardCore.Subscriptions/scripts/signup-price.js")
            .SetVersion("1.0.0");

        // Suggests the address of a new site from its name.
        _manifest
            .DefineScript("subscription-site-address")
            .SetUrl("~/CrestApps.OrchardCore.Subscriptions/scripts/site-address.min.js", "~/CrestApps.OrchardCore.Subscriptions/scripts/site-address.js")
            .SetVersion("1.0.0");
    }

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);
}
